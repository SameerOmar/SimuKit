// -----------------------------------------------------------------------
//  <copyright file="ScenarioActionContext.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Text.Json;
using SimuKit.Testing;

namespace SimuKit.Scenarios;

/// <summary>Scenario-local data and ready simulator access available to actions.</summary>
public sealed class ScenarioActionContext
{
    private readonly ScenarioVariableScope _variables;

    internal ScenarioActionContext(SimuKitHost host, string scenarioId, ScenarioVariableScope variables, TimeProvider timeProvider)
    {
        Host = host;
        ScenarioId = scenarioId;
        _variables = variables;
        TimeProvider = timeProvider;
    }

    /// <summary>Ready, isolated host running this scenario.</summary>
    public SimuKitHost Host { get; }

    /// <summary>Scenario identifier.</summary>
    public string ScenarioId { get; }

    /// <summary>Injected time provider used by scenario delays.</summary>
    public TimeProvider TimeProvider { get; }

    /// <summary>Reads a cloned scenario variable value.</summary>
    public bool TryGetVariable(string name, out JsonElement value) => _variables.TryGet(name, out value);

    /// <summary>Sets a scenario-local JSON variable value.</summary>
    public void SetVariable(string name, JsonElement value) => _variables.Set(name, value);

    internal ScenarioVariableScope Variables => _variables;
}
