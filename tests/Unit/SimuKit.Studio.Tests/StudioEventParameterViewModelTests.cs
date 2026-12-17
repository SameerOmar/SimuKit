using System.Text.Json.Nodes;
using SimuKit.Studio.ViewModels;
using Xunit;

namespace SimuKit.Studio.Tests;

/// <summary>Checks graphical event parameter JSON preservation and constraint semantics.</summary>
public sealed class StudioEventParameterViewModelTests
{
    /// <summary>Preserves extension fields and leaves an absent allowed-values constraint absent.</summary>
    [Fact]
    public void GraphicalParameterCommitPreservesUnknownFieldsAndAbsentAllowedValues()
    {
        StudioSimulatorEventViewModel simulatorEvent = new("event", "Event", string.Empty,
            "{\"amount\":{\"type\":\"integer\",\"vendorHint\":\"keep\"}}", new JsonObject());

        StudioEventParameterViewModel parameter = Assert.Single(simulatorEvent.Parameters);
        Assert.False(parameter.HasAllowedValues);
        parameter.DataType = "number";
        simulatorEvent.CommitParametersFromGraphical();

        JsonObject serialized = JsonNode.Parse(simulatorEvent.ParametersJson)!.AsObject();
        JsonObject definition = serialized["amount"]!.AsObject();
        Assert.Equal("number", definition["type"]!.GetValue<string>());
        Assert.Equal("keep", definition["vendorHint"]!.GetValue<string>());
        Assert.False(definition.ContainsKey("allowedValues"));
    }

    /// <summary>Activates allowed values after editing and retains the last graphical model on invalid JSON.</summary>
    [Fact]
    public void EditingAllowedValuesActivatesConstraintAndInvalidJsonDoesNotReplaceLastGraphicalModel()
    {
        StudioSimulatorEventViewModel simulatorEvent = new("event", "Event", string.Empty,
            "{\"amount\":{\"type\":\"integer\",\"allowedValues\":[1,2]}}", new JsonObject());
        StudioEventParameterViewModel parameter = Assert.Single(simulatorEvent.Parameters);

        parameter.AllowedValuesJson = "[1,2,3]";
        simulatorEvent.CommitParametersFromGraphical();
        Assert.Equal("[1,2,3]", JsonNode.Parse(simulatorEvent.ParametersJson)!["amount"]!["allowedValues"]!.ToJsonString());

        simulatorEvent.ParametersJson = "{ invalid";
        Assert.Same(parameter, Assert.Single(simulatorEvent.Parameters));
    }
}
