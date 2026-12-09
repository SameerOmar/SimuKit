// -----------------------------------------------------------------------
//  <copyright file="IScenarioAction.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Text.Json;

namespace SimuKit.Scenarios;

/// <summary>A trusted, registered scenario action implementation.</summary>
public interface IScenarioAction
{
    /// <summary>Extensible action identifier.</summary>
    string Id { get; }

    /// <summary>Validates settings before any scenario side effects occur.</summary>
    IReadOnlyList<string> Validate(JsonElement settings);

    /// <summary>Executes an action using the public framework neutral test SDK.</summary>
    ValueTask ExecuteAsync(ScenarioActionContext context, JsonElement settings, CancellationToken cancellationToken);
}
