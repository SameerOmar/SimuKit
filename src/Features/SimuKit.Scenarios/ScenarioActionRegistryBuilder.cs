// -----------------------------------------------------------------------
//  <copyright file="ScenarioActionRegistryBuilder.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

namespace SimuKit.Scenarios;

/// <summary>Builds an immutable scenario action registry.</summary>
public sealed class ScenarioActionRegistryBuilder
{
    private readonly Dictionary<string, IScenarioAction> _actions = new Dictionary<string, IScenarioAction>(StringComparer.Ordinal);
    private bool _built;

    /// <summary>Registers one trusted custom action with a unique ID.</summary>
    public ScenarioActionRegistryBuilder Add(IScenarioAction action)
    {
        ArgumentNullException.ThrowIfNull(action);
        if (_built)
        {
            throw new InvalidOperationException("Registry builder has already been built.");
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(action.Id);
        if (!_actions.TryAdd(action.Id, action))
        {
            throw new ArgumentException($"Scenario action '{action.Id}' is already registered.", nameof(action));
        }

        return this;
    }

    /// <summary>Freezes the registry.</summary>
    public ScenarioActionRegistry Build()
    {
        _built = true;
        return new ScenarioActionRegistry(_actions.Values);
    }

    internal ScenarioActionRegistryBuilder AddBuiltIns()
    {
        foreach (string id in ScenarioActionIds.All)
        {
            Add(new ScenarioBuiltinAction(id));
        }

        return this;
    }
}
