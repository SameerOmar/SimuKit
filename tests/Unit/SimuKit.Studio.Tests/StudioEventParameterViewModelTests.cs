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
        StudioDeviceEventViewModel deviceEvent = new("event", "Event", string.Empty,
            "{\"amount\":{\"type\":\"integer\",\"vendorHint\":\"keep\"}}", new JsonObject());

        StudioEventParameterViewModel parameter = Assert.Single(deviceEvent.Parameters);
        Assert.False(parameter.HasAllowedValues);
        parameter.DataType = "number";
        deviceEvent.CommitParametersFromGraphical();

        JsonObject serialized = JsonNode.Parse(deviceEvent.ParametersJson)!.AsObject();
        JsonObject definition = serialized["amount"]!.AsObject();
        Assert.Equal("number", definition["type"]!.GetValue<string>());
        Assert.Equal("keep", definition["vendorHint"]!.GetValue<string>());
        Assert.False(definition.ContainsKey("allowedValues"));
    }

    /// <summary>Activates allowed values after editing and retains the last graphical model on invalid JSON.</summary>
    [Fact]
    public void EditingAllowedValuesActivatesConstraintAndInvalidJsonDoesNotReplaceLastGraphicalModel()
    {
        StudioDeviceEventViewModel deviceEvent = new("event", "Event", string.Empty,
            "{\"amount\":{\"type\":\"integer\",\"allowedValues\":[1,2]}}", new JsonObject());
        StudioEventParameterViewModel parameter = Assert.Single(deviceEvent.Parameters);

        parameter.AllowedValuesJson = "[1,2,3]";
        deviceEvent.CommitParametersFromGraphical();
        Assert.Equal("[1,2,3]", JsonNode.Parse(deviceEvent.ParametersJson)!["amount"]!["allowedValues"]!.ToJsonString());

        deviceEvent.ParametersJson = "{ invalid";
        Assert.Same(parameter, Assert.Single(deviceEvent.Parameters));
    }
}
