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
public partial class SettingsFieldViewModel : ObservableObject
{
    /// <summary>Creates a settings input and its optional enum and type choices.</summary>
    /// <param name="name">JSON property name.</param>
    /// <param name="type">Currently selected scalar type.</param>
    /// <param name="value">Current input text.</param>
    /// <param name="description">Schema description shown to the user.</param>
    /// <param name="required">Whether the property is required.</param>
    /// <param name="secret">Whether the value is sensitive.</param>
    /// <param name="allowedValues">Allowed values from an enum schema.</param>
    /// <param name="typeOptions">Selectable scalar types for a union schema.</param>
    public SettingsFieldViewModel(string name, string type, string value, string description,
        bool required, bool secret, ImmutableArray<string> allowedValues, ImmutableArray<string> typeOptions = default)
    {
        Name = name;
        _type = type;
        _value = value;
        Description = description;
        Required = required;
        IsSecret = secret;
        BaseAllowedValues = allowedValues;
        _allowedValues = allowedValues;
        TypeOptions = typeOptions;
    }

    /// <summary>JSON property name.</summary>
    public string Name { get; }
    /// <summary>JSON Schema scalar type.</summary>
    [ObservableProperty] private string _type;
    /// <summary>Field description shown to the user.</summary>
    public string Description { get; }
    /// <summary>Whether the property is required by the schema.</summary>
    public bool Required { get; }
    /// <summary>Whether the editor should mask this value and omit it from logs.</summary>
    public bool IsSecret { get; }
    /// <summary>Password mask character for secret values; NUL keeps regular settings readable.</summary>
    public char PasswordCharacter => IsSecret ? '●' : '\0';
    /// <summary>Allowed choices for an enum-backed input.</summary>
    public ImmutableArray<string> AllowedValues => _allowedValues;
    /// <summary>Unconditional allowed values declared directly on this property.</summary>
    public ImmutableArray<string> BaseAllowedValues { get; }
    /// <summary>Whether the field uses a fixed set of schema-defined choices.</summary>
    public bool HasAllowedValues => !AllowedValues.IsDefaultOrEmpty;
    /// <summary>Schema scalar types that may be selected for a union-typed property.</summary>
    public ImmutableArray<string> TypeOptions { get; }
    /// <summary>Whether the field presents a type selector.</summary>
    public bool HasTypeChoices => TypeOptions.Length > 1;
    /// <summary>Current editable JSON scalar value.</summary>
    [ObservableProperty]
    private string _value;
    private ImmutableArray<string> _allowedValues;

    internal void SetAllowedValues(ImmutableArray<string> allowedValues)
    {
        if (_allowedValues.SequenceEqual(allowedValues)) return;
        _allowedValues = allowedValues;
        OnPropertyChanged(nameof(AllowedValues));
        OnPropertyChanged(nameof(HasAllowedValues));
    }
}
