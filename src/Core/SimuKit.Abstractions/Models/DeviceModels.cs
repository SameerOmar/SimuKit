// -----------------------------------------------------------------------
//  <copyright file="DeviceModels.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Collections.Immutable;
using System.Text.Json;

namespace SimuKit.Abstractions.Models;

/// <summary>Immutable selection data for a device.</summary>
public sealed record DeviceDefinition
{
    /// <summary>Creates a device definition.</summary>
    public DeviceDefinition(
        string id,
        string name,
        PluginSelection transport,
        PluginSelection protocol,
        PluginSelection behavior,
        PluginSelection? framing = null,
        bool enabled = true)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(transport);
        ArgumentNullException.ThrowIfNull(protocol);
        ArgumentNullException.ThrowIfNull(behavior);
        Id = id;
        Name = name;
        Transport = transport;
        Protocol = protocol;
        Behavior = behavior;
        Framing = framing;
        Enabled = enabled;
    }

    /// <summary>Stable, case-sensitive identifier within a workspace.</summary>
    public string Id
    {
        get;
    }

    /// <summary>Display name.</summary>
    public string Name
    {
        get;
    }

    /// <summary>Transport extension selection.</summary>
    public PluginSelection Transport
    {
        get;
    }

    /// <summary>Protocol extension selection.</summary>
    public PluginSelection Protocol
    {
        get;
    }

    /// <summary>Behavior extension selection.</summary>
    public PluginSelection Behavior
    {
        get;
    }

    /// <summary>Optional framing extension selection.</summary>
    public PluginSelection? Framing
    {
        get;
    }

    /// <summary>Whether this device is enabled.</summary>
    public bool Enabled
    {
        get;
    }
}

/// <summary>Immutable workspace-level simulation definition.</summary>
public sealed record SimulationDefinition
{
    /// <summary>Creates a simulation definition.</summary>
    public SimulationDefinition(string schemaVersion, string name, ImmutableArray<DeviceDefinition> devices)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(schemaVersion);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (devices.IsDefault)
        {
            throw new ArgumentException("Device collection must be initialized.", nameof(devices));
        }

        SchemaVersion = schemaVersion;
        Name = name;
        Devices = devices;
    }

    /// <summary>Workspace profile schema version.</summary>
    public string SchemaVersion
    {
        get;
    }

    /// <summary>Workspace display name.</summary>
    public string Name
    {
        get;
    }

    /// <summary>Immutable device definitions.</summary>
    public ImmutableArray<DeviceDefinition> Devices
    {
        get;
    }
}

/// <summary>Immutable snapshot of device state exposed to adapters and consumers.</summary>
public sealed class DeviceSnapshot
{
    /// <summary>Creates a snapshot, cloning all JSON values.</summary>
    public DeviceSnapshot(
        string deviceId,
        string state,
        ImmutableDictionary<string, JsonElement>? variables = null,
        long revision = 0)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(deviceId);
        ArgumentException.ThrowIfNullOrWhiteSpace(state);
        if (revision < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(revision));
        }

        DeviceId = deviceId;
        State = state;
        Variables = (variables ?? ImmutableDictionary<string, JsonElement>.Empty)
            .ToImmutableDictionary(pair => pair.Key, pair => pair.Value.Clone(), StringComparer.Ordinal);
        Revision = revision;
    }

    /// <summary>Device identifier.</summary>
    public string DeviceId
    {
        get;
    }

    /// <summary>Current behavior state.</summary>
    public string State
    {
        get;
    }

    /// <summary>Cloned immutable variable values.</summary>
    public ImmutableDictionary<string, JsonElement> Variables
    {
        get;
    }

    /// <summary>Monotonically increasing snapshot revision.</summary>
    public long Revision
    {
        get;
    }
}
