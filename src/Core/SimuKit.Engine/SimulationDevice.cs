// -----------------------------------------------------------------------
//  <copyright file="SimulationDevice.cs" company="Excerya">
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

/// <summary>Session-scoped device operations and immutable state view.</summary>
public sealed class SimulationDevice
{
    private readonly SimulationSession _session;
    private readonly string _deviceId;

    internal SimulationDevice(SimulationSession session, string deviceId)
    {
        _session = session;
        _deviceId = deviceId;
    }

    /// <summary>Stable device ID.</summary>
    public string Id => _deviceId;

    /// <summary>Whether this device currently owns active runtime resources.</summary>
    public bool IsRunning => _session.IsDeviceRunning(_deviceId);

    /// <summary>Published transport endpoint after the session readiness barrier.</summary>
    public SimulationEndpoint Endpoint => _session.TryGetEndpoint(_deviceId, out SimulationEndpoint? endpoint)
        ? endpoint! : throw new InvalidOperationException($"Device '{_deviceId}' is stopped and has no active endpoint.");

    /// <summary>Current immutable behavior snapshot.</summary>
    public DeviceSnapshot Snapshot => _session.GetDeviceSnapshot(_deviceId);

    /// <summary>Starts this device's transport and workers within the current session.</summary>
    public ValueTask StartAsync(CancellationToken cancellationToken = default) => _session.StartDeviceAsync(_deviceId, cancellationToken);

    /// <summary>Stops this device and releases its transport resources while keeping the session alive.</summary>
    public ValueTask StopAsync(CancellationToken cancellationToken = default) => _session.StopDeviceAsync(_deviceId, cancellationToken);

    /// <summary>Gets bounded history from a registered committed action executor, if that executor exposes history.</summary>
    public ImmutableArray<PluginActionHistoryEntry> GetPluginActionHistory(string pluginId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        return _session.GetRuntime(_deviceId).GetActionHistory(pluginId);
    }

    /// <summary>Waits for a committed action executor's bounded history to advance.</summary>
    public ValueTask<ImmutableArray<PluginActionHistoryEntry>> WaitForPluginActionHistoryChangeAsync(string pluginId, long afterSequence, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        if (afterSequence < 0) throw new ArgumentOutOfRangeException(nameof(afterSequence));
        return _session.GetRuntime(_deviceId).WaitForActionHistoryChangeAsync(pluginId, afterSequence, cancellationToken);
    }

    /// <summary>Serially processes an external named event and completes when the behavior plan is committed.</summary>
    public ValueTask TriggerEventAsync(DeviceEvent deviceEvent, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(deviceEvent);
        _session.EnsureRunning();
        return _session.GetRuntime(_deviceId).TriggerEventAsync(deviceEvent, cancellationToken);
    }

    /// <summary>Resets behavior and state generation; delayed sends from prior generations are discarded.</summary>
    public ValueTask ResetAsync(CancellationToken cancellationToken = default)
    {
        _session.EnsureRunning();
        return _session.GetRuntime(_deviceId).ResetAsync(cancellationToken);
    }

    /// <summary>Sets a declared runtime variable through the per-device actor.</summary>
    /// <remarks>The JSON value must retain the variable's type; an initially null value may be initialized once.</remarks>
    public ValueTask SetVariableAsync(string name, JsonElement value, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        _session.EnsureRunning();
        return _session.GetRuntime(_deviceId).SetVariableAsync(name, value, cancellationToken);
    }

    /// <summary>Enables or disables one fault declared in the device profile.</summary>
    public ValueTask SetFaultEnabledAsync(string faultId, bool enabled, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(faultId);
        _session.EnsureRunning();
        return _session.GetRuntime(_deviceId).SetFaultEnabledAsync(faultId, enabled, cancellationToken);
    }

    /// <summary>Schedules an owned envelope through the bounded, ordered per-device outbox.</summary>
    public ValueTask ScheduleSendAsync(TransportEnvelope envelope, TimeSpan delay, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        _session.EnsureRunning();
        return _session.GetRuntime(_deviceId).ScheduleSendAsync(envelope, delay, cancellationToken);
    }
}
