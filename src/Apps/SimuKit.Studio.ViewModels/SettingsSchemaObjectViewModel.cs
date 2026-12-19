// -----------------------------------------------------------------------
//  <copyright file="SettingsSchemaObjectViewModel.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Text.Json;
using System.Text.Json.Nodes;
using CommunityToolkit.Mvvm.ComponentModel;

namespace SimuKit.Studio.ViewModels;

/// <summary>A recursively schema-backed object property within an extension settings form.</summary>
public sealed class SettingsSchemaObjectViewModel : ObservableObject
{
    private bool _isPresent;

    internal SettingsSchemaObjectViewModel(string name, string description, bool required, bool inheritedSecret, JsonElement schema, JsonElement current)
    {
        Name = name;
        Description = description;
        Required = required;
        IsSecret = inheritedSecret || (schema.TryGetProperty("x-secret", out JsonElement secret) && secret.ValueKind == JsonValueKind.True);
        if (current.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null && schema.TryGetProperty("default", out JsonElement defaultValue))
            current = defaultValue;
        _isPresent = current.ValueKind == JsonValueKind.Object;
        string json = _isPresent ? current.GetRawText() : "{}";
        Form = new SettingsSchemaFormViewModel();
        Form.Edited += (_, _) =>
        {
            _isPresent = true;
            Changed?.Invoke(this, EventArgs.Empty);
        };
        Form.Load(schema.GetRawText(), json, IsSecret);
    }

    /// <summary>JSON property name.</summary>
    public string Name { get; }
    /// <summary>Description presented with this nested object.</summary>
    public string Description { get; }
    /// <summary>Whether the containing object requires this property.</summary>
    public bool Required { get; }
    /// <summary>Whether the whole nested object is marked secret.</summary>
    public bool IsSecret { get; }
    /// <summary>Whether the object was present or has been edited.</summary>
    public bool IsPresent => _isPresent;
    /// <summary>Recursive schema form for this object.</summary>
    public SettingsSchemaFormViewModel Form { get; }
    /// <summary>Raised when this object or one of its descendants changes.</summary>
    public event EventHandler? Changed;

    internal JsonNode BuildValue()
    {
        if (!Form.Validate()) throw new InvalidDataException($"'{Name}': {Form.ValidationMessage}");
        return JsonNode.Parse(Form.SettingsJson) as JsonObject
            ?? throw new InvalidDataException($"'{Name}' must contain a JSON object.");
    }
}
