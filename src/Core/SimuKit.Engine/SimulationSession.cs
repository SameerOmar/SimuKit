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
    private readonly ImmutableArray<SimulatorDefinition> _definitions;
    private readonly ConcurrentDictionary<string, SimulatorRuntime> _runtimes;
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _simulatorGates = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, SimulatorSnapshot> _lastSnapshots = new(StringComparer.Ordinal);
    private readonly Func<string, CancellationToken, ValueTask<SimulatorRuntime>> _runtimeFactory;
    private readonly Dictionary<string, SimulatorInstance> _simulators;
    private readonly EngineTraceBuffer _trace;
    private readonly CancellationTokenSource _lifetime;
    private readonly object _lifecycleGate = new();
    private SimulationLifecycle _lifecycle = SimulationLifecycle.Running;
    private Task? _stopTask;

    internal SimulationSession(
        Guid id,
        SimulationDefinition definition,
        ImmutableArray<SimulatorRuntime> runtimes,
        Func<string, CancellationToken, ValueTask<SimulatorRuntime>> runtimeFactory,
        EngineTraceBuffer trace,
        TimeProvider timeProvider,
        CancellationTokenSource lifetime)
    {
        Id = id;
        Definition = definition;
        _definitions = definition.Simulators.Where(simulator => simulator.Enabled).ToImmutableArray();
        _runtimes = new ConcurrentDictionary<string, SimulatorRuntime>(runtimes.ToDictionary(runtime => runtime.SimulatorId, StringComparer.Ordinal), StringComparer.Ordinal);
        _runtimeFactory = runtimeFactory;
        _trace = trace;
        TimeProvider = timeProvider;
        _lifetime = lifetime;
        _simulators = _definitions.ToDictionary(simulator => simulator.Id, simulator => new SimulatorInstance(this, simulator.Id), StringComparer.Ordinal);
        foreach (SimulatorRuntime runtime in runtimes)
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

    /// <summary>Enabled simulator handles in definition order, including simulators currently stopped.</summary>
    public ImmutableArray<SimulatorInstance> Simulators => _definitions.Select(definition => _simulators[definition.Id]).ToImmutableArray();

    /// <summary>Checks whether one enabled simulator currently owns active runtime resources.</summary>
    public bool IsSimulatorRunning(string simulatorId) => _runtimes.ContainsKey(simulatorId);

    /// <summary>Starts one enabled simulator within this session, leaving other simulator runtimes unchanged.</summary>
    public async ValueTask StartSimulatorAsync(string simulatorId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(simulatorId);
        EnsureRunning();
        if (!_simulators.ContainsKey(simulatorId)) throw new KeyNotFoundException($"No enabled simulator named '{simulatorId}' exists in this session.");
        SemaphoreSlim gate = _simulatorGates.GetOrAdd(simulatorId, static _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            EnsureRunning();
            if (_runtimes.ContainsKey(simulatorId)) return;
            using CancellationTokenSource operation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _lifetime.Token);
            SimulatorRuntime runtime = await _runtimeFactory(simulatorId, operation.Token).ConfigureAwait(false);
            try
            {
                runtime.SetFatalHandler(diagnostic => MarkFaulted(diagnostic));
                SimuKit.Abstractions.Diagnostics.Diagnostic[] diagnostics = runtime.ValidateBehaviorProfile().ToArray();
                if (diagnostics.Any(diagnostic => diagnostic.Severity == SimuKit.Abstractions.Diagnostics.DiagnosticSeverity.Error))
                    throw new SimulationEngineException("CFG_BEHAVIOR_INVALID", "Behavior profile failed semantic validation before simulator startup.", diagnostics);
                await runtime.StartTransportAsync(operation.Token).ConfigureAwait(false);
                await runtime.InitializeBehaviorAsync(operation.Token).ConfigureAwait(false);
                await runtime.StartWorkersAsync(operation.Token).ConfigureAwait(false);
                await runtime.StartIngressAsync(_lifetime.Token).ConfigureAwait(false);
                EnsureRunning();
                _lastSnapshots.TryRemove(simulatorId, out _);
                _runtimes[simulatorId] = runtime;
                Record("SimulatorStarted", runtime);
            }
            catch
            {
                await runtime.StopAndDisposeAsync().ConfigureAwait(false);
                throw;
            }
        }
        finally { gate.Release(); }
    }

    /// <summary>Stops and releases one simulator's resources without stopping other simulators in the session.</summary>
    public async ValueTask StopSimulatorAsync(string simulatorId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(simulatorId);
        EnsureRunning();
        if (!_simulators.ContainsKey(simulatorId)) throw new KeyNotFoundException($"No enabled simulator named '{simulatorId}' exists in this session.");
        SemaphoreSlim gate = _simulatorGates.GetOrAdd(simulatorId, static _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            EnsureRunning();
            if (!_runtimes.TryRemove(simulatorId, out SimulatorRuntime? runtime)) return;
            _lastSnapshots[simulatorId] = runtime.Snapshot;
            await runtime.StopAndDisposeAsync().ConfigureAwait(false);
            Record("SimulatorStopped", runtime);
        }
        finally { gate.Release(); }
    }

    internal SimulatorRuntime GetRuntime(string simulatorId) => _runtimes.TryGetValue(simulatorId, out SimulatorRuntime? runtime)
        ? runtime : throw new InvalidOperationException($"Simulator '{simulatorId}' is stopped.");

    internal SimulatorSnapshot GetSimulatorSnapshot(string simulatorId) => _runtimes.TryGetValue(simulatorId, out SimulatorRuntime? runtime)
        ? runtime.Snapshot
        : _lastSnapshots.TryGetValue(simulatorId, out SimulatorSnapshot? snapshot)
            ? new SimulatorSnapshot(snapshot.SimulatorId, "Stopped", snapshot.Variables, snapshot.Revision)
            : new SimulatorSnapshot(simulatorId, "Stopped");

    internal bool TryGetEndpoint(string simulatorId, out SimulationEndpoint? endpoint)
    {
        if (_runtimes.TryGetValue(simulatorId, out SimulatorRuntime? runtime)) { endpoint = runtime.Endpoint; return true; }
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

    /// <summary>Gets an enabled simulator handle by its ordinal ID.</summary>
    public SimulatorInstance GetSimulator(string simulatorId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(simulatorId);
        return _simulators.TryGetValue(simulatorId, out SimulatorInstance? simulator)
            ? simulator
            : throw new KeyNotFoundException($"No enabled simulator named '{simulatorId}' exists in this session.");
    }

    /// <summary>Stops ingress and deterministically releases simulators in reverse acquisition order.</summary>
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

    internal void Record(string kind, SimulatorRuntime? runtime = null, string? correlationId = null, int? payloadLength = null, long? revision = null)
    {
        _trace.Record(kind, runtime?.SimulatorId, correlationId, payloadLength, revision);
    }

    internal void Report(SimuKit.Abstractions.Diagnostics.Diagnostic diagnostic, SimulatorRuntime? runtime = null)
    {
        _trace.Record("Diagnostic", runtime?.SimulatorId, diagnostic.CorrelationId, diagnostic: diagnostic with
        {
            SessionId = Id,
            SimulatorId = runtime?.SimulatorId ?? diagnostic.SimulatorId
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
                if (_runtimes.TryRemove(_definitions[index].Id, out SimulatorRuntime? runtime))
                    await runtime.StopAndDisposeAsync().ConfigureAwait(false);
            }
            catch (Exception exception)
            {
                Report(new SimuKit.Abstractions.Diagnostics.Diagnostic("ENGINE_CLEANUP_FAILED", SimuKit.Abstractions.Diagnostics.DiagnosticSeverity.Error,
                    "A simulator resource failed to clean up; remaining resources will still be released.", SessionId: Id));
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

        _trace.Record("SessionFaulted", diagnostic.SimulatorId, diagnostic.CorrelationId);
    }

    internal async ValueTask StartIngressAsync(CancellationToken cancellationToken)
    {
        foreach (SimulatorRuntime runtime in _runtimes.Values)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await runtime.StartIngressAsync(_lifetime.Token).ConfigureAwait(false);
        }
    }
}
