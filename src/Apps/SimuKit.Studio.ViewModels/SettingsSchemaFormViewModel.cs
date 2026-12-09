// -----------------------------------------------------------------------
//  <copyright file="SettingsSchemaFormViewModel.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Collections.ObjectModel;
using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Nodes;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace SimuKit.Studio.ViewModels;

/// <summary>Builds a supported JSON Schema form from any selected extension's schema data.</summary>
public partial class SettingsSchemaFormViewModel : ObservableObject
{
    private JsonElement _schema;
    private JsonElement _originalSettings;

    /// <summary>Dynamic schema-derived scalar input fields.</summary>
    public ObservableCollection<SettingsFieldViewModel> Fields { get; } = [];
    /// <summary>Validated JSON settings emitted by <see cref="BuildJson"/>.</summary>
    [ObservableProperty]
    private string _resultJson = "{}";
    /// <summary>Generated settings JSON including in-memory secret values for a trusted caller.</summary>
    public string SettingsJson { get; private set; } = "{}";
    /// <summary>Current form validation result.</summary>
    [ObservableProperty]
    private string _validationMessage = "Load a JSON Schema to generate settings fields.";

    /// <summary>Loads JSON Schema 2020-style object properties and matching settings values.</summary>
    public void Load(string schemaJson, string settingsJson = "{}")
    {
        using JsonDocument schema = JsonDocument.Parse(schemaJson);
        if (!schema.RootElement.TryGetProperty("type", out JsonElement rootType) || rootType.GetString() != "object" ||
            !schema.RootElement.TryGetProperty("properties", out JsonElement properties) || properties.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("Settings forms require an object schema with a properties object.");
        using JsonDocument settings = JsonDocument.Parse(settingsJson);
        if (settings.RootElement.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Plugin settings must be a JSON object.");
        _schema = schema.RootElement.Clone();
        _originalSettings = settings.RootElement.Clone();
        HashSet<string> required = schema.RootElement.TryGetProperty("required", out JsonElement requiredValues)
            ? requiredValues.EnumerateArray().Select(value => value.GetString()!).ToHashSet(StringComparer.Ordinal)
            : new HashSet<string>(StringComparer.Ordinal);
        Fields.Clear();
        foreach (JsonProperty property in properties.EnumerateObject())
        {
            string type = property.Value.TryGetProperty("type", out JsonElement typeElement) ? typeElement.GetString() ?? "object" : "object";
            if (type is not ("string" or "number" or "integer" or "boolean")) continue;
            JsonElement current = settings.RootElement.TryGetProperty(property.Name, out JsonElement setting) ? setting :
                property.Value.TryGetProperty("default", out JsonElement defaultValue) ? defaultValue : default;
            string value = current.ValueKind switch
            {
                JsonValueKind.String => current.GetString() ?? string.Empty,
                JsonValueKind.Undefined => string.Empty,
                _ => current.GetRawText()
            };
            ImmutableArray<string> choices = property.Value.TryGetProperty("enum", out JsonElement enumValues)
                ? enumValues.EnumerateArray().Select(ToDisplayString).ToImmutableArray()
                : [];
            string description = property.Value.TryGetProperty("description", out JsonElement descriptionValue) ? descriptionValue.GetString() ?? string.Empty : string.Empty;
            bool secret = property.Value.TryGetProperty("x-secret", out JsonElement secretValue) && secretValue.ValueKind == JsonValueKind.True;
            SettingsFieldViewModel field = new(property.Name, type, value, description, required.Contains(property.Name), secret, choices);
            field.PropertyChanged += (_, args) => { if (args.PropertyName == nameof(SettingsFieldViewModel.Value)) BuildJson(); };
            Fields.Add(field);
        }
        ResultJson = BuildJson();
        ValidationMessage = Fields.Count == properties.EnumerateObject().Count()
            ? "Settings form loaded from schema. Unsupported nested fields remain preserved in JSON."
            : "Schema loaded. Complex fields remain available in the raw JSON editor.";
    }

    /// <summary>Serializes edited fields while preserving unknown and unsupported nested settings.</summary>
    public string BuildJson()
    {
        if (_schema.ValueKind != JsonValueKind.Object) return ResultJson;
        JsonObject output = JsonNode.Parse(_originalSettings.GetRawText()) as JsonObject ?? new JsonObject();
        try
        {
            foreach (SettingsFieldViewModel field in Fields)
            {
                JsonElement schemaProperty = _schema.GetProperty("properties").GetProperty(field.Name);
                if (field.Value.Length == 0 && !field.Required) { output.Remove(field.Name); continue; }
                JsonNode? value = ParseValue(field, schemaProperty);
                if (value is null && field.Required)
                {
                    ValidationMessage = $"'{field.Name}' is required.";
                    return ResultJson;
                }
                if (value is not null) output[field.Name] = value;
            }
        }
        catch (InvalidDataException exception) { ValidationMessage = exception.Message; return ResultJson; }
        SettingsJson = output.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
        OnPropertyChanged(nameof(SettingsJson));
        ResultJson = CreateRedactedPreview(output);
        ValidationMessage = "Settings satisfy the supported schema fields.";
        return SettingsJson;
    }

    /// <summary>Validates edits and updates the output JSON.</summary>
    public bool Validate()
    {
        _ = BuildJson();
        return ValidationMessage.StartsWith("Settings satisfy", StringComparison.Ordinal);
    }

    /// <summary>Refreshes the serialized settings preview.</summary>
    [RelayCommand]
    private void RefreshJson() => BuildJson();

    /// <summary>Refreshes the preview and reports whether the supported fields are valid.</summary>
    [RelayCommand]
    private void ValidateForm() => Validate();

    private static JsonNode? ParseValue(SettingsFieldViewModel field, JsonElement schema)
    {
        if (field.AllowedValues.Length > 0 && !field.AllowedValues.Contains(field.Value, StringComparer.Ordinal))
            throw new InvalidDataException($"'{field.Name}' must match one of its allowed values.");
        try
        {
            JsonNode? node = field.Type switch
            {
                "string" => JsonValue.Create(field.Value),
                "boolean" when bool.TryParse(field.Value, out bool boolean) => JsonValue.Create(boolean),
                "integer" when long.TryParse(field.Value, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out long integer) => JsonValue.Create(integer),
                "number" when double.TryParse(field.Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double number) && double.IsFinite(number) => JsonValue.Create(number),
                _ => throw new InvalidDataException($"'{field.Name}' must be a valid {field.Type} value.")
            };
            if (node is not null && schema.TryGetProperty("minimum", out JsonElement minimum) &&
                double.TryParse(node.ToJsonString(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double numeric) && numeric < minimum.GetDouble())
                throw new InvalidDataException($"'{field.Name}' is below its schema minimum.");
            if (node is not null && schema.TryGetProperty("maximum", out JsonElement maximum) &&
                double.TryParse(node.ToJsonString(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double maxNumeric) && maxNumeric > maximum.GetDouble())
                throw new InvalidDataException($"'{field.Name}' exceeds its schema maximum.");
            return node;
        }
        catch (FormatException exception) { throw new InvalidDataException($"'{field.Name}' is not valid JSON Schema {field.Type} data.", exception); }
    }

    private static string ToDisplayString(JsonElement value) => value.ValueKind == JsonValueKind.String ? value.GetString() ?? string.Empty : value.GetRawText();

    private string CreateRedactedPreview(JsonObject settings)
    {
        JsonObject preview = (JsonObject)settings.DeepClone();
        foreach (JsonProperty property in _schema.GetProperty("properties").EnumerateObject())
        {
            if (property.Value.TryGetProperty("x-secret", out JsonElement secret) && secret.ValueKind == JsonValueKind.True && preview.ContainsKey(property.Name))
                preview[property.Name] = "********";
        }
        return preview.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
    }
}
