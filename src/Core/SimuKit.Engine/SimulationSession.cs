// -----------------------------------------------------------------------
//  <copyright file="SimulationSession.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Collections.Immutable;
using System.Collections.Concurrent;
using System.Text.Json;
using SimuKit.Abstractions.Diagnostics;
using SimuKit.Abstractions.Models;
using SimuKit.Engine.Internal;

namespace SimuKit.Engine;

/// <summary>Owns one ready simulation session and all adapters, workers, queues, and bounded trace entries.</summary>
public sealed class SimulationSession : IAsyncDisposable
{
    private readonly ImmutableArray<DeviceDefinition> _definitions;
    private readonly ConcurrentDictionary<string, DeviceRuntime> _runtimes;
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _deviceGates = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, DeviceSnapshot> _lastSnapshots = new(StringComparer.Ordinal);
    private readonly Func<string, CancellationToken, ValueTask<DeviceRuntime>> _runtimeFactory;
    private readonly Dictionary<string, SimulationDevice> _devices;
    private readonly EngineTraceBuffer _trace;
    private readonly CancellationTokenSource _lifetime;
    private readonly object _lifecycleGate = new();
    private SimulationLifecycle _lifecycle = SimulationLifecycle.Running;
    private Task? _stopTask;

    internal SimulationSession(
        Guid id,
        SimulationDefinition definition,
        ImmutableArray<DeviceRuntime> runtimes,
        Func<string, CancellationToken, ValueTask<DeviceRuntime>> runtimeFactory,
        EngineTraceBuffer trace,
        TimeProvider timeProvider,
        CancellationTokenSource lifetime)
    {
        Id = id;
        Definition = definition;
        _definitions = definition.Devices.Where(device => device.Enabled).ToImmutableArray();
        _runtimes = new ConcurrentDictionary<string, DeviceRuntime>(runtimes.ToDictionary(runtime => runtime.DeviceId, StringComparer.Ordinal), StringComparer.Ordinal);
        _runtimeFactory = runtimeFactory;
        _trace = trace;
        TimeProvider = timeProvider;
        _lifetime = lifetime;
        _devices = _definitions.ToDictionary(device => device.Id, device => new SimulationDevice(this, device.Id), StringComparer.Ordinal);
        foreach (DeviceRuntime runtime in runtimes)
        {
            runtime.SetFatalHandler(diagnostic => MarkFaulted(diagnostic));
        }
    }

    /// <summary>Unique session identifier.</summary>
    public Guid Id
    {
        get;
    }

    /// <summary>Validated immutable simulation definition used to start this session.</summary>
    public SimulationDefinition Definition
    {
        get;
    }

    /// <summary>Clock used by engine-controlled timestamps and delayed sends.</summary>
    public TimeProvider TimeProvider
    {
        get;
    }

    /// <summary>Current session lifecycle.</summary>
    public SimulationLifecycle Lifecycle
    {
        get
        {
            lock (_lifecycleGate)
            {
                return _lifecycle;
            }
        }
    }

    /// <summary>Enabled device handles in definition order, including devices currently stopped.</summary>
    public ImmutableArray<SimulationDevice> Devices => _definitions.Select(definition => _devices[definition.Id]).ToImmutableArray();

    /// <summary>Checks whether one enabled device currently owns active runtime resources.</summary>
    public bool IsDeviceRunning(string deviceId) => _runtimes.ContainsKey(deviceId);

    /// <summary>Starts one enabled device within this session, leaving other device runtimes unchanged.</summary>
    public async ValueTask StartDeviceAsync(string deviceId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(deviceId);
        EnsureRunning();
        if (!_devices.ContainsKey(deviceId)) throw new KeyNotFoundException($"No enabled device named '{deviceId}' exists in this session.");
        SemaphoreSlim gate = _deviceGates.GetOrAdd(deviceId, static _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            EnsureRunning();
            if (_runtimes.ContainsKey(deviceId)) return;
            using CancellationTokenSource operation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _lifetime.Token);
            DeviceRuntime runtime = await _runtimeFactory(deviceId, operation.Token).ConfigureAwait(false);
            try
            {
                runtime.SetFatalHandler(diagnostic => MarkFaulted(diagnostic));
                SimuKit.Abstractions.Diagnostics.Diagnostic[] diagnostics = runtime.ValidateBehaviorProfile().ToArray();
                if (diagnostics.Any(diagnostic => diagnostic.Severity == SimuKit.Abstractions.Diagnostics.DiagnosticSeverity.Error))
                    throw new SimulationEngineException("CFG_BEHAVIOR_INVALID", "Behavior profile failed semantic validation before device startup.", diagnostics);
                await runtime.StartTransportAsync(operation.Token).ConfigureAwait(false);
                await runtime.InitializeBehaviorAsync(operation.Token).ConfigureAwait(false);
                await runtime.StartWorkersAsync(operation.Token).ConfigureAwait(false);
                await runtime.StartIngressAsync(_lifetime.Token).ConfigureAwait(false);
                EnsureRunning();
                _lastSnapshots.TryRemove(deviceId, out _);
                _runtimes[deviceId] = runtime;
                Record("DeviceStarted", runtime);
            }
            catch
            {
                await runtime.StopAndDisposeAsync().ConfigureAwait(false);
                throw;
            }
        }
        finally { gate.Release(); }
    }

    /// <summary>Stops and releases one device's resources without stopping other devices in the session.</summary>
    public async ValueTask StopDeviceAsync(string deviceId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(deviceId);
        EnsureRunning();
        if (!_devices.ContainsKey(deviceId)) throw new KeyNotFoundException($"No enabled device named '{deviceId}' exists in this session.");
        SemaphoreSlim gate = _deviceGates.GetOrAdd(deviceId, static _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            EnsureRunning();
            if (!_runtimes.TryRemove(deviceId, out DeviceRuntime? runtime)) return;
            _lastSnapshots[deviceId] = runtime.Snapshot;
            await runtime.StopAndDisposeAsync().ConfigureAwait(false);
            Record("DeviceStopped", runtime);
        }
        finally { gate.Release(); }
    }

    internal DeviceRuntime GetRuntime(string deviceId) => _runtimes.TryGetValue(deviceId, out DeviceRuntime? runtime)
        ? runtime : throw new InvalidOperationException($"Device '{deviceId}' is stopped.");

    internal DeviceSnapshot GetDeviceSnapshot(string deviceId) => _runtimes.TryGetValue(deviceId, out DeviceRuntime? runtime)
        ? runtime.Snapshot
        : _lastSnapshots.TryGetValue(deviceId, out DeviceSnapshot? snapshot)
            ? new DeviceSnapshot(snapshot.DeviceId, "Stopped", snapshot.Variables, snapshot.Revision)
            : new DeviceSnapshot(deviceId, "Stopped");

    internal bool TryGetEndpoint(string deviceId, out SimulationEndpoint? endpoint)
    {
        if (_runtimes.TryGetValue(deviceId, out DeviceRuntime? runtime)) { endpoint = runtime.Endpoint; return true; }
        endpoint = null;
        return false;
    }

    /// <summary>Bounded trace entries, oldest first.</summary>
    public ImmutableArray<EngineTraceRecord> Trace => _trace.Snapshot;

    /// <summary>Returns the current bounded trace and reports how many older records were discarded.</summary>
    public EngineTraceSnapshot GetTraceSnapshot()
    {
        return _trace.GetSnapshot();
    }

    /// <summary>Clears retained trace records and the dropped-record count without resetting the monotonic sequence.</summary>
    public void ClearTraceHistory()
    {
        _trace.Clear();
    }

    /// <summary>Summarizes retained trace and diagnostics without retaining payload data or secret values.</summary>
    public SimulationRunReport GetReport()
    {
        EngineTraceSnapshot snapshot = _trace.GetSnapshot();
        return new SimulationRunReport(Id,
            snapshot.Records.GroupBy(record => record.Kind, StringComparer.Ordinal)
                .ToImmutableDictionary(group => group.Key, group => group.Count(), StringComparer.Ordinal),
            checked((int)Math.Min(snapshot.DroppedRecordCount, int.MaxValue)),
            snapshot.FirstAvailableSequence,
            snapshot.LatestSequence,
            snapshot.Records.Where(record => record.Diagnostic is not null)
                .Select(record => record.Diagnostic!.Code).Distinct(StringComparer.Ordinal).ToImmutableArray());
    }

    /// <summary>Waits atomically for a trace sequence newer than the supplied cursor.</summary>
    /// <remarks>The trace is session-bounded; callers must inspect <see cref="EngineTraceSnapshot.FirstAvailableSequence"/> after waking.</remarks>
    public async ValueTask<EngineTraceSnapshot> WaitForTraceChangeAsync(long afterSequence, CancellationToken cancellationToken = default)
    {
        if (afterSequence < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(afterSequence));
        }

        await _trace.WaitForChangeAsync(afterSequence, cancellationToken).ConfigureAwait(false);
        return _trace.GetSnapshot();
    }

    /// <summary>Retained diagnostics in trace order.</summary>
    public ImmutableArray<SimuKit.Abstractions.Diagnostics.Diagnostic> Diagnostics => _trace.Diagnostics;

    /// <summary>Gets an enabled device handle by its ordinal ID.</summary>
    public SimulationDevice GetDevice(string deviceId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(deviceId);
        return _devices.TryGetValue(deviceId, out SimulationDevice? device)
            ? device
            : throw new KeyNotFoundException($"No enabled device named '{deviceId}' exists in this session.");
    }

    /// <summary>Stops ingress and deterministically releases devices in reverse acquisition order.</summary>
    public ValueTask StopAsync(CancellationToken cancellationToken = default)
    {
        lock (_lifecycleGate)
        {
            if (_lifecycle is SimulationLifecycle.Stopped or SimulationLifecycle.Disposed)
            {
                return ValueTask.CompletedTask;
            }

            if (_stopTask is null)
            {
                _lifecycle = SimulationLifecycle.Stopping;
                _stopTask = Task.Run(StopCoreAsync);
            }

            return new ValueTask(_stopTask.WaitAsync(cancellationToken));
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        await StopAsync().ConfigureAwait(false);
        lock (_lifecycleGate)
        {
            _lifecycle = SimulationLifecycle.Disposed;
        }

        _lifetime.Dispose();
        _trace.Record("SessionDisposed");
    }

    internal CancellationToken LifetimeToken => _lifetime.Token;

    internal void Record(string kind, DeviceRuntime? runtime = null, string? correlationId = null, int? payloadLength = null, long? revision = null)
    {
        _trace.Record(kind, runtime?.DeviceId, correlationId, payloadLength, revision);
    }

    internal void Report(SimuKit.Abstractions.Diagnostics.Diagnostic diagnostic, DeviceRuntime? runtime = null)
    {
        _trace.Record("Diagnostic", runtime?.DeviceId, diagnostic.CorrelationId, diagnostic: diagnostic with
        {
            SessionId = Id,
            DeviceId = runtime?.DeviceId ?? diagnostic.DeviceId
        });
    }

    internal void EnsureRunning()
    {
        if (Lifecycle != SimulationLifecycle.Running)
        {
            throw new SimulationEngineException("SESSION_NOT_RUNNING", "Simulation session is not accepting operations.");
        }
    }

    private async Task StopCoreAsync()
    {
        try
        {
            _lifetime.Cancel();
        }
        catch (AggregateException)
        {
            Report(new SimuKit.Abstractions.Diagnostics.Diagnostic("ENGINE_CANCELLATION_CALLBACK_FAILED", SimuKit.Abstractions.Diagnostics.DiagnosticSeverity.Error,
                "A cancellation callback failed; session cleanup will continue.", SessionId: Id));
        }

        for (int index = _definitions.Length - 1; index >= 0; index--)
        {
            try
            {
                if (_runtimes.TryRemove(_definitions[index].Id, out DeviceRuntime? runtime))
                    await runtime.StopAndDisposeAsync().ConfigureAwait(false);
            }
            catch (Exception exception)
            {
                Report(new SimuKit.Abstractions.Diagnostics.Diagnostic("ENGINE_CLEANUP_FAILED", SimuKit.Abstractions.Diagnostics.DiagnosticSeverity.Error,
                    "A device resource failed to clean up; remaining resources will still be released.", SessionId: Id));
                _ = exception;
            }
        }

        lock (_lifecycleGate)
        {
            _lifecycle = SimulationLifecycle.Stopped;
        }

        _trace.Record("SessionStopped");
    }

    private void MarkFaulted(SimuKit.Abstractions.Diagnostics.Diagnostic diagnostic)
    {
        lock (_lifecycleGate)
        {
            if (_lifecycle == SimulationLifecycle.Running)
            {
                _lifecycle = SimulationLifecycle.Faulted;
            }
        }

        _trace.Record("SessionFaulted", diagnostic.DeviceId, diagnostic.CorrelationId);
    }

    internal async ValueTask StartIngressAsync(CancellationToken cancellationToken)
    {
        foreach (DeviceRuntime runtime in _runtimes.Values)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await runtime.StartIngressAsync(_lifetime.Token).ConfigureAwait(false);
        }
    }
}
