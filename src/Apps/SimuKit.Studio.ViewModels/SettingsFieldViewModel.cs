// -----------------------------------------------------------------------
//  <copyright file="SettingsFieldViewModel.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using CommunityToolkit.Mvvm.ComponentModel;
using System.Collections.Immutable;

namespace SimuKit.Studio.ViewModels;

/// <summary>One schema-derived settings input, independent of plugin identifiers.</summary>
public partial class SettingsFieldViewModel(string name, string type, string value, string description,
    bool required, bool secret, ImmutableArray<string> allowedValues) : ObservableObject
{
    /// <summary>JSON property name.</summary>
    public string Name { get; } = name;
    /// <summary>JSON Schema scalar type.</summary>
    public string Type { get; } = type;
    /// <summary>Field description shown to the user.</summary>
    public string Description { get; } = description;
    /// <summary>Whether the property is required by the schema.</summary>
    public bool Required { get; } = required;
    /// <summary>Whether the editor should mask this value and omit it from logs.</summary>
    public bool IsSecret { get; } = secret;
    /// <summary>Allowed choices for an enum-backed input.</summary>
    public ImmutableArray<string> AllowedValues { get; } = allowedValues;
    /// <summary>Whether the field uses a fixed set of schema-defined choices.</summary>
    public bool HasAllowedValues => !AllowedValues.IsDefaultOrEmpty;
    /// <summary>Current editable JSON scalar value.</summary>
    [ObservableProperty]
    private string _value = value;
}
