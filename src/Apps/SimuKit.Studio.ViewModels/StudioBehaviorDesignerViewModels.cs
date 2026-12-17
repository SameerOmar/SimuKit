// -----------------------------------------------------------------------
//  <copyright file="StudioBehaviorDesignerViewModels.cs" company="Excerya">
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace SimuKit.Studio.ViewModels;

/// <summary>A behavior state node with workspace-local diagram coordinates.</summary>
public partial class StudioBehaviorStateViewModel : ObservableObject
{
    /// <summary>Creates a state node.</summary>
    public StudioBehaviorStateViewModel(string name, double x, double y, bool isInitial) { _name = name; OriginalName = name; _x = x; _y = y; _isInitial = isInitial; }
    /// <summary>Profile identifier from the last successful synchronization.</summary>
    public string OriginalName { get; private set; }
    /// <summary>Records the current identifier as the synchronized profile value.</summary>
    public void AcceptCurrentName() => OriginalName = Name;
    /// <summary>Portable state identifier.</summary>
    [ObservableProperty] private string _name;
    /// <summary>Horizontal position in the current diagram view; never serialized to the profile.</summary>
    [ObservableProperty] private double _x;
    /// <summary>Vertical position in the current diagram view; never serialized to the profile.</summary>
    [ObservableProperty] private double _y;
    /// <summary>Whether this is the initial runtime state.</summary>
    [ObservableProperty] private bool _isInitial;
    /// <summary>Whether this node is selected in the current editor.</summary>
    [ObservableProperty] private bool _isSelected;
}

/// <summary>A rendered state edge derived from rule transitions or event setState actions.</summary>
public sealed class StudioBehaviorTransitionViewModel : ObservableObject
{
    /// <summary>Creates a state transition edge.</summary>
    public StudioBehaviorTransitionViewModel(string trigger, StudioBehaviorStateViewModel source, StudioBehaviorStateViewModel target, int lane = 0, bool showLabel = true, int labelLane = 0, StudioRuleViewModel? rule = null, StudioSimulatorEventViewModel? simulatorEvent = null, StudioRuleActionViewModel? action = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(target);
        Trigger = trigger; Source = source; Target = target; Lane = Math.Max(0, lane); ShowLabel = showLabel; LabelLane = Math.Max(0, labelLane);
        Rule = rule; SimulatorEvent = simulatorEvent; Action = action;
        source.PropertyChanged += StateChanged; target.PropertyChanged += StateChanged;
    }
    /// <summary>Rule or event that causes the transition.</summary>
    public string Trigger { get; }
    /// <summary>Source state node.</summary>
    public StudioBehaviorStateViewModel Source { get; }
    /// <summary>Destination state node.</summary>
    public StudioBehaviorStateViewModel Target { get; }
    /// <summary>Parallel edge lane used to keep repeated transitions visually distinct.</summary>
    public int Lane { get; }
    /// <summary>Whether the trigger label is already represented by another edge to the same target.</summary>
    public bool ShowLabel { get; }
    /// <summary>Stable label row for transitions that share a destination.</summary>
    public int LabelLane { get; }
    /// <summary>Rule whose transition destination produced this edge, when rule-backed.</summary>
    public StudioRuleViewModel? Rule { get; }
    /// <summary>Event whose state action produced this edge, when event-backed.</summary>
    public StudioSimulatorEventViewModel? SimulatorEvent { get; }
    /// <summary>Specific state action represented by this edge, when event-backed.</summary>
    public StudioRuleActionViewModel? Action { get; }
    /// <summary>Line start x coordinate.</summary>
    public double StartX => Source.X + 106;
    /// <summary>Line start y coordinate.</summary>
    public double StartY => Source.Y + 24;
    /// <summary>Line end x coordinate.</summary>
    public double EndX => Target.X;
    /// <summary>Line end y coordinate.</summary>
    public double EndY => Target.Y + 24;
    /// <summary>Label x coordinate.</summary>
    public double LabelX => (StartX + EndX) / 2;
    /// <summary>Label y coordinate.</summary>
    public double LabelY => (StartY + EndY) / 2 - 16;
    private void StateChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        OnPropertyChanged(nameof(StartX)); OnPropertyChanged(nameof(StartY)); OnPropertyChanged(nameof(EndX)); OnPropertyChanged(nameof(EndY));
        OnPropertyChanged(nameof(LabelX)); OnPropertyChanged(nameof(LabelY));
    }
}

/// <summary>A typed behavior variable and its portable JSON initial value.</summary>
public partial class StudioBehaviorVariableViewModel : ObservableObject
{
    /// <summary>JSON kinds recognized by the Studio's behavior variable model.</summary>
    public IReadOnlyList<string> DataTypes { get; } = ["string", "integer", "number", "boolean", "object", "array", "null"];

    /// <summary>Creates an editable variable.</summary>
    public StudioBehaviorVariableViewModel(string name, string dataType, string initialValueJson, JsonNode? original = null)
    { _name = name; _dataType = dataType; _initialValueJson = initialValueJson; Original = original?.DeepClone(); }
    /// <summary>Cloned value node used to retain non-object JSON values.</summary>
    public JsonNode? Original { get; }
    /// <summary>Portable variable name.</summary>
    [ObservableProperty] private string _name;
    /// <summary>JSON value kind displayed by the editor.</summary>
    [ObservableProperty] private string _dataType;
    /// <summary>Initial variable value as JSON.</summary>
    [ObservableProperty] private string _initialValueJson;
}

/// <summary>A simulator event with editable parameters and ordered behavior actions.</summary>
public partial class StudioSimulatorEventViewModel : ObservableObject
{
    /// <summary>Creates an event editor model.</summary>
    public StudioSimulatorEventViewModel(string id, string displayName, string requiredState, string parametersJson, JsonObject original)
    { ArgumentNullException.ThrowIfNull(original); _id = id; _displayName = displayName; _requiredState = requiredState; _parametersJson = parametersJson; Original = (JsonObject)original.DeepClone(); RefreshParametersFromJson(); }
    /// <summary>Cloned event declaration used to preserve extension properties.</summary>
    public JsonObject Original { get; }
    /// <summary>Portable event identifier.</summary>
    [ObservableProperty] private string _id;
    /// <summary>Optional event label shown in the editor.</summary>
    [ObservableProperty] private string _displayName;
    /// <summary>Optional required current state.</summary>
    [ObservableProperty] private string _requiredState;
    /// <summary>Event parameter definitions encoded as an object.</summary>
    [ObservableProperty] private string _parametersJson;
    /// <summary>Graphical parameter declarations synchronized with the advanced JSON object.</summary>
    public ObservableCollection<StudioEventParameterViewModel> Parameters { get; } = [];
    /// <summary>Whether parameter collection changes are part of JSON synchronization.</summary>
    public bool IsSynchronizingParameters { get; private set; }
    /// <summary>Ordered action definitions executed by this event.</summary>
    public ObservableCollection<StudioRuleActionViewModel> Actions { get; } = [];

    partial void OnParametersJsonChanged(string value)
    {
        if (!IsSynchronizingParameters) RefreshParametersFromJson();
    }

    /// <summary>Reloads graphical parameter rows from a valid JSON object without discarding them on invalid JSON.</summary>
    public void RefreshParametersFromJson()
    {
        JsonObject? definitions;
        try { definitions = JsonNode.Parse(ParametersJson) as JsonObject; }
        catch (JsonException) { return; }
        if (definitions is null) return;
        IsSynchronizingParameters = true;
        try
        {
            Parameters.Clear();
            foreach ((string name, JsonNode? node) in definitions)
            {
                JsonObject definition = node as JsonObject ?? new JsonObject();
                string type = definition["type"]?.GetValue<string>() ?? "string";
                string allowed = definition["allowedValues"]?.ToJsonString(new JsonSerializerOptions { WriteIndented = true }) ?? "[]";
                Parameters.Add(new StudioEventParameterViewModel(name, type, allowed, definition));
            }
        }
        finally { IsSynchronizingParameters = false; }
    }

    /// <summary>Writes graphical parameter rows to the canonical JSON object, retaining unknown per-parameter settings.</summary>
    public void CommitParametersFromGraphical()
    {
        if (IsSynchronizingParameters) return;
        JsonObject definitions = [];
        HashSet<string> names = new(StringComparer.Ordinal);
        foreach (StudioEventParameterViewModel parameter in Parameters)
        {
            if (string.IsNullOrWhiteSpace(parameter.Name) || !names.Add(parameter.Name)) throw new InvalidDataException("Event parameter names must be non-empty and unique.");
            if (string.IsNullOrWhiteSpace(parameter.DataType)) throw new InvalidDataException($"Event parameter '{parameter.Name}' requires a type.");
            JsonObject definition = (JsonObject)parameter.Original.DeepClone();
            definition["type"] = parameter.DataType;
            if (parameter.HasAllowedValues)
                definition["allowedValues"] = JsonNode.Parse(parameter.AllowedValuesJson) as JsonArray ?? throw new InvalidDataException($"Event parameter '{parameter.Name}' allowed values must be a JSON array.");
            else
                definition.Remove("allowedValues");
            definitions[parameter.Name] = definition;
        }
        string json = definitions.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
        if (StringComparer.Ordinal.Equals(ParametersJson, json)) return;
        IsSynchronizingParameters = true;
        try { ParametersJson = json; }
        finally { IsSynchronizingParameters = false; }
    }
}

/// <summary>A graphical parameter definition for a manually triggered behavior event.</summary>
public partial class StudioEventParameterViewModel : ObservableObject
{
    private bool _syncingAllowedValues;

    /// <summary>Scalar types accepted by the generic behavior event parameter validator.</summary>
    public IReadOnlyList<string> DataTypes { get; } = ["string", "integer", "number", "boolean"];

    /// <summary>Creates a parameter row.</summary>
    public StudioEventParameterViewModel(string name, string dataType, string allowedValuesJson, JsonObject original)
    {
        ArgumentNullException.ThrowIfNull(original);
        _name = name; _dataType = dataType; _allowedValuesJson = allowedValuesJson;
        _hasAllowedValues = original.ContainsKey("allowedValues"); Original = (JsonObject)original.DeepClone();
        AllowedValueOptions.CollectionChanged += AllowedValueOptions_CollectionChanged;
        RefreshAllowedValuesFromJson(allowedValuesJson);
    }
    /// <summary>Cloned schema definition retaining fields outside the graphical subset.</summary>
    public JsonObject Original { get; }
    /// <summary>Parameter key in the event parameter object.</summary>
    [ObservableProperty] private string _name;
    /// <summary>JSON Schema primitive type.</summary>
    [ObservableProperty] private string _dataType;
    /// <summary>Allowed values encoded as a JSON array.</summary>
    [ObservableProperty] private string _allowedValuesJson;
    /// <summary>Whether an allowed-values constraint is present; an absent constraint differs from an empty array.</summary>
    [ObservableProperty] private bool _hasAllowedValues;
    /// <summary>Graphical scalar rows for the allowed-values constraint.</summary>
    public ObservableCollection<StudioEventAllowedValueViewModel> AllowedValueOptions { get; } = [];
    /// <summary>Validation status for the graphical allowed-values list.</summary>
    [ObservableProperty] private string _allowedValuesStatus = string.Empty;

    partial void OnDataTypeChanged(string value)
    {
        OnPropertyChanged(nameof(DataTypes));
        CommitAllowedValuesFromGraphical();
    }

    partial void OnHasAllowedValuesChanged(bool value) => CommitAllowedValuesFromGraphical();

    partial void OnAllowedValuesJsonChanged(string value)
    {
        if (_syncingAllowedValues) return;
        RefreshAllowedValuesFromJson(value);
        HasAllowedValues = true;
    }

    /// <summary>Creates a valid default scalar option and includes it in the constraint.</summary>
    [RelayCommand]
    private void AddAllowedValue()
    {
        HasAllowedValues = true;
        AllowedValueOptions.Add(new(DataType switch
        {
            "integer" or "number" => "0",
            "boolean" => "false",
            _ => string.Empty
        }));
    }

    /// <summary>Removes one allowed scalar option.</summary>
    [RelayCommand]
    private void RemoveAllowedValue(StudioEventAllowedValueViewModel? value)
    {
        if (value is not null) AllowedValueOptions.Remove(value);
    }

    private void RefreshAllowedValuesFromJson(string json)
    {
        JsonArray? values;
        try { values = JsonNode.Parse(json) as JsonArray; }
        catch (JsonException) { return; }
        if (values is null) return;
        _syncingAllowedValues = true;
        try
        {
            foreach (StudioEventAllowedValueViewModel item in AllowedValueOptions) item.PropertyChanged -= AllowedValue_PropertyChanged;
            AllowedValueOptions.Clear();
            foreach (JsonNode? value in values)
            {
                string text = value is JsonValue scalar && scalar.TryGetValue(out string? stringValue)
                    ? stringValue ?? string.Empty
                    : value?.ToJsonString() ?? "null";
                StudioEventAllowedValueViewModel item = new(text);
                AllowedValueOptions.Add(item);
            }
        }
        finally { _syncingAllowedValues = false; }
        AllowedValuesStatus = string.Empty;
    }

    private void AllowedValueOptions_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.OldItems is not null) foreach (StudioEventAllowedValueViewModel item in e.OldItems) item.PropertyChanged -= AllowedValue_PropertyChanged;
        if (e.NewItems is not null) foreach (StudioEventAllowedValueViewModel item in e.NewItems) item.PropertyChanged += AllowedValue_PropertyChanged;
        CommitAllowedValuesFromGraphical();
    }

    private void AllowedValue_PropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e) => CommitAllowedValuesFromGraphical();

    private void CommitAllowedValuesFromGraphical()
    {
        if (_syncingAllowedValues || !HasAllowedValues) return;
        JsonArray values = [];
        foreach (StudioEventAllowedValueViewModel option in AllowedValueOptions)
        {
            JsonNode? value = DataType switch
            {
                "string" => JsonValue.Create(option.Text),
                "integer" when long.TryParse(option.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out long integer) => JsonValue.Create(integer),
                "number" when decimal.TryParse(option.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out decimal number) => JsonValue.Create(number),
                "boolean" when bool.TryParse(option.Text, out bool boolean) => JsonValue.Create(boolean),
                _ => null
            };
            if (value is null)
            {
                AllowedValuesStatus = $"Enter a valid {DataType} value in each allowed-value row.";
                return;
            }
            values.Add(value);
        }

        _syncingAllowedValues = true;
        try
        {
            AllowedValuesJson = values.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
            AllowedValuesStatus = values.Count == 0 ? "An empty allowed-values list rejects every value." : string.Empty;
        }
        finally { _syncingAllowedValues = false; }
    }

}

/// <summary>A scalar allowed-value row in an event parameter editor.</summary>
public partial class StudioEventAllowedValueViewModel : ObservableObject
{
    /// <summary>Creates an allowed-value row.</summary>
    public StudioEventAllowedValueViewModel(string text) => _text = text;

    /// <summary>Scalar text parsed according to its owning event parameter's type.</summary>
    [ObservableProperty] private string _text;
}

/// <summary>A value editor projected from an active simulator event's declared parameter schema.</summary>
public partial class StudioLiveEventParameterViewModel : ObservableObject
{
    /// <summary>Creates an editor for one runtime event parameter.</summary>
    public StudioLiveEventParameterViewModel(string name, string dataType, string initialValue, IReadOnlyList<string> allowedValues)
    { Name = name; DataType = dataType; _value = initialValue; AllowedValues = allowedValues; }

    /// <summary>Parameter name from the portable event schema.</summary>
    public string Name { get; }
    /// <summary>Declared JSON primitive type.</summary>
    public string DataType { get; }
    /// <summary>Allowed display values, or an empty list for free-form input.</summary>
    public IReadOnlyList<string> AllowedValues { get; }
    /// <summary>Whether the definition restricts values to its enumerated options.</summary>
    public bool HasAllowedValues => AllowedValues.Count > 0;
    /// <summary>Whether this value uses a free-form scalar input.</summary>
    public bool IsFreeForm => !HasAllowedValues;
    /// <summary>Current scalar value represented as text.</summary>
    [ObservableProperty] private string _value;
}
