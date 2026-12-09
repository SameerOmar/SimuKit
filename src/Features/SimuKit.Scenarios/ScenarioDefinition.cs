// -----------------------------------------------------------------------
//  <copyright file="ScenarioDefinition.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Collections.Immutable;
using System.Text.Json;

namespace SimuKit.Scenarios;

/// <summary>Validated immutable scenario definition.</summary>
public sealed class ScenarioDefinition
{
    /// <summary>Creates a version 1.0 scenario definition.</summary>
    public ScenarioDefinition(string id, TimeSpan timeout, int stepBudget, IEnumerable<ScenarioStep> steps, IEnumerable<KeyValuePair<string, JsonElement>>? variables = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        if (timeout <= TimeSpan.Zero || timeout > TimeSpan.FromMinutes(10))
        {
            throw new ArgumentOutOfRangeException(nameof(timeout));
        }

        if (stepBudget is < 1 or > 100_000)
        {
            throw new ArgumentOutOfRangeException(nameof(stepBudget));
        }

        ArgumentNullException.ThrowIfNull(steps);
        Id = id;
        Timeout = timeout;
        StepBudget = stepBudget;
        Steps = steps.ToImmutableArray();
        if (Steps.IsDefaultOrEmpty || Steps.Length > 1000)
        {
            throw new ArgumentException("A scenario must contain between one and 1000 top-level steps.", nameof(steps));
        }

        Variables = (variables ?? []).ToImmutableDictionary(pair => pair.Key, pair => pair.Value.Clone(), StringComparer.Ordinal);
        if (Variables.Count > 256)
        {
            throw new ArgumentException("A scenario cannot define more than 256 variables.", nameof(variables));
        }
    }

    /// <summary>Scenario schema version.</summary>
    public string SchemaVersion => "1.0";

    /// <summary>Stable scenario identifier.</summary>
    public string Id { get; }

    /// <summary>Overall run deadline.</summary>
    public TimeSpan Timeout { get; }

    /// <summary>Maximum number of top-level and nested step executions.</summary>
    public int StepBudget { get; }

    /// <summary>Initial scenario-local variables, cloned on construction.</summary>
    public ImmutableDictionary<string, JsonElement> Variables { get; }

    /// <summary>Ordered top-level steps.</summary>
    public ImmutableArray<ScenarioStep> Steps { get; }
}
