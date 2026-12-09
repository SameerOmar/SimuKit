// -----------------------------------------------------------------------
//  <copyright file="ScenarioActionRegistry.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Collections.Immutable;

namespace SimuKit.Scenarios;

/// <summary>Immutable registry of trusted scenario action implementations.</summary>
public sealed class ScenarioActionRegistry
{
    private readonly ImmutableDictionary<string, IScenarioAction> _actions;

    internal ScenarioActionRegistry(IEnumerable<IScenarioAction> actions)
    {
        _actions = actions.ToImmutableDictionary(action => action.Id, StringComparer.Ordinal);
    }

    /// <summary>Gets a registered action by its extensible identifier.</summary>
    public bool TryGet(string id, out IScenarioAction? action) => _actions.TryGetValue(id, out action);

    /// <summary>Creates a builder containing all built-in actions.</summary>
    public static ScenarioActionRegistryBuilder CreateBuilder() => new ScenarioActionRegistryBuilder().AddBuiltIns();
}
