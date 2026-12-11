// -----------------------------------------------------------------------
//  <copyright file="StudioBehaviorDesignerViewModels.cs" company="Excerya">
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Collections.ObjectModel;
using System.Text.Json.Nodes;
using CommunityToolkit.Mvvm.ComponentModel;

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
    public StudioBehaviorTransitionViewModel(string trigger, StudioBehaviorStateViewModel source, StudioBehaviorStateViewModel target)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(target);
        Trigger = trigger; Source = source; Target = target;
        source.PropertyChanged += StateChanged; target.PropertyChanged += StateChanged;
    }
    /// <summary>Rule or event that causes the transition.</summary>
    public string Trigger { get; }
    /// <summary>Source state node.</summary>
    public StudioBehaviorStateViewModel Source { get; }
    /// <summary>Destination state node.</summary>
    public StudioBehaviorStateViewModel Target { get; }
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

/// <summary>A device event with editable parameters and ordered behavior actions.</summary>
public partial class StudioDeviceEventViewModel : ObservableObject
{
    /// <summary>Creates an event editor model.</summary>
    public StudioDeviceEventViewModel(string id, string displayName, string requiredState, string parametersJson, JsonObject original)
    { ArgumentNullException.ThrowIfNull(original); _id = id; _displayName = displayName; _requiredState = requiredState; _parametersJson = parametersJson; Original = (JsonObject)original.DeepClone(); }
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
    /// <summary>Ordered action definitions executed by this event.</summary>
    public ObservableCollection<StudioRuleActionViewModel> Actions { get; } = [];
}
