// -----------------------------------------------------------------------
//  <copyright file="SimulatorModels.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Collections.Immutable;
using System.Text.Json;

namespace SimuKit.Abstractions.Models;

/// <summary>Immutable selection data for a simulator.</summary>
public sealed record SimulatorDefinition
{
    /// <summary>Creates a simulator definition.</summary>
    public SimulatorDefinition(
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

    /// <summary>Whether this simulator is enabled.</summary>
    public bool Enabled
    {
        get;
    }
}

/// <summary>Immutable workspace-level simulation definition.</summary>
public sealed record SimulationDefinition
{
    /// <summary>Creates a simulation definition.</summary>
    public SimulationDefinition(string schemaVersion, string name, ImmutableArray<SimulatorDefinition> simulators)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(schemaVersion);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (simulators.IsDefault)
        {
            throw new ArgumentException("Simulator collection must be initialized.", nameof(simulators));
        }

        SchemaVersion = schemaVersion;
        Name = name;
        Simulators = simulators;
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

    /// <summary>Immutable simulator definitions.</summary>
    public ImmutableArray<SimulatorDefinition> Simulators
    {
        get;
    }
}

/// <summary>Immutable snapshot of simulator state exposed to adapters and consumers.</summary>
public sealed class SimulatorSnapshot
{
    /// <summary>Creates a snapshot, cloning all JSON values.</summary>
    public SimulatorSnapshot(
        string simulatorId,
        string state,
        ImmutableDictionary<string, JsonElement>? variables = null,
        long revision = 0)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(simulatorId);
        ArgumentException.ThrowIfNullOrWhiteSpace(state);
        if (revision < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(revision));
        }

        SimulatorId = simulatorId;
        State = state;
        Variables = (variables ?? ImmutableDictionary<string, JsonElement>.Empty)
            .ToImmutableDictionary(pair => pair.Key, pair => pair.Value.Clone(), StringComparer.Ordinal);
        Revision = revision;
    }

    /// <summary>Simulator identifier.</summary>
    public string SimulatorId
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
