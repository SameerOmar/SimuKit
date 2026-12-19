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
        {"type":"object","required":["port"],"properties":{"port":{"type":"integer","minimum":1,"maximum":65535},"mode":{"enum":["fast","safe"]},"password":{"type":"string","x-secret":true}}}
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
        Assert.Equal('●', viewModel.Fields.Single(field => field.Name == "password").PasswordCharacter);
        Assert.Equal('\0', viewModel.Fields.Single(field => field.Name == "port").PasswordCharacter);
        Assert.Equal("string", viewModel.Fields.Single(field => field.Name == "mode").Type);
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

    /// <summary>Edits nested arrays graphically, validates item constraints and preserves unknown settings.</summary>
    [Fact]
    public void NestedArrayFieldsSynchronizeWithCanonicalJson()
    {
        const string schema = """{"type":"object","properties":{"matrix":{"type":"array","minItems":1,"maxItems":3,"items":{"type":"array","minItems":1,"maxItems":3,"uniqueItems":true,"items":{"type":"integer","minimum":0,"maximum":9}}}}}""";
        SettingsSchemaFormViewModel viewModel = new();
        viewModel.Load(schema, "{\"matrix\":[[1,2]],\"custom\":{\"keep\":true}}");

        SettingsSchemaArrayViewModel matrix = Assert.Single(viewModel.ArrayFields);
        Assert.Equal(2, matrix.Items[0].Items.Count);
        matrix.Items[0].Items[1].Value = "1";
        Assert.False(viewModel.Validate());
        matrix.Items[0].Items[1].Value = "7";
        Assert.True(viewModel.Validate());
        using (JsonDocument valid = JsonDocument.Parse(viewModel.SettingsJson))
        {
            Assert.Equal(7, valid.RootElement.GetProperty("matrix")[0][1].GetInt32());
            Assert.True(valid.RootElement.GetProperty("custom").GetProperty("keep").GetBoolean());
        }

        string lastValid = viewModel.SettingsJson;
        matrix.Items[0].Items[1].Value = "10";
        Assert.False(viewModel.Validate());
        Assert.Equal(lastValid, viewModel.SettingsJson);

        matrix.AddItemCommand.Execute(null);
        Assert.Equal(2, matrix.Items.Count);
    }

    /// <summary>Edits schema-described object array items with graphical scalar and nested array fields.</summary>
    [Fact]
    public void ObjectArrayItemsSynchronizeFieldsAndRetainSecretMasking()
    {
        const string schema = """{"type":"object","properties":{"endpoints":{"type":"array","items":{"type":"object","required":["host"],"properties":{"host":{"type":"string"},"port":{"type":"integer","minimum":1,"maximum":65535},"tokens":{"type":"array","items":{"type":"string"}},"tls":{"type":"object","x-secret":true,"properties":{"enabled":{"type":"boolean"}}},"secret":{"type":"string","x-secret":true}}}}}}""";
        SettingsSchemaFormViewModel viewModel = new();
        viewModel.Load(schema, "{\"endpoints\":[{\"host\":\"localhost\",\"port\":8080,\"tokens\":[\"a\"],\"tls\":{\"enabled\":false},\"secret\":\"private\",\"custom\":true}]}");

        SettingsSchemaArrayItemViewModel endpoint = Assert.Single(Assert.Single(viewModel.ArrayFields).Items);
        SettingsSchemaFormViewModel endpointForm = Assert.IsType<SettingsSchemaFormViewModel>(endpoint.ObjectForm);
        endpointForm.Fields.Single(field => field.Name == "port").Value = "8443";
        SettingsSchemaArrayViewModel tokens = Assert.Single(endpointForm.ArrayFields);
        tokens.AddItemCommand.Execute(null);
        tokens.Items[1].Value = "b";
        SettingsSchemaObjectViewModel tls = Assert.Single(endpointForm.ObjectFields);
        tls.Form.Fields.Single(field => field.Name == "enabled").Value = "true";

        using JsonDocument edited = JsonDocument.Parse(viewModel.SettingsJson);
        JsonElement savedEndpoint = edited.RootElement.GetProperty("endpoints")[0];
        Assert.Equal(8443, savedEndpoint.GetProperty("port").GetInt32());
        Assert.Equal(new[] { "a", "b" }, savedEndpoint.GetProperty("tokens").EnumerateArray().Select(item => item.GetString()).ToArray());
        Assert.True(savedEndpoint.GetProperty("tls").GetProperty("enabled").GetBoolean());
        Assert.True(savedEndpoint.GetProperty("custom").GetBoolean());
        using JsonDocument preview = JsonDocument.Parse(viewModel.ResultJson);
        Assert.Equal("********", preview.RootElement.GetProperty("endpoints")[0].GetProperty("secret").GetString());
        Assert.Equal("********", preview.RootElement.GetProperty("endpoints")[0].GetProperty("tls").GetString());
        Assert.Equal('●', tls.Form.Fields.Single(field => field.Name == "enabled").PasswordCharacter);

        string lastValid = viewModel.SettingsJson;
        endpointForm.Fields.Single(field => field.Name == "port").Value = "70000";
        Assert.False(viewModel.Validate());
        Assert.Equal(lastValid, viewModel.SettingsJson);
    }

    /// <summary>Edits bounded scalar maps and enforces both key patterns and URI value formats.</summary>
    [Fact]
    public void ScalarMapsValidateKeysValuesAndRetainLastValidSettings()
    {
        const string schema = """{"type":"object","properties":{"callbackAllowlist":{"type":"object","propertyNames":{"pattern":"^[a-zA-Z0-9][a-zA-Z0-9._-]*$"},"additionalProperties":{"type":"string","format":"uri"}}}}""";
        SettingsSchemaFormViewModel viewModel = new();
        viewModel.Load(schema, "{\"callbackAllowlist\":{\"payment-hook\":\"https://hooks.example.test/payment\"},\"custom\":true}");

        SettingsSchemaMapViewModel map = Assert.Single(viewModel.MapFields);
        SettingsSchemaMapEntryViewModel entry = Assert.Single(map.Entries);
        entry.Value.Value = "not a URI";
        Assert.False(viewModel.Validate());
        Assert.Contains("absolute URI", viewModel.ValidationMessage, StringComparison.Ordinal);
        Assert.Contains("https://hooks.example.test/payment", viewModel.SettingsJson, StringComparison.Ordinal);

        entry.Value.Value = "https://hooks.example.test/refund";
        entry.Name = "invalid key";
        Assert.False(viewModel.Validate());
        Assert.Contains("schema pattern", viewModel.ValidationMessage, StringComparison.Ordinal);
        entry.Name = "refund.hook-2";
        map.AddEntryCommand.Execute(null);
        SettingsSchemaMapEntryViewModel added = map.Entries[1];
        added.Name = "settlement";
        added.Value.Value = "https://hooks.example.test/settlement";
        Assert.True(viewModel.Validate());
        using JsonDocument saved = JsonDocument.Parse(viewModel.SettingsJson);
        JsonElement callbacks = saved.RootElement.GetProperty("callbackAllowlist");
        Assert.Equal("https://hooks.example.test/refund", callbacks.GetProperty("refund.hook-2").GetString());
        Assert.Equal("https://hooks.example.test/settlement", callbacks.GetProperty("settlement").GetString());
        Assert.True(saved.RootElement.GetProperty("custom").GetBoolean());

        added.RemoveCommand.Execute(null);
        Assert.Single(map.Entries);
    }

    /// <summary>Edits object-valued maps with nested forms when available and bounded JSON otherwise.</summary>
    [Fact]
    public void ObjectMapsEditTypedObjectsAndPreserveUnschematizedJsonObjects()
    {
        const string schema = """{"type":"object","properties":{"providerSettings":{"type":"object","additionalProperties":{"type":"object"}},"typedProviders":{"type":"object","additionalProperties":{"type":"object","properties":{"enabled":{"type":"boolean"}}}}}}""";
        SettingsSchemaFormViewModel viewModel = new();
        viewModel.Load(schema, "{\"providerSettings\":{\"virtualport.serialloom\":{\"baudRate\":115200,\"future\":{\"keep\":true}}},\"typedProviders\":{\"mock\":{\"enabled\":false}}}");

        SettingsSchemaMapViewModel providerSettings = viewModel.MapFields.Single(field => field.Name == "providerSettings");
        SettingsSchemaMapEntryViewModel provider = Assert.Single(providerSettings.Entries);
        Assert.True(provider.UsesJsonObjectEditor);
        provider.ObjectJson = "{\"baudRate\":9600,\"future\":{\"keep\":true}}";

        SettingsSchemaMapEntryViewModel typedProvider = Assert.Single(viewModel.MapFields.Single(field => field.Name == "typedProviders").Entries);
        SettingsSchemaObjectViewModel typedObject = Assert.IsType<SettingsSchemaObjectViewModel>(typedProvider.StructuredObject);
        typedObject.Form.Fields.Single(field => field.Name == "enabled").Value = "true";

        Assert.True(viewModel.Validate());
        using JsonDocument saved = JsonDocument.Parse(viewModel.SettingsJson);
        JsonElement providerJson = saved.RootElement.GetProperty("providerSettings").GetProperty("virtualport.serialloom");
        Assert.Equal(9600, providerJson.GetProperty("baudRate").GetInt32());
        Assert.True(providerJson.GetProperty("future").GetProperty("keep").GetBoolean());
        Assert.True(saved.RootElement.GetProperty("typedProviders").GetProperty("mock").GetProperty("enabled").GetBoolean());

        string lastValid = viewModel.SettingsJson;
        provider.ObjectJson = "[]";
        Assert.False(viewModel.Validate());
        Assert.Equal(lastValid, viewModel.SettingsJson);
    }

    /// <summary>Secret metadata on additionalProperties values masks controls and previews.</summary>
    [Fact]
    public void SecretMapValuesAreMaskedInControlsAndPreview()
    {
        const string schema = """{"type":"object","properties":{"tokens":{"type":"object","additionalProperties":{"type":"string","x-secret":true}}}}""";
        SettingsSchemaFormViewModel viewModel = new();
        viewModel.Load(schema, "{\"tokens\":{\"api\":\"private-token\"}}");

        SettingsSchemaMapEntryViewModel token = Assert.Single(viewModel.MapFields.Single(field => field.Name == "tokens").Entries);
        Assert.Equal('●', token.Value.PasswordCharacter);
        Assert.True(viewModel.Validate());
        Assert.Contains("private-token", viewModel.SettingsJson, StringComparison.Ordinal);
        using JsonDocument preview = JsonDocument.Parse(viewModel.ResultJson);
        Assert.Equal("********", preview.RootElement.GetProperty("tokens").GetProperty("api").GetString());
    }

    /// <summary>Applies an allOf conditional required rule when the selected serial mode is physical.</summary>
    [Fact]
    public void ConditionalRequiredFieldsFollowAllOfIfThenConstraints()
    {
        const string schema = """{"type":"object","properties":{"portMode":{"enum":["physical","virtual"]},"portName":{"type":"string","minLength":1}},"allOf":[{"if":{"properties":{"portMode":{"const":"physical"}},"required":["portMode"]},"then":{"required":["portName"]}}]}""";
        SettingsSchemaFormViewModel viewModel = new();
        viewModel.Load(schema, "{\"portMode\":\"virtual\"}");

        Assert.True(viewModel.Validate());
        Assert.DoesNotContain("portName", viewModel.SettingsJson, StringComparison.Ordinal);
        SettingsFieldViewModel mode = viewModel.Fields.Single(field => field.Name == "portMode");
        mode.Value = "physical";
        Assert.False(viewModel.Validate());
        Assert.Contains("portName", viewModel.ValidationMessage, StringComparison.Ordinal);

        viewModel.Fields.Single(field => field.Name == "portName").Value = "COM3";
        Assert.True(viewModel.Validate());
        using JsonDocument saved = JsonDocument.Parse(viewModel.SettingsJson);
        Assert.Equal("physical", saved.RootElement.GetProperty("portMode").GetString());
        Assert.Equal("COM3", saved.RootElement.GetProperty("portName").GetString());
    }

    /// <summary>Allows choosing a supported scalar type for union-typed nested settings.</summary>
    [Fact]
    public void UnionTypedArrayObjectFieldsSerializeTheSelectedScalarType()
    {
        const string schema = """{"type":"object","properties":{"fields":{"type":"array","items":{"type":"object","properties":{"name":{"type":"string"},"offset":{"type":"integer"},"type":{"enum":["uint8","ascii"]},"source":{"enum":["payload","constant"]},"constantValue":{"type":["integer","string"]}},"required":["name","offset","type"],"allOf":[{"if":{"properties":{"source":{"const":"constant"}},"required":["source"]},"then":{"required":["constantValue"]}}]}}},"required":["fields"]}""";
        SettingsSchemaFormViewModel viewModel = new();
        viewModel.Load(schema, """{"fields":[{"name":"literal","offset":0,"type":"uint8","source":"constant","constantValue":"A"}]}""");

        SettingsSchemaFormViewModel field = Assert.IsType<SettingsSchemaFormViewModel>(Assert.Single(Assert.Single(viewModel.ArrayFields).Items).ObjectForm);
        SettingsFieldViewModel value = field.Fields.Single(input => input.Name == "constantValue");
        Assert.True(value.HasTypeChoices);
        Assert.Equal(new[] { "integer", "string" }, value.TypeOptions);
        Assert.Equal("string", value.Type);
        value.Type = "integer";
        value.Value = "65";

        Assert.True(viewModel.Validate());
        using JsonDocument saved = JsonDocument.Parse(viewModel.SettingsJson);
        Assert.Equal(65, saved.RootElement.GetProperty("fields")[0].GetProperty("constantValue").GetInt32());
    }

    /// <summary>Updates enum choices when an allOf source condition narrows a field schema.</summary>
    [Fact]
    public void ConditionalEnumChoicesTrackTheActiveAllOfBranch()
    {
        const string schema = """{"type":"object","properties":{"source":{"enum":["payload","length"]},"type":{"enum":["uint8","uint16","uint32","ascii"]},"lengthOf":{"type":"string"}},"allOf":[{"if":{"properties":{"source":{"const":"length"}},"required":["source"]},"then":{"required":["lengthOf"],"properties":{"type":{"enum":["uint8","uint16","uint32"]}}}}]}""";
        SettingsSchemaFormViewModel viewModel = new();
        viewModel.Load(schema, "{\"source\":\"payload\",\"type\":\"ascii\"}");
        SettingsFieldViewModel source = viewModel.Fields.Single(field => field.Name == "source");
        SettingsFieldViewModel type = viewModel.Fields.Single(field => field.Name == "type");
        Assert.Equal(new[] { "uint8", "uint16", "uint32", "ascii" }, type.AllowedValues);

        source.Value = "length";
        Assert.Equal(new[] { "uint8", "uint16", "uint32" }, type.AllowedValues);
        Assert.False(viewModel.Validate());
        Assert.Contains("type", viewModel.ValidationMessage, StringComparison.Ordinal);

        type.Value = "uint16";
        viewModel.Fields.Single(field => field.Name == "lengthOf").Value = "payloadLength";
        Assert.True(viewModel.Validate());
        source.Value = "payload";
        Assert.Equal(new[] { "uint8", "uint16", "uint32", "ascii" }, type.AllowedValues);
        Assert.True(viewModel.Validate());
    }

    /// <summary>Redacts an array marked secret from the visible preview while retaining trusted output JSON.</summary>
    [Fact]
    public void SecretArrayValuesAreMaskedInPreview()
    {
        const string schema = """{"type":"object","properties":{"tokens":{"type":"array","x-secret":true,"items":{"type":"string"}}}}""";
        SettingsSchemaFormViewModel viewModel = new();
        viewModel.Load(schema, "{\"tokens\":[\"private-token\"]}");

        Assert.True(viewModel.Validate());
        Assert.Contains("private-token", viewModel.SettingsJson, StringComparison.Ordinal);
        using JsonDocument preview = JsonDocument.Parse(viewModel.ResultJson);
        Assert.Equal("********", preview.RootElement.GetProperty("tokens").GetString());
    }
}
