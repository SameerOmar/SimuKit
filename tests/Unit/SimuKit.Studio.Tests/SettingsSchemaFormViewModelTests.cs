// -----------------------------------------------------------------------
//  <copyright file="SettingsSchemaFormViewModelTests.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Text.Json;
using SimuKit.Studio.ViewModels;
using Xunit;

namespace SimuKit.Studio.Tests;

/// <summary>Verifies schema-driven settings form behavior.</summary>
public sealed class SettingsSchemaFormViewModelTests
{
    private const string Schema = """
        {"type":"object","required":["port"],"properties":{"port":{"type":"integer","minimum":1,"maximum":65535},"mode":{"type":"string","enum":["fast","safe"]},"password":{"type":"string","x-secret":true}}}
        """;

    /// <summary>Builds values from schema fields and preserves nested plugin-specific settings.</summary>
    [Fact]
    public void LoadBuildsScalarFieldsAndPreservesUnknownJson()
    {
        SettingsSchemaFormViewModel viewModel = new();
        viewModel.Load(Schema, "{\"port\":8080,\"custom\":{\"enabled\":true}}");
        viewModel.Fields.Single(field => field.Name == "mode").Value = "safe";
        viewModel.Fields.Single(field => field.Name == "password").Value = "secret";

        Assert.True(viewModel.Validate());
        using JsonDocument result = JsonDocument.Parse(viewModel.SettingsJson);
        Assert.Equal(8080, result.RootElement.GetProperty("port").GetInt32());
        Assert.Equal("safe", result.RootElement.GetProperty("mode").GetString());
        Assert.True(result.RootElement.GetProperty("custom").GetProperty("enabled").GetBoolean());
        using JsonDocument preview = JsonDocument.Parse(viewModel.ResultJson);
        Assert.Equal("********", preview.RootElement.GetProperty("password").GetString());
        Assert.True(viewModel.Fields.Single(field => field.Name == "password").IsSecret);
    }

    /// <summary>Rejects invalid required and out-of-range numeric values.</summary>
    [Theory]
    [InlineData("0")]
    [InlineData("not-an-integer")]
    public void ValidateRejectsInvalidNumericValues(string value)
    {
        SettingsSchemaFormViewModel viewModel = new();
        viewModel.Load(Schema, "{\"port\":8080}");
        viewModel.Fields.Single(field => field.Name == "port").Value = value;

        Assert.False(viewModel.Validate());
    }
}
