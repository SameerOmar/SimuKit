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
        bool enabled = true,
        CommunicationSessionSettings? communication = null)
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
        Communication = communication ?? CommunicationSessionSettings.Default;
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

    /// <summary>Validated communication-session timing and ACK/NAK routing settings.</summary>
    public CommunicationSessionSettings Communication { get; }
}

/// <summary>Generic connection-scoped acknowledgment settings, separate from Simulator domain state.</summary>
public sealed record CommunicationSessionSettings
{
    /// <summary>Default settings with ACK/NAK command routing disabled.</summary>
    public static CommunicationSessionSettings Default { get; } = new([], [], 1000, 2, 1024);

    /// <summary>Creates validated communication-session settings.</summary>
    public CommunicationSessionSettings(ImmutableArray<string> acknowledgmentCommands, ImmutableArray<string> negativeAcknowledgmentCommands,
        int acknowledgmentTimeoutMilliseconds = 1000, int maximumRetries = 2, int maximumPendingExchanges = 1024, string? correlationField = null)
    {
        ValidateCommands(acknowledgmentCommands, nameof(acknowledgmentCommands));
        ValidateCommands(negativeAcknowledgmentCommands, nameof(negativeAcknowledgmentCommands));
        if (acknowledgmentCommands.Intersect(negativeAcknowledgmentCommands, StringComparer.Ordinal).Any())
            throw new ArgumentException("ACK and NAK command lists must not overlap.");
        if (acknowledgmentTimeoutMilliseconds is < 1 or > 600_000) throw new ArgumentOutOfRangeException(nameof(acknowledgmentTimeoutMilliseconds));
        if (maximumRetries is < 0 or > 100) throw new ArgumentOutOfRangeException(nameof(maximumRetries));
        if (maximumPendingExchanges is < 1 or > 65_536) throw new ArgumentOutOfRangeException(nameof(maximumPendingExchanges));
        if (correlationField is { Length: > 128 } || correlationField is not null && string.IsNullOrWhiteSpace(correlationField))
            throw new ArgumentException("Correlation field must be null or a non-empty field name of at most 128 characters.", nameof(correlationField));
        AcknowledgmentCommands = acknowledgmentCommands;
        NegativeAcknowledgmentCommands = negativeAcknowledgmentCommands;
        AcknowledgmentTimeoutMilliseconds = acknowledgmentTimeoutMilliseconds;
        MaximumRetries = maximumRetries;
        MaximumPendingExchanges = maximumPendingExchanges;
        CorrelationField = correlationField;
    }

    /// <summary>Decoded command names recognized as positive acknowledgments.</summary>
    public ImmutableArray<string> AcknowledgmentCommands { get; }
    /// <summary>Decoded command names recognized as negative acknowledgments.</summary>
    public ImmutableArray<string> NegativeAcknowledgmentCommands { get; }
    /// <summary>Timeout for each request transmission.</summary>
    public int AcknowledgmentTimeoutMilliseconds { get; }
    /// <summary>Maximum retransmissions after the initial request.</summary>
    public int MaximumRetries { get; }
    /// <summary>Maximum concurrent pending exchanges for this Simulator runtime.</summary>
    public int MaximumPendingExchanges { get; }
    /// <summary>Optional decoded payload field used to match ACK/NAK responses to a request correlation ID.</summary>
    public string? CorrelationField { get; }

    private static void ValidateCommands(ImmutableArray<string> commands, string parameterName)
    {
        if (commands.IsDefault || commands.Length > 64 || commands.Any(string.IsNullOrWhiteSpace) || commands.Any(command => command.Length > 128)
            || commands.Distinct(StringComparer.Ordinal).Count() != commands.Length)
            throw new ArgumentException("Command lists must be initialized, unique, non-empty, and limited to 64 names of at most 128 characters.", parameterName);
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
