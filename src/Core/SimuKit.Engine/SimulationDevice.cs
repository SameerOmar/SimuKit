// -----------------------------------------------------------------------
//  <copyright file="SimulationDevice.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Text.Json;
using SimuKit.Abstractions.Models;
using SimuKit.Abstractions.Plugins;
using SimuKit.Engine.Internal;

namespace SimuKit.Engine;

/// <summary>Session-scoped device operations and immutable state view.</summary>
public sealed class SimulationDevice
{
    private readonly SimulationSession _session;
    private readonly DeviceRuntime _runtime;

    internal SimulationDevice(SimulationSession session, DeviceRuntime runtime)
    {
        _session = session;
        _runtime = runtime;
    }

    /// <summary>Stable device ID.</summary>
    public string Id => _runtime.DeviceId;

    /// <summary>Published transport endpoint after the session readiness barrier.</summary>
    public SimulationEndpoint Endpoint => _runtime.Endpoint;

    /// <summary>Current immutable behavior snapshot.</summary>
    public DeviceSnapshot Snapshot => _runtime.Snapshot;

    /// <summary>Serially processes an external named event and completes when the behavior plan is committed.</summary>
    public ValueTask TriggerEventAsync(DeviceEvent deviceEvent, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(deviceEvent);
        _session.EnsureRunning();
        return _runtime.TriggerEventAsync(deviceEvent, cancellationToken);
    }

    /// <summary>Resets behavior and state generation; delayed sends from prior generations are discarded.</summary>
    public ValueTask ResetAsync(CancellationToken cancellationToken = default)
    {
        _session.EnsureRunning();
        return _runtime.ResetAsync(cancellationToken);
    }

    /// <summary>Sets a declared runtime variable through the per-device actor.</summary>
    /// <remarks>The JSON value must retain the variable's type; an initially null value may be initialized once.</remarks>
    public ValueTask SetVariableAsync(string name, JsonElement value, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        _session.EnsureRunning();
        return _runtime.SetVariableAsync(name, value, cancellationToken);
    }

    /// <summary>Enables or disables one fault declared in the device profile.</summary>
    public ValueTask SetFaultEnabledAsync(string faultId, bool enabled, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(faultId);
        _session.EnsureRunning();
        return _runtime.SetFaultEnabledAsync(faultId, enabled, cancellationToken);
    }

    /// <summary>Schedules an owned envelope through the bounded, ordered per-device outbox.</summary>
    public ValueTask ScheduleSendAsync(TransportEnvelope envelope, TimeSpan delay, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        _session.EnsureRunning();
        return _runtime.ScheduleSendAsync(envelope, delay, cancellationToken);
    }
}
