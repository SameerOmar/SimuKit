// -----------------------------------------------------------------------
//  <copyright file="SimulatorInstance.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Text.Json;
using System.Collections.Immutable;
using SimuKit.Abstractions.Models;
using SimuKit.Abstractions.Plugins;
using SimuKit.Engine.Internal;

namespace SimuKit.Engine;

/// <summary>Session-scoped simulator operations and immutable state view.</summary>
public sealed class SimulatorInstance
{
    private readonly SimulationSession _session;
    private readonly string _simulatorId;

    internal SimulatorInstance(SimulationSession session, string simulatorId)
    {
        _session = session;
        _simulatorId = simulatorId;
    }

    /// <summary>Stable simulator ID.</summary>
    public string Id => _simulatorId;

    /// <summary>Whether this simulator currently owns active runtime resources.</summary>
    public bool IsRunning => _session.IsSimulatorRunning(_simulatorId);

    /// <summary>Published transport endpoint after the session readiness barrier.</summary>
    public SimulationEndpoint Endpoint => _session.TryGetEndpoint(_simulatorId, out SimulationEndpoint? endpoint)
        ? endpoint! : throw new InvalidOperationException($"Simulator '{_simulatorId}' is stopped and has no active endpoint.");

    /// <summary>Current immutable behavior snapshot.</summary>
    public SimulatorSnapshot Snapshot => _session.GetSimulatorSnapshot(_simulatorId);

    /// <summary>Starts this simulator's transport and workers within the current session.</summary>
    public ValueTask StartAsync(CancellationToken cancellationToken = default) => _session.StartSimulatorAsync(_simulatorId, cancellationToken);

    /// <summary>Stops this simulator and releases its transport resources while keeping the session alive.</summary>
    public ValueTask StopAsync(CancellationToken cancellationToken = default) => _session.StopSimulatorAsync(_simulatorId, cancellationToken);

    /// <summary>Gets bounded history from a registered committed action executor, if that executor exposes history.</summary>
    public ImmutableArray<PluginActionHistoryEntry> GetPluginActionHistory(string pluginId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        return _session.GetRuntime(_simulatorId).GetActionHistory(pluginId);
    }

    /// <summary>Waits for a committed action executor's bounded history to advance.</summary>
    public ValueTask<ImmutableArray<PluginActionHistoryEntry>> WaitForPluginActionHistoryChangeAsync(string pluginId, long afterSequence, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        if (afterSequence < 0) throw new ArgumentOutOfRangeException(nameof(afterSequence));
        return _session.GetRuntime(_simulatorId).WaitForActionHistoryChangeAsync(pluginId, afterSequence, cancellationToken);
    }

    /// <summary>Serially processes an external named event and completes when the behavior plan is committed.</summary>
    public ValueTask TriggerEventAsync(SimulatorEvent simulatorEvent, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(simulatorEvent);
        _session.EnsureRunning();
        return _session.GetRuntime(_simulatorId).TriggerEventAsync(simulatorEvent, cancellationToken);
    }

    /// <summary>Resets behavior and state generation; delayed sends from prior generations are discarded.</summary>
    public ValueTask ResetAsync(CancellationToken cancellationToken = default)
    {
        _session.EnsureRunning();
        return _session.GetRuntime(_simulatorId).ResetAsync(cancellationToken);
    }

    /// <summary>Sends already protocol-encoded request bytes through the transport and retries until acknowledged.</summary>
    /// <remarks>The caller routes decoded ACK/NAK messages to the matching acknowledgment method.</remarks>
    public ValueTask<CommunicationAcknowledgmentResult> SendWithAcknowledgmentAsync(
        string connectionId, string correlationId, ReadOnlyMemory<byte> encodedRequest, TimeSpan timeout, int maximumRetries,
        CancellationToken cancellationToken = default)
    {
        _session.EnsureRunning();
        return _session.GetRuntime(_simulatorId).SendWithAcknowledgmentAsync(connectionId, correlationId, encodedRequest, timeout, maximumRetries, cancellationToken);
    }

    /// <summary>Sends encoded request bytes using the Simulator profile's acknowledgment timeout and retry settings.</summary>
    public ValueTask<CommunicationAcknowledgmentResult> SendWithAcknowledgmentAsync(
        string connectionId, string correlationId, ReadOnlyMemory<byte> encodedRequest, CancellationToken cancellationToken = default)
    {
        _session.EnsureRunning();
        return _session.GetRuntime(_simulatorId).SendWithAcknowledgmentAsync(connectionId, correlationId, encodedRequest, cancellationToken);
    }

    /// <summary>Completes a pending exchange with an acknowledgment for one transport connection.</summary>
    public bool AcknowledgeCommunication(string connectionId, string correlationId)
        => _session.GetRuntime(_simulatorId).AcknowledgeCommunication(connectionId, correlationId);

    /// <summary>Completes a pending exchange with a negative acknowledgment for one transport connection.</summary>
    public bool RejectCommunication(string connectionId, string correlationId)
        => _session.GetRuntime(_simulatorId).RejectCommunication(connectionId, correlationId);

    /// <summary>Sets a declared runtime variable through the per-simulator actor.</summary>
    /// <remarks>The JSON value must retain the variable's type; an initially null value may be initialized once.</remarks>
    public ValueTask SetVariableAsync(string name, JsonElement value, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        _session.EnsureRunning();
        return _session.GetRuntime(_simulatorId).SetVariableAsync(name, value, cancellationToken);
    }

    /// <summary>Enables or disables one fault declared in the simulator profile.</summary>
    public ValueTask SetFaultEnabledAsync(string faultId, bool enabled, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(faultId);
        _session.EnsureRunning();
        return _session.GetRuntime(_simulatorId).SetFaultEnabledAsync(faultId, enabled, cancellationToken);
    }

    /// <summary>Schedules an owned envelope through the bounded, ordered per-simulator outbox.</summary>
    public ValueTask ScheduleSendAsync(TransportEnvelope envelope, TimeSpan delay, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        _session.EnsureRunning();
        return _session.GetRuntime(_simulatorId).ScheduleSendAsync(envelope, delay, cancellationToken);
    }
}
