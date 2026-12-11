// -----------------------------------------------------------------------
//  <copyright file="SimulationSession.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Collections.Immutable;
using SimuKit.Abstractions.Models;
using SimuKit.Engine.Internal;

namespace SimuKit.Engine;

/// <summary>Owns one ready simulation session and all adapters, workers, queues, and bounded trace entries.</summary>
public sealed class SimulationSession : IAsyncDisposable
{
    private readonly ImmutableArray<DeviceRuntime> _runtimes;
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
        EngineTraceBuffer trace,
        TimeProvider timeProvider,
        CancellationTokenSource lifetime)
    {
        Id = id;
        Definition = definition;
        _runtimes = runtimes;
        _trace = trace;
        TimeProvider = timeProvider;
        _lifetime = lifetime;
        _devices = runtimes.ToDictionary(runtime => runtime.DeviceId, runtime => new SimulationDevice(this, runtime), StringComparer.Ordinal);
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

    /// <summary>Enabled device handles in definition order.</summary>
    public ImmutableArray<SimulationDevice> Devices => _runtimes.Select(runtime => _devices[runtime.DeviceId]).ToImmutableArray();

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

        for (int index = _runtimes.Length - 1; index >= 0; index--)
        {
            try
            {
                await _runtimes[index].StopAndDisposeAsync().ConfigureAwait(false);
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
        foreach (DeviceRuntime runtime in _runtimes)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await runtime.StartIngressAsync(_lifetime.Token).ConfigureAwait(false);
        }
    }
}
