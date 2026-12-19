using System.Collections.ObjectModel;
using System.Collections.Specialized;
using CommunityToolkit.Mvvm.ComponentModel;
using System.Windows.Input;

namespace SimuKit.Studio.ViewModels;

/// <summary>Graphical scenario step that retains its original JSON fields while its editor projection changes.</summary>
public sealed partial class StudioScenarioStepViewModel : ObservableObject
{
    /// <summary>Creates an editable step row.</summary>
    public StudioScenarioStepViewModel(string id, string actionId)
    {
        _id = id;
        _actionId = actionId;
        Settings.CollectionChanged += Settings_CollectionChanged;
        NestedSteps.CollectionChanged += NestedSteps_CollectionChanged;
        ParallelBranches.CollectionChanged += ParallelBranches_CollectionChanged;
    }

    /// <summary>Stable identifier for the scenario step.</summary>
    [ObservableProperty] private string _id;
    /// <summary>Extensible registered action identifier.</summary>
    [ObservableProperty] private string _actionId;
    /// <summary>Graphical key/value properties for the action settings object.</summary>
    public ObservableCollection<StudioScenarioSettingViewModel> Settings { get; } = [];
    /// <summary>Graphical child workflow for a built-in loop action.</summary>
    public ObservableCollection<StudioScenarioStepViewModel> NestedSteps { get; } = [];
    /// <summary>Graphical branch workflows for the built-in parallel action.</summary>
    public ObservableCollection<StudioScenarioBranchViewModel> ParallelBranches { get; } = [];
    /// <summary>Whether the canonical settings included a branch array, including an empty array.</summary>
    public bool HasParallelBranchArray { get; set; }
    /// <summary>Whether the canonical action settings include a child step array.</summary>
    public bool HasNestedStepArray { get; set; }
    /// <summary>Whether this step is the built-in fixed-iteration loop action.</summary>
    public bool IsLoop => StringComparer.Ordinal.Equals(ActionId, SimuKit.Scenarios.ScenarioActionIds.Loop);
    /// <summary>Whether this step is the built-in parallel action.</summary>
    public bool IsParallel => StringComparer.Ordinal.Equals(ActionId, SimuKit.Scenarios.ScenarioActionIds.Parallel);
    /// <summary>Configured target simulator shown in the workflow summary.</summary>
    public string SimulatorLabel => Settings.FirstOrDefault(setting => StringComparer.Ordinal.Equals(setting.Name, "simulatorId"))?.ValueText ?? "—";
    /// <summary>Compact summary of configured action values, excluding transport-independent timeout settings.</summary>
    public string DetailsLabel
    {
        get
        {
            string[] values = Settings
                .Where(setting => !StringComparer.Ordinal.Equals(setting.Name, "simulatorId") && !StringComparer.Ordinal.Equals(setting.Name, "timeoutMs"))
                .Take(2)
                .Select(setting => $"{setting.Name}: {CompactValue(setting.ValueJson)}")
                .ToArray();
            return values.Length == 0 ? "—" : string.Join(", ", values);
        }
    }
    /// <summary>Raised when an editable step or setting changes.</summary>
    public event EventHandler? Changed;

    /// <summary>Command that removes this child step from its containing loop.</summary>
    public ICommand? RemoveCommand { get; internal set; }
    /// <summary>Command that selects this workflow step in the full scenario properties editor.</summary>
    public ICommand? SelectCommand { get; internal set; }
    /// <summary>Command that moves this child step earlier in its containing workflow.</summary>
    public ICommand? MoveUpCommand { get; internal set; }
    /// <summary>Command that moves this child step later in its containing workflow.</summary>
    public ICommand? MoveDownCommand { get; internal set; }
    /// <summary>Command that adds a default delay child when this step is a loop.</summary>
    public ICommand? AddNestedStepCommand { get; internal set; }
    /// <summary>Command that adds a branch when this step is parallel.</summary>
    public ICommand? AddParallelBranchCommand { get; internal set; }

    internal System.Text.Json.Nodes.JsonObject JsonTemplate { get; set; } = [];

    private void Settings_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.OldItems is not null)
            foreach (StudioScenarioSettingViewModel setting in e.OldItems) setting.Changed -= Setting_Changed;
        if (e.NewItems is not null)
            foreach (StudioScenarioSettingViewModel setting in e.NewItems) setting.Changed += Setting_Changed;
        OnPropertyChanged(nameof(SimulatorLabel));
        OnPropertyChanged(nameof(DetailsLabel));
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void Setting_Changed(object? sender, EventArgs e)
    {
        OnPropertyChanged(nameof(SimulatorLabel));
        OnPropertyChanged(nameof(DetailsLabel));
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private static string CompactValue(string json)
    {
        try
        {
            using System.Text.Json.JsonDocument document = System.Text.Json.JsonDocument.Parse(json);
            string value = document.RootElement.ValueKind == System.Text.Json.JsonValueKind.String
                ? document.RootElement.GetString() ?? string.Empty
                : document.RootElement.GetRawText();
            return value.Length <= 32 ? value : value[..29] + "…";
        }
        catch (System.Text.Json.JsonException) { return "(invalid)"; }
    }

    private void NestedSteps_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.OldItems is not null)
            foreach (StudioScenarioStepViewModel step in e.OldItems) step.Changed -= NestedStep_Changed;
        if (e.NewItems is not null)
        {
            foreach (StudioScenarioStepViewModel step in e.NewItems)
            {
                step.Changed += NestedStep_Changed;
                step.RemoveCommand = new CommunityToolkit.Mvvm.Input.RelayCommand(() => NestedSteps.Remove(step));
                step.MoveUpCommand = new CommunityToolkit.Mvvm.Input.RelayCommand(() => Move(NestedSteps, step, -1));
                step.MoveDownCommand = new CommunityToolkit.Mvvm.Input.RelayCommand(() => Move(NestedSteps, step, 1));
            }
        }
        HasNestedStepArray = true;
        OnPropertyChanged(nameof(HasNestedStepArray));
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void NestedStep_Changed(object? sender, EventArgs e) => Changed?.Invoke(this, EventArgs.Empty);

    private static void Move(ObservableCollection<StudioScenarioStepViewModel> steps, StudioScenarioStepViewModel step, int offset)
    {
        int index = steps.IndexOf(step);
        int target = index + offset;
        if (index >= 0 && target >= 0 && target < steps.Count) steps.Move(index, target);
    }

    private void ParallelBranches_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.OldItems is not null)
            foreach (StudioScenarioBranchViewModel branch in e.OldItems) branch.Changed -= Branch_Changed;
        if (e.NewItems is not null)
            foreach (StudioScenarioBranchViewModel branch in e.NewItems) branch.Changed += Branch_Changed;
        HasParallelBranchArray = true;
        OnPropertyChanged(nameof(HasParallelBranchArray));
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void Branch_Changed(object? sender, EventArgs e) => Changed?.Invoke(this, EventArgs.Empty);

    partial void OnIdChanged(string value) => Changed?.Invoke(this, EventArgs.Empty);
    partial void OnActionIdChanged(string value)
    {
        OnPropertyChanged(nameof(IsLoop));
        OnPropertyChanged(nameof(IsParallel));
        if (AddNestedStepCommand is CommunityToolkit.Mvvm.Input.RelayCommand command) command.NotifyCanExecuteChanged();
        if (AddParallelBranchCommand is CommunityToolkit.Mvvm.Input.RelayCommand parallelCommand) parallelCommand.NotifyCanExecuteChanged();
        Changed?.Invoke(this, EventArgs.Empty);
    }
}

/// <summary>One ordered workflow branch in a graphical parallel scenario action.</summary>
public sealed class StudioScenarioBranchViewModel : ObservableObject
{
    /// <summary>Creates a branch model.</summary>
    public StudioScenarioBranchViewModel() => Steps.CollectionChanged += Steps_CollectionChanged;

    /// <summary>Ordered actions executed in this branch.</summary>
    public ObservableCollection<StudioScenarioStepViewModel> Steps { get; } = [];
    /// <summary>Command that removes this branch from its owner.</summary>
    public ICommand? RemoveCommand { get; internal set; }
    /// <summary>Command that adds a default delay action.</summary>
    public ICommand? AddStepCommand { get; internal set; }
    /// <summary>Raised when a step or branch content changes.</summary>
    public event EventHandler? Changed;

    private void Steps_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.OldItems is not null)
            foreach (StudioScenarioStepViewModel step in e.OldItems) step.Changed -= Step_Changed;
        if (e.NewItems is not null)
        {
            foreach (StudioScenarioStepViewModel step in e.NewItems)
            {
                step.Changed += Step_Changed;
                step.RemoveCommand = new CommunityToolkit.Mvvm.Input.RelayCommand(() => Steps.Remove(step));
                step.MoveUpCommand = new CommunityToolkit.Mvvm.Input.RelayCommand(() => Move(step, -1));
                step.MoveDownCommand = new CommunityToolkit.Mvvm.Input.RelayCommand(() => Move(step, 1));
            }
        }
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void Step_Changed(object? sender, EventArgs e) => Changed?.Invoke(this, EventArgs.Empty);

    private void Move(StudioScenarioStepViewModel step, int offset)
    {
        int index = Steps.IndexOf(step);
        int target = index + offset;
        if (index >= 0 && target >= 0 && target < Steps.Count) Steps.Move(index, target);
    }
}

/// <summary>One scenario action setting whose value remains canonical JSON of any supported JSON kind.</summary>
public sealed partial class StudioScenarioSettingViewModel : ObservableObject
{
    private static readonly string[] AssertionKinds = ["state", "variable"];
    private string _name;
    private string _valueJson;
    private string _valueText;
    private string _editorError = string.Empty;

    /// <summary>Creates a graphical JSON setting row.</summary>
    public StudioScenarioSettingViewModel(string name, string valueJson)
    {
        _name = name;
        _valueJson = valueJson;
        _valueText = GetDisplayText(name, valueJson);
    }

    /// <summary>Setting property name.</summary>
    public string Name
    {
        get => _name;
        set
        {
            if (!SetProperty(ref _name, value)) return;
            OnPropertyChanged(nameof(ValueEditorKind));
            OnPropertyChanged(nameof(IsStringEditor));
            OnPropertyChanged(nameof(IsIntegerEditor));
            OnPropertyChanged(nameof(IsChoiceEditor));
            OnPropertyChanged(nameof(IsJsonEditor));
            OnPropertyChanged(nameof(Choices));
            ValueText = GetDisplayText(_name, _valueJson);
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>JSON representation of the setting value.</summary>
    public string ValueJson
    {
        get => _valueJson;
        set
        {
            if (!SetProperty(ref _valueJson, value)) return;
            string displayText = GetDisplayText(_name, _valueJson);
            if (!StringComparer.Ordinal.Equals(_valueText, displayText))
            {
                _valueText = displayText;
                OnPropertyChanged(nameof(ValueText));
            }
            EditorError = string.Empty;
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Plain text value shown by the typed scenario editor.</summary>
    public string ValueText
    {
        get => _valueText;
        set
        {
            if (!SetProperty(ref _valueText, value)) return;
            if (IsChoiceEditor)
            {
                if (!Choices.Contains(value, StringComparer.Ordinal))
                {
                    EditorError = "Choose one of the supported values.";
                }
                else
                {
                    ValueJson = System.Text.Json.JsonSerializer.Serialize(value);
                    EditorError = string.Empty;
                }
            }
            else if (IsStringEditor)
            {
                ValueJson = System.Text.Json.JsonSerializer.Serialize(value);
                EditorError = string.Empty;
            }
            else if (IsIntegerEditor)
            {
                if (!int.TryParse(value, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int number) || !IsIntegerAllowed(_name, number))
                {
                    EditorError = _name switch
                    {
                        "delayMs" or "timeoutMs" => "Enter a whole number from 0 to 600000.",
                        "iterations" => "Enter a whole number from 1 to 100.",
                        _ => "Enter a whole number."
                    };
                }
                else
                {
                    ValueJson = number.ToString(System.Globalization.CultureInfo.InvariantCulture);
                    EditorError = string.Empty;
                }
            }
        }
    }

    /// <summary>Editor kind selected from the setting's built-in action schema; unknown settings remain JSON.</summary>
    public string ValueEditorKind => _name switch
    {
        "delayMs" or "timeoutMs" or "iterations" => "integer",
        "kind" => "choice",
        "simulatorId" or "state" or "ruleId" or "eventId" or "faultId" or "name" => "text",
        _ => "json"
    };

    /// <summary>Whether this value is edited as a plain string.</summary>
    public bool IsStringEditor => ValueEditorKind == "text";
    /// <summary>Whether this value is edited as a bounded integer.</summary>
    public bool IsIntegerEditor => ValueEditorKind == "integer";
    /// <summary>Whether this value is edited through a supported choice list.</summary>
    public bool IsChoiceEditor => ValueEditorKind == "choice";
    /// <summary>Whether this value is retained in the advanced JSON value editor.</summary>
    public bool IsJsonEditor => ValueEditorKind == "json";
    /// <summary>Options for built-in assertion kind values.</summary>
    public IReadOnlyList<string> Choices => IsChoiceEditor ? AssertionKinds : Array.Empty<string>();
    /// <summary>Validation feedback for typed primitive input.</summary>
    public string EditorError
    {
        get => _editorError;
        private set => SetProperty(ref _editorError, value);
    }

    /// <summary>Command that removes this setting from its owning step.</summary>
    public ICommand? RemoveCommand { get; internal set; }
    /// <summary>Raised when the setting name or canonical JSON value changes.</summary>
    public event EventHandler? Changed;

    private static string GetDisplayText(string name, string json)
    {
        if (name is "kind" or "simulatorId" or "state" or "ruleId" or "eventId" or "faultId" or "name")
        {
            try
            {
                using System.Text.Json.JsonDocument document = System.Text.Json.JsonDocument.Parse(json);
                return document.RootElement.ValueKind == System.Text.Json.JsonValueKind.String
                    ? document.RootElement.GetString() ?? string.Empty
                    : json;
            }
            catch (System.Text.Json.JsonException) { return json; }
        }

        if (name is "delayMs" or "timeoutMs" or "iterations") return json;
        return string.Empty;
    }

    private static bool IsIntegerAllowed(string name, int value) => name switch
    {
        "delayMs" or "timeoutMs" => value is >= 0 and <= 600_000,
        "iterations" => value is >= 1 and <= 100,
        _ => true
    };
}
