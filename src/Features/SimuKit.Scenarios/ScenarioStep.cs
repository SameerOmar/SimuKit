// -----------------------------------------------------------------------
//  <copyright file="ScenarioStep.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Text.Json;

namespace SimuKit.Scenarios;

/// <summary>One immutable action and its optional execution constraints.</summary>
public sealed record ScenarioStep
{
    /// <summary>Creates a step and clones its JSON settings and condition.</summary>
    public ScenarioStep(string id, string actionId, JsonElement settings, TimeSpan? timeout = null, JsonElement? condition = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        ArgumentException.ThrowIfNullOrWhiteSpace(actionId);
        if (settings.ValueKind != JsonValueKind.Object)
        {
            throw new ArgumentException("Scenario action settings must be an object.", nameof(settings));
        }

        if (timeout.HasValue && (timeout.Value <= TimeSpan.Zero || timeout.Value > TimeSpan.FromMinutes(10)))
        {
            throw new ArgumentOutOfRangeException(nameof(timeout));
        }

        if (condition is { ValueKind: not JsonValueKind.Object })
        {
            throw new ArgumentException("Scenario conditions must be objects.", nameof(condition));
        }

        Id = id;
        ActionId = actionId;
        Settings = settings.Clone();
        Timeout = timeout;
        Condition = condition?.Clone();
    }

    /// <summary>Stable identifier unique within the scenario, including nested steps.</summary>
    public string Id { get; }

    /// <summary>Extensible action identifier resolved by the explicit action registry.</summary>
    public string ActionId { get; }

    /// <summary>Immutable action settings.</summary>
    public JsonElement Settings { get; }

    /// <summary>Optional wall-clock execution deadline.</summary>
    public TimeSpan? Timeout { get; }

    /// <summary>Optional supported state or scenario-variable condition.</summary>
    public JsonElement? Condition { get; }
}
