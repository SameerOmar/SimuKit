// -----------------------------------------------------------------------
//  <copyright file="SettingsSchemaFormViewModel.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Collections.ObjectModel;
using System.Collections.Immutable;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace SimuKit.Studio.ViewModels;

/// <summary>Builds a supported JSON Schema form from any selected extension's schema data.</summary>
public partial class SettingsSchemaFormViewModel : ObservableObject
{
    private const int MaximumSchemaBytes = 1_048_576;
    private const int MaximumSettingsBytes = 1_048_576;
    private const int MaximumPropertiesPerObject = 4_096;
    private JsonElement _schema;
    private JsonElement _originalSettings;

    /// <summary>Dynamic schema-derived scalar input fields.</summary>
    public ObservableCollection<SettingsFieldViewModel> Fields { get; } = [];
    /// <summary>Dynamic schema-derived array inputs, including recursively nested arrays.</summary>
    public ObservableCollection<SettingsSchemaArrayViewModel> ArrayFields { get; } = [];
    /// <summary>Dynamic schema-derived nested object inputs.</summary>
    public ObservableCollection<SettingsSchemaObjectViewModel> ObjectFields { get; } = [];
    /// <summary>Dynamic schema-derived key/value map inputs.</summary>
    public ObservableCollection<SettingsSchemaMapViewModel> MapFields { get; } = [];
    /// <summary>Raised after a scalar, array or nested object edit updates the serialized JSON preview.</summary>
    public event EventHandler? Edited;
    /// <summary>Validated JSON settings emitted by <see cref="BuildJson"/>.</summary>
    [ObservableProperty]
    private string _resultJson = "{}";
    /// <summary>Generated settings JSON including in-memory secret values for a trusted caller.</summary>
    public string SettingsJson { get; private set; } = "{}";
    /// <summary>Current form validation result.</summary>
    [ObservableProperty]
    private string _validationMessage = "Load a JSON Schema to generate settings fields.";

    /// <summary>Loads JSON Schema 2020-style object properties and matching settings values.</summary>
    public void Load(string schemaJson, string settingsJson = "{}") => Load(schemaJson, settingsJson, inheritedSecret: false);

    internal void Load(string schemaJson, string settingsJson, bool inheritedSecret)
    {
        if (Encoding.UTF8.GetByteCount(schemaJson) > MaximumSchemaBytes) throw new InvalidDataException("Settings schema exceeds Studio's 1 MiB limit.");
        if (Encoding.UTF8.GetByteCount(settingsJson) > MaximumSettingsBytes) throw new InvalidDataException("Plugin settings exceed Studio's 1 MiB limit.");
        using JsonDocument schema = JsonDocument.Parse(schemaJson);
        if (!schema.RootElement.TryGetProperty("type", out JsonElement rootType) || rootType.GetString() != "object" ||
            !schema.RootElement.TryGetProperty("properties", out JsonElement properties) || properties.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("Settings forms require an object schema with a properties object.");
        using JsonDocument settings = JsonDocument.Parse(settingsJson);
        if (settings.RootElement.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Plugin settings must be a JSON object.");
        if (properties.EnumerateObject().Count() > MaximumPropertiesPerObject)
            throw new InvalidDataException($"Settings objects are limited to {MaximumPropertiesPerObject} schema properties.");
        _schema = schema.RootElement.Clone();
        _originalSettings = settings.RootElement.Clone();
        HashSet<string> required = schema.RootElement.TryGetProperty("required", out JsonElement requiredValues)
            ? requiredValues.EnumerateArray().Select(value => value.GetString()!).ToHashSet(StringComparer.Ordinal)
            : new HashSet<string>(StringComparer.Ordinal);
        Fields.Clear();
        ArrayFields.Clear();
        ObjectFields.Clear();
        MapFields.Clear();
        foreach (JsonProperty property in properties.EnumerateObject())
        {
            JsonElement current = settings.RootElement.TryGetProperty(property.Name, out JsonElement setting) ? setting :
                property.Value.TryGetProperty("default", out JsonElement defaultValue) ? defaultValue : default;
            ImmutableArray<string> typeOptions = GetSchemaTypeOptions(property.Value);
            string type = GetSchemaType(current, typeOptions);
            string description = property.Value.TryGetProperty("description", out JsonElement descriptionValue) ? descriptionValue.GetString() ?? string.Empty : string.Empty;
            bool secret = property.Value.TryGetProperty("x-secret", out JsonElement secretValue) && secretValue.ValueKind == JsonValueKind.True;
            if (type == "array" && property.Value.TryGetProperty("items", out _))
            {
                SettingsSchemaArrayViewModel arrayField = new(property.Name, description, required.Contains(property.Name), secret || inheritedSecret, property.Value, current);
                arrayField.Changed += (_, _) => { BuildJson(); Edited?.Invoke(this, EventArgs.Empty); };
                ArrayFields.Add(arrayField);
                continue;
            }
            if (type == "object" && property.Value.TryGetProperty("properties", out JsonElement childProperties) && childProperties.ValueKind == JsonValueKind.Object)
            {
                SettingsSchemaObjectViewModel objectField = new(property.Name, description, required.Contains(property.Name), secret || inheritedSecret, property.Value, current);
                objectField.Changed += (_, _) => { BuildJson(); Edited?.Invoke(this, EventArgs.Empty); };
                ObjectFields.Add(objectField);
                continue;
            }
            if (type == "object" && SettingsSchemaMapViewModel.CanEdit(property.Value))
            {
                SettingsSchemaMapViewModel mapField = new(property.Name, description, required.Contains(property.Name), secret, property.Value, current);
                mapField.Changed += (_, _) => { BuildJson(); Edited?.Invoke(this, EventArgs.Empty); };
                MapFields.Add(mapField);
                continue;
            }
            if (type is not ("string" or "number" or "integer" or "boolean")) continue;
            string value = current.ValueKind switch
            {
                JsonValueKind.String => current.GetString() ?? string.Empty,
                JsonValueKind.Undefined => string.Empty,
                _ => current.GetRawText()
            };
            ImmutableArray<string> choices = property.Value.TryGetProperty("enum", out JsonElement enumValues)
                ? enumValues.EnumerateArray().Select(ToDisplayString).ToImmutableArray()
                : [];
            SettingsFieldViewModel field = new(property.Name, type, value, description, required.Contains(property.Name), secret || inheritedSecret, choices, typeOptions);
            field.PropertyChanged += (_, args) =>
            {
                if (args.PropertyName is nameof(SettingsFieldViewModel.Value) or nameof(SettingsFieldViewModel.Type))
                {
                    BuildJson();
                    Edited?.Invoke(this, EventArgs.Empty);
                }
            };
            Fields.Add(field);
        }
        ResultJson = BuildJson();
        int supportedCount = Fields.Count + ArrayFields.Count + ObjectFields.Count + MapFields.Count;
        ValidationMessage = supportedCount == properties.EnumerateObject().Count()
            ? "Settings form loaded from schema."
            : "Schema loaded. Unsupported schema fields are preserved but are not editable in this form.";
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
                if (field.Value.Length == 0 && !field.Required)
                {
                    output.Remove(field.Name);
                    continue;
                }
                JsonNode? value = ParseValue(field, schemaProperty);
                if (value is null && field.Required)
                {
                    ValidationMessage = $"'{field.Name}' is required.";
                    return ResultJson;
                }
                if (value is not null) output[field.Name] = value;
            }
            foreach (SettingsSchemaArrayViewModel field in ArrayFields)
            {
                if (field.Items.Count == 0 && !field.Required) { output.Remove(field.Name); continue; }
                output[field.Name] = field.BuildArray();
            }
            foreach (SettingsSchemaObjectViewModel field in ObjectFields)
            {
                if (!field.Required && !field.IsPresent) { output.Remove(field.Name); continue; }
                output[field.Name] = field.BuildValue();
            }
            foreach (SettingsSchemaMapViewModel field in MapFields)
            {
                if (field.Entries.Count == 0 && !field.Required) { output.Remove(field.Name); continue; }
                output[field.Name] = field.BuildObject();
            }
            foreach (SettingsFieldViewModel field in Fields)
            {
                ImmutableArray<string> allowedValues = GetConditionalAllowedValues(_schema, field.Name, output, field.BaseAllowedValues);
                field.SetAllowedValues(allowedValues);
                if (output.ContainsKey(field.Name) && allowedValues.Length > 0 && !allowedValues.Contains(field.Value, StringComparer.Ordinal))
                    throw new InvalidDataException($"'{field.Name}' must match one of its active conditional values.");
            }
            foreach (string requiredName in GetConditionallyRequiredNames(_schema, output))
            {
                if (!output.ContainsKey(requiredName) || output[requiredName] is null ||
                    output[requiredName] is JsonValue scalar && scalar.TryGetValue(out string? text) && text.Length == 0)
                    throw new InvalidDataException($"'{requiredName}' is required by the active settings schema condition.");
            }
        }
        catch (InvalidDataException exception) { ValidationMessage = exception.Message; return ResultJson; }
        string serialized = output.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
        if (Encoding.UTF8.GetByteCount(serialized) > MaximumSettingsBytes)
        {
            ValidationMessage = "Plugin settings exceed Studio's 1 MiB output limit.";
            return ResultJson;
        }
        SettingsJson = serialized;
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

    internal static JsonNode? ParseValue(SettingsFieldViewModel field, JsonElement schema)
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
            if (node is JsonValue stringNode && stringNode.TryGetValue(out string? text))
            {
                if (schema.TryGetProperty("minLength", out JsonElement minLength) && text.Length < minLength.GetInt32())
                    throw new InvalidDataException($"'{field.Name}' is shorter than its schema minimum length.");
                if (schema.TryGetProperty("maxLength", out JsonElement maxLength) && text.Length > maxLength.GetInt32())
                    throw new InvalidDataException($"'{field.Name}' exceeds its schema maximum length.");
                if (schema.TryGetProperty("pattern", out JsonElement pattern))
                {
                    try
                    {
                        if (!Regex.IsMatch(text, pattern.GetString() ?? string.Empty, RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100)))
                            throw new InvalidDataException($"'{field.Name}' does not match its schema pattern.");
                    }
                    catch (RegexMatchTimeoutException exception) { throw new InvalidDataException($"'{field.Name}' pattern validation exceeded its time limit.", exception); }
                }
                if (schema.TryGetProperty("format", out JsonElement format) && format.GetString() == "uri" &&
                    !Uri.TryCreate(text, UriKind.Absolute, out _))
                    throw new InvalidDataException($"'{field.Name}' must be an absolute URI.");
            }
            return node;
        }
        catch (FormatException exception) { throw new InvalidDataException($"'{field.Name}' is not valid JSON Schema {field.Type} data.", exception); }
    }

    private static string ToDisplayString(JsonElement value) => value.ValueKind == JsonValueKind.String ? value.GetString() ?? string.Empty : value.GetRawText();

    private static ImmutableArray<string> GetSchemaTypeOptions(JsonElement schema)
    {
        if (schema.TryGetProperty("type", out JsonElement type))
        {
            if (type.ValueKind == JsonValueKind.String)
                return [type.GetString() ?? "object"];
            if (type.ValueKind == JsonValueKind.Array)
            {
                ImmutableArray<string> types = type.EnumerateArray()
                    .Where(value => value.ValueKind == JsonValueKind.String)
                    .Select(value => value.GetString()!)
                    .ToImmutableArray();
                if (types.Length > 0 && types.All(value => value is "string" or "integer" or "number" or "boolean")) return types;
            }
            return ["object"];
        }
        if (!schema.TryGetProperty("enum", out JsonElement values) || values.ValueKind != JsonValueKind.Array || values.GetArrayLength() == 0)
            return ["object"];
        JsonValueKind kind = values[0].ValueKind;
        return [kind switch
        {
            JsonValueKind.String when values.EnumerateArray().All(value => value.ValueKind == JsonValueKind.String) => "string",
            JsonValueKind.True or JsonValueKind.False when values.EnumerateArray().All(value => value.ValueKind is JsonValueKind.True or JsonValueKind.False) => "boolean",
            JsonValueKind.Number when values.EnumerateArray().All(value => value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out _)) => "integer",
            JsonValueKind.Number when values.EnumerateArray().All(value => value.ValueKind == JsonValueKind.Number) => "number",
            _ => "object"
        }];
    }

    private static string GetSchemaType(JsonElement current, ImmutableArray<string> options)
    {
        if (options.Length == 1) return options[0];
        if (current.ValueKind != JsonValueKind.Undefined)
        {
            string currentType = current.ValueKind switch
            {
                JsonValueKind.String => "string",
                JsonValueKind.Number when current.TryGetInt64(out _) => "integer",
                JsonValueKind.Number => "number",
                JsonValueKind.True or JsonValueKind.False => "boolean",
                _ => string.Empty
            };
            if (options.Contains(currentType, StringComparer.Ordinal)) return currentType;
        }
        return options[0];
    }

    private static HashSet<string> GetConditionallyRequiredNames(JsonElement schema, JsonObject settings)
    {
        HashSet<string> required = schema.TryGetProperty("required", out JsonElement rootRequired)
            ? rootRequired.EnumerateArray().Select(value => value.GetString()!).ToHashSet(StringComparer.Ordinal)
            : new HashSet<string>(StringComparer.Ordinal);
        if (!schema.TryGetProperty("allOf", out JsonElement allOf) || allOf.ValueKind != JsonValueKind.Array) return required;

        foreach (JsonElement branch in allOf.EnumerateArray())
        {
            if (!branch.TryGetProperty("if", out JsonElement condition) || !branch.TryGetProperty("then", out JsonElement thenSchema)) continue;
            if (ConditionMatches(condition, settings) && thenSchema.TryGetProperty("required", out JsonElement conditionalRequired))
                foreach (JsonElement name in conditionalRequired.EnumerateArray()) required.Add(name.GetString()!);
        }
        return required;
    }

    private static ImmutableArray<string> GetConditionalAllowedValues(JsonElement schema, string fieldName, JsonObject settings,
        ImmutableArray<string> baseValues)
    {
        ImmutableArray<string> result = baseValues;
        if (!schema.TryGetProperty("allOf", out JsonElement allOf) || allOf.ValueKind != JsonValueKind.Array) return result;
        foreach (JsonElement branch in allOf.EnumerateArray())
        {
            if (!branch.TryGetProperty("if", out JsonElement condition) || !ConditionMatches(condition, settings) ||
                !branch.TryGetProperty("then", out JsonElement thenSchema) ||
                !thenSchema.TryGetProperty("properties", out JsonElement conditionalProperties) ||
                !conditionalProperties.TryGetProperty(fieldName, out JsonElement fieldSchema) ||
                !fieldSchema.TryGetProperty("enum", out JsonElement enumValues) || enumValues.ValueKind != JsonValueKind.Array)
                continue;
            result = enumValues.EnumerateArray().Select(ToDisplayString).ToImmutableArray();
        }
        return result;
    }

    private static bool ConditionMatches(JsonElement condition, JsonObject settings)
    {
        if (condition.TryGetProperty("required", out JsonElement conditionRequired))
            foreach (JsonElement name in conditionRequired.EnumerateArray())
                if (!settings.ContainsKey(name.GetString()!)) return false;
        if (!condition.TryGetProperty("properties", out JsonElement conditionProperties)) return true;
        foreach (JsonProperty constraint in conditionProperties.EnumerateObject())
        {
            if (!constraint.Value.TryGetProperty("const", out JsonElement expected)) return false;
            if (!settings.TryGetPropertyValue(constraint.Name, out JsonNode? actual) ||
                !JsonNode.DeepEquals(actual, JsonNode.Parse(expected.GetRawText()))) return false;
        }
        return true;
    }

    private string CreateRedactedPreview(JsonObject settings)
    {
        JsonObject preview = (JsonObject)settings.DeepClone();
        foreach (JsonProperty property in _schema.GetProperty("properties").EnumerateObject())
        {
            if (preview.TryGetPropertyValue(property.Name, out JsonNode? value))
                preview[property.Name] = RedactSchemaValue(value, property.Value);
        }
        return preview.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
    }

    private static JsonNode? RedactSchemaValue(JsonNode? value, JsonElement schema)
    {
        if (schema.TryGetProperty("x-secret", out JsonElement secret) && secret.ValueKind == JsonValueKind.True)
            return JsonValue.Create("********");
        if (value is JsonArray array && schema.TryGetProperty("items", out JsonElement itemSchema))
        {
            JsonArray redacted = [];
            foreach (JsonNode? item in array) redacted.Add(RedactSchemaValue(item, itemSchema));
            return redacted;
        }
        if (value is JsonObject obj && schema.TryGetProperty("properties", out JsonElement properties) && properties.ValueKind == JsonValueKind.Object)
        {
            JsonObject redacted = (JsonObject)obj.DeepClone();
            foreach (JsonProperty property in properties.EnumerateObject())
                if (redacted.TryGetPropertyValue(property.Name, out JsonNode? child))
                    redacted[property.Name] = RedactSchemaValue(child, property.Value);
            if (schema.TryGetProperty("additionalProperties", out JsonElement additionalSchema) && additionalSchema.ValueKind == JsonValueKind.Object)
                foreach ((string key, JsonNode? child) in obj)
                    if (!properties.TryGetProperty(key, out _) && redacted.ContainsKey(key))
                        redacted[key] = RedactSchemaValue(child, additionalSchema);
            return redacted;
        }
        if (value is JsonObject map && schema.TryGetProperty("additionalProperties", out JsonElement valueSchema) && valueSchema.ValueKind == JsonValueKind.Object)
        {
            JsonObject redacted = [];
            foreach ((string key, JsonNode? child) in map) redacted[key] = RedactSchemaValue(child, valueSchema);
            return redacted;
        }
        return value?.DeepClone();
    }
}
