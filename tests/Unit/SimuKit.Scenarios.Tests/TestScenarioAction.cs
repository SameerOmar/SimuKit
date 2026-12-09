// -----------------------------------------------------------------------
//  <copyright file="TestScenarioAction.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Text.Json;
using SimuKit.Scenarios;

namespace SimuKit.Scenarios.Tests;

internal sealed class TestScenarioAction : IScenarioAction
{
    public string Id => "custom";

    public IReadOnlyList<string> Validate(JsonElement settings) => [];

    public ValueTask ExecuteAsync(ScenarioActionContext context, JsonElement settings, CancellationToken cancellationToken) => ValueTask.CompletedTask;
}
