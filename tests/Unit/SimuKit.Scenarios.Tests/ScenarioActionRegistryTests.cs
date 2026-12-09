// -----------------------------------------------------------------------
//  <copyright file="ScenarioActionRegistryTests.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using SimuKit.Scenarios;
using Xunit;

namespace SimuKit.Scenarios.Tests;

/// <summary>Checks action registry composition and uniqueness rules.</summary>
public sealed class ScenarioActionRegistryTests
{
    /// <summary>Contains built-in action IDs and excludes unregistered scripts.</summary>
    [Fact]
    public void DefaultRegistryContainsBuiltInActions()
    {
        ScenarioActionRegistry registry = ScenarioActionRegistry.CreateBuilder().Build();

        Assert.True(registry.TryGet(ScenarioActionIds.WaitForState, out _));
        Assert.True(registry.TryGet(ScenarioActionIds.Parallel, out _));
        Assert.False(registry.TryGet("script.eval", out _));
    }

    /// <summary>Rejects duplicate custom action IDs.</summary>
    [Fact]
    public void BuilderRejectsDuplicateActionIdentifiers()
    {
        ScenarioActionRegistryBuilder builder = new ScenarioActionRegistryBuilder();
        TestScenarioAction action = new TestScenarioAction();
        builder.Add(action);

        Assert.Throws<ArgumentException>(() => builder.Add(action));
    }
}
