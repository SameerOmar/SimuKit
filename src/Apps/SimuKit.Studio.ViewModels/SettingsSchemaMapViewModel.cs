// -----------------------------------------------------------------------
//  <copyright file="SettingsSchemaMapViewModel.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Collections.Immutable;
using System.Collections.ObjectModel;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace SimuKit.Studio.ViewModels;

/// <summary>A bounded schema-backed JSON object whose keys are supplied by the user.</summary>
public sealed partial class SettingsSchemaMapViewModel : ObservableObject
{
    private readonly JsonElement _schema;
    private readonly JsonElement _valueSchema;
    private readonly Regex? _keyPattern;
    private const int MaximumEntries = 256;

    internal SettingsSchemaMapViewModel(string name, string description, bool required, bool secret, JsonElement schema, JsonElement current)
    {
        Name = name;
        Description = description;
        Required = required;
        IsSecret = secret;
        _schema = schema.Clone();
        if (!_schema.TryGetProperty("additionalProperties", out _valueSchema) || !CanEditValueSchema(_valueSchema))
            throw new InvalidDataException($"Map setting '{name}' must define a supported scalar or object additionalProperties schema.");
        if (_schema.TryGetProperty("propertyNames", out JsonElement propertyNames) &&
            propertyNames.TryGetProperty("pattern", out JsonElement pattern))
        {
            try { _keyPattern = new Regex(pattern.GetString() ?? string.Empty, RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100)); }
            catch (ArgumentException exception) { throw new InvalidDataException($"Map setting '{name}' has an invalid key pattern.", exception); }
        }

        if (current.ValueKind == JsonValueKind.Object)
            foreach (JsonProperty property in current.EnumerateObject()) Entries.Add(CreateEntry(property.Name, property.Value));
        AddEntryCommand = new RelayCommand(AddEntry, () => Entries.Count < MaximumEntries);
        Entries.CollectionChanged += (_, _) => { OnPropertyChanged(nameof(EntryCount)); AddEntryCommand.NotifyCanExecuteChanged(); Changed?.Invoke(this, EventArgs.Empty); };
    }

    /// <summary>JSON property name.</summary>
    public string Name { get; }
    /// <summary>Description presented below the map name.</summary>
    public string Description { get; }
    /// <summary>Whether the containing object requires this map.</summary>
    public bool Required { get; }
    /// <summary>Whether map values are masked in the editor and preview.</summary>
    public bool IsSecret { get; }
    /// <summary>Editable key/value entries.</summary>
    public ObservableCollection<SettingsSchemaMapEntryViewModel> Entries { get; } = [];
    /// <summary>Number of current entries.</summary>
    public int EntryCount => Entries.Count;
    /// <summary>Bounded add command.</summary>
    public IRelayCommand AddEntryCommand { get; }
    /// <summary>Raised after an entry or value changes.</summary>
    public event EventHandler? Changed;

    internal static bool CanEdit(JsonElement schema) =>
        schema.TryGetProperty("additionalProperties", out JsonElement additional) && additional.ValueKind == JsonValueKind.Object &&
        CanEditValueSchema(additional);

    private static bool CanEditValueSchema(JsonElement schema)
    {
        if (!schema.TryGetProperty("type", out JsonElement type)) return false;
        return type.GetString() switch
        {
            "string" or "integer" or "number" or "boolean" => true,
            "object" => true,
            _ => false
        };
    }

    internal JsonObject BuildObject()
    {
        int minimum = ReadBound(_schema, "minProperties", 0);
        int maximum = ReadBound(_schema, "maxProperties", MaximumEntries);
        if (Entries.Count < minimum || Entries.Count > maximum || Entries.Count > MaximumEntries)
            throw new InvalidDataException($"'{Name}' must contain between {minimum} and {maximum} entries (Studio limit {MaximumEntries}).");

        JsonObject output = [];
        foreach (SettingsSchemaMapEntryViewModel entry in Entries)
        {
            string key = entry.Name.Trim();
            if (key.Length is 0 or > 256) throw new InvalidDataException($"'{Name}' keys must contain between 1 and 256 characters.");
            if (output.ContainsKey(key)) throw new InvalidDataException($"'{Name}' contains duplicate key '{key}'.");
            if (_keyPattern is not null)
            {
                try
                {
                    if (!_keyPattern.IsMatch(key)) throw new InvalidDataException($"Key '{key}' in '{Name}' does not match the schema pattern.");
                }
                catch (RegexMatchTimeoutException exception) { throw new InvalidDataException($"Key pattern validation for '{Name}' exceeded its time limit.", exception); }
            }
            output[key] = entry.BuildValue();
        }
        return output;
    }

    private void AddEntry() => Entries.Add(CreateEntry(string.Empty, default));

    private SettingsSchemaMapEntryViewModel CreateEntry(string key, JsonElement value)
    {
        bool valueIsSecret = IsSecret || (_valueSchema.TryGetProperty("x-secret", out JsonElement secret) && secret.ValueKind == JsonValueKind.True);
        SettingsSchemaMapEntryViewModel entry = new(key, _valueSchema, value, valueIsSecret);
        entry.Changed += (_, _) => Changed?.Invoke(this, EventArgs.Empty);
        entry.RemoveCommand = new RelayCommand(() => Entries.Remove(entry));
        return entry;
    }

    private static int ReadBound(JsonElement schema, string name, int fallback) =>
        schema.TryGetProperty(name, out JsonElement value) && value.TryGetInt32(out int bound) ? Math.Clamp(bound, 0, MaximumEntries) : fallback;
}

/// <summary>One editable map key and schema-backed scalar or object value.</summary>
public sealed partial class SettingsSchemaMapEntryViewModel : ObservableObject
{
    private readonly JsonElement _valueSchema;
    private readonly bool _isSecretValue;

    internal SettingsSchemaMapEntryViewModel(string name, JsonElement valueSchema, JsonElement current, bool secret)
    {
        _name = name;
        _valueSchema = valueSchema.Clone();
        _isSecretValue = secret;
        string type = valueSchema.GetProperty("type").GetString()!;
        if (type == "object")
        {
            if (valueSchema.TryGetProperty("properties", out JsonElement properties) && properties.ValueKind == JsonValueKind.Object)
                StructuredObject = new SettingsSchemaObjectViewModel("Value", string.Empty, true, secret, valueSchema, current);
            ObjectJson = current.ValueKind == JsonValueKind.Object ? current.GetRawText() : "{}";
            if (StructuredObject is not null) StructuredObject.Changed += (_, _) => Changed?.Invoke(this, EventArgs.Empty);
            Value = new SettingsFieldViewModel("Value", "string", string.Empty, string.Empty, true, secret, []);
            return;
        }

        string value = current.ValueKind == JsonValueKind.Undefined
            ? valueSchema.TryGetProperty("default", out JsonElement defaultValue) ? defaultValue.ValueKind == JsonValueKind.String ? defaultValue.GetString() ?? string.Empty : defaultValue.GetRawText() : string.Empty
            : current.ValueKind == JsonValueKind.String ? current.GetString() ?? string.Empty : current.GetRawText();
        ImmutableArray<string> choices = valueSchema.TryGetProperty("enum", out JsonElement allowed)
            ? allowed.EnumerateArray().Select(item => item.ValueKind == JsonValueKind.String ? item.GetString() ?? string.Empty : item.GetRawText()).ToImmutableArray()
            : [];
        Value = new SettingsFieldViewModel("Value", type, value,
            valueSchema.TryGetProperty("description", out JsonElement description) ? description.GetString() ?? string.Empty : string.Empty,
            required: true, secret: secret, allowedValues: choices);
        Value.PropertyChanged += (_, args) => { if (args.PropertyName == nameof(SettingsFieldViewModel.Value)) Changed?.Invoke(this, EventArgs.Empty); };
    }

    /// <summary>Map key.</summary>
    [ObservableProperty] private string _name;
    /// <summary>Schema-backed scalar value.</summary>
    public SettingsFieldViewModel Value { get; }
    /// <summary>Whether the map value uses a scalar editor.</summary>
    public bool IsScalarValue => _valueSchema.GetProperty("type").GetString() is "string" or "integer" or "number" or "boolean";
    /// <summary>Whether the scalar map value uses free text instead of an enum selector.</summary>
    public bool IsFreeScalarValue => IsScalarValue && !Value.HasAllowedValues;
    /// <summary>Password mask for the map value editor.</summary>
    public char ValuePasswordCharacter => _isSecretValue ? '●' : '\0';
    /// <summary>Password mask for the advanced object JSON editor.</summary>
    public char ObjectValuePasswordCharacter => _isSecretValue ? '●' : '\0';
    /// <summary>Whether the map value uses an object editor.</summary>
    public bool IsObjectValue => _valueSchema.GetProperty("type").GetString() == "object";
    /// <summary>Whether the object value has a nested schema form.</summary>
    public bool UsesStructuredObject => StructuredObject is not null;
    /// <summary>Whether the object value needs the advanced JSON object editor.</summary>
    public bool UsesJsonObjectEditor => IsObjectValue && StructuredObject is null;
    /// <summary>Recursive graphical editor for schema-described object values.</summary>
    public SettingsSchemaObjectViewModel? StructuredObject { get; }
    /// <summary>Bounded JSON editor value for object maps without a child properties schema.</summary>
    [ObservableProperty] private string _objectJson = "{}";
    /// <summary>Command that removes this entry.</summary>
    public IRelayCommand RemoveCommand { get; internal set; } = new RelayCommand(static () => { });
    /// <summary>Raised after key or value edits.</summary>
    public event EventHandler? Changed;
    internal JsonNode? BuildValue()
    {
        if (IsScalarValue) return SettingsSchemaFormViewModel.ParseValue(Value, _valueSchema);
        if (StructuredObject is not null) return StructuredObject.BuildValue();
        if (ObjectJson.Length > 4_096) throw new InvalidDataException("Map object values are limited to 4,096 characters.");
        try
        {
            return JsonNode.Parse(ObjectJson) is JsonObject value
                ? value
                : throw new InvalidDataException("Map object values must be JSON objects.");
        }
        catch (JsonException exception) { throw new InvalidDataException("Map object values must contain valid JSON.", exception); }
    }

    partial void OnNameChanged(string value) => Changed?.Invoke(this, EventArgs.Empty);
    partial void OnObjectJsonChanged(string value) => Changed?.Invoke(this, EventArgs.Empty);
}
