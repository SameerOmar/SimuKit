// -----------------------------------------------------------------------
//  <copyright file="ScenarioViewModel.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SimuKit.Studio.Core;

namespace SimuKit.Studio.ViewModels;

/// <summary>Loads, graphically edits, validates, saves and runs workspace-contained data-only scenarios.</summary>
public partial class ScenarioViewModel : ObservableObject
{
    private const int MaximumScenarioBytes = 4 * 1024 * 1024;
    private const int MaximumGraphicalWorkflowDepth = 16;
    private static readonly JsonSerializerOptions IndentedJson = new() { WriteIndented = true };
    private readonly WorkspaceViewModel _workspace;
    private readonly IStudioDialogs _dialogs;
    private readonly IStudioSimulationController _simulation;
    private string _savedJson = string.Empty;
    private bool _syncingSteps;
    private const int MaximumVisibleRunSteps = 2_000;
    private SimuKit.Scenarios.ScenarioRunReport? _lastRunReport;

    /// <summary>Creates the scenario editor around the existing workspace and simulation services.</summary>
    public ScenarioViewModel(WorkspaceViewModel workspace, IStudioDialogs dialogs, IStudioSimulationController simulation)
    {
        _workspace = workspace;
        _dialogs = dialogs;
        _simulation = simulation;
        Steps.CollectionChanged += Steps_CollectionChanged;
        _workspace.PropertyChanged += Workspace_PropertyChanged;
    }

    /// <summary>Selected scenario path restricted to the active workspace root.</summary>
    [ObservableProperty] private string? _scenarioPath;
    /// <summary>Canonical scenario JSON text.</summary>
    [ObservableProperty] private string _scenarioJson = string.Empty;
    /// <summary>Scenario validation or run report.</summary>
    [ObservableProperty] private string _result = "Open or create a scenario in the active workspace.";
    /// <summary>Graph synchronization and save status.</summary>
    [ObservableProperty] private string _editorStatus = "Scenario steps are edited in the workflow table.";
    /// <summary>Selected graphical workflow step.</summary>
    [ObservableProperty] private StudioScenarioStepViewModel? _selectedStep;
    /// <summary>Selected top-level table row; nested steps are selected independently in the properties editor.</summary>
    [ObservableProperty] private StudioScenarioStepViewModel? _selectedWorkflowStep;
    /// <summary>Graphical editor for the scenario-wide timeout value.</summary>
    [ObservableProperty] private string _scenarioTimeoutMsText = string.Empty;
    /// <summary>Timeout used when a new scenario draft is created.</summary>
    [ObservableProperty] private int _defaultTimeoutMilliseconds = 30_000;
    /// <summary>Graphical editor for the maximum scenario step budget.</summary>
    [ObservableProperty] private string _scenarioStepBudgetText = string.Empty;

    /// <summary>Graphical workflow steps projected from canonical scenario JSON.</summary>
    public ObservableCollection<StudioScenarioStepViewModel> Steps { get; } = [];
    /// <summary>Actual per-step results from the latest locally executed scenario, capped for display.</summary>
    public ObservableCollection<StudioScenarioRunStepViewModel> RunHistory { get; } = [];
    /// <summary>Whether the latest run has at least one actual step result.</summary>
    public bool HasRunHistory => RunHistory.Count > 0;
    /// <summary>Describes whether the latest run contains reportable step results.</summary>
    public string RunHistorySummary => _lastRunReport is null
        ? "No scenario run has produced step results in this session."
        : _lastRunReport.Steps.Length > MaximumVisibleRunSteps
            ? $"Showing {MaximumVisibleRunSteps.ToString(CultureInfo.InvariantCulture)} of {_lastRunReport.Steps.Length.ToString(CultureInfo.InvariantCulture)} actual step results from {_lastRunReport.ScenarioId}."
            : $"{RunHistory.Count.ToString(CultureInfo.InvariantCulture)} actual step result(s) from {_lastRunReport.ScenarioId}.";
    /// <summary>Short run duration summary or the current truthful non-run status.</summary>
    public string LastRunDetail => _lastRunReport is null
        ? Result
        : $"{Math.Max(0, (_lastRunReport.CompletedAt - _lastRunReport.StartedAt).TotalSeconds).ToString("0.##", CultureInfo.InvariantCulture)} s · {_lastRunReport.Steps.Length.ToString(CultureInfo.InvariantCulture)} step result(s)";
    /// <summary>Whether a scenario document is open.</summary>
    public bool HasScenario => ScenarioPath is not null;
    /// <summary>Whether the current scenario draft differs from its last saved contents.</summary>
    public bool HasUnsavedChanges => !StringComparer.Ordinal.Equals(ScenarioJson, _savedJson);
    /// <summary>Whether a scenario can be saved to its workspace-contained destination.</summary>
    public bool CanSaveScenario => HasScenario && _workspace.Document is not null;
    /// <summary>Whether the saved scenario can run against the active simulation session.</summary>
    public bool CanRunScenario => CanSaveScenario && _workspace.IsRunning && !HasUnsavedChanges && ValidateDraft().IsValid;
    /// <summary>Scenario identifier displayed in the header.</summary>
    public string ScenarioId => ReadStringProperty(ScenarioJson, "id") ?? "No scenario selected";
    /// <summary>Current step count displayed in the summary.</summary>
    public int StepCount => Steps.Count;
    /// <summary>Current workspace simulator count displayed beside the scenario.</summary>
    public int WorkspaceSimulatorCount => _workspace.DashboardSimulatorCount;
    /// <summary>Last scenario result or a truthful no-run label.</summary>
    public string LastRunLabel
    {
        get
        {
            return _lastRunReport?.Status switch
            {
                SimuKit.Scenarios.ScenarioRunStatus.Succeeded => "Passed",
                SimuKit.Scenarios.ScenarioRunStatus.Failed => "Failed",
                SimuKit.Scenarios.ScenarioRunStatus.TimedOut => "Timed out",
                SimuKit.Scenarios.ScenarioRunStatus.Cancelled => "Canceled",
                _ => "Not run"
            };
        }
    }

    /// <summary>Selects and loads a workspace-contained scenario JSON file.</summary>
    [RelayCommand]
    private async Task OpenAsync(CancellationToken cancellationToken)
    {
        if (_workspace.Document is null) { Result = "Open a workspace first."; return; }
        string? path = await _dialogs.OpenScenarioAsync(_workspace.Document.Root, cancellationToken).ConfigureAwait(true);
        if (path is null) return;
        await LoadScenarioAsync(path, cancellationToken).ConfigureAwait(true);
    }

    /// <summary>Loads a scenario path selected by the user, restricted to the active workspace.</summary>
    public async Task LoadScenarioAsync(string path, CancellationToken cancellationToken = default)
    {
        if (_workspace.Document is null) { Result = "Open a workspace first."; return; }
        try
        {
            string fullPath = EnsureWorkspacePath(path, _workspace.Document.Root);
            FileInfo info = new(fullPath);
            if (!info.Exists) throw new FileNotFoundException("Scenario file was not found.", fullPath);
            if (info.Length > MaximumScenarioBytes) throw new InvalidDataException("Scenario JSON cannot exceed 4 MiB.");
            ScenarioPath = fullPath;
            ScenarioJson = await File.ReadAllTextAsync(fullPath, cancellationToken).ConfigureAwait(true);
            _savedJson = ScenarioJson;
            NotifyDocumentStateChanged();
            Result = "Scenario loaded as data. Validate it before running.";
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException or JsonException or OperationCanceledException)
        {
            Result = exception is OperationCanceledException ? "Scenario load was canceled." : exception.Message;
        }
    }

    /// <summary>Creates a new in-memory scenario draft at a path selected under the workspace root.</summary>
    [RelayCommand]
    private async Task NewAsync(CancellationToken cancellationToken)
    {
        if (_workspace.Document is null) { Result = "Open a workspace first."; return; }
        string? path = await _dialogs.SaveScenarioAsync(_workspace.Document.Root, cancellationToken).ConfigureAwait(true);
        if (path is null) return;
        try
        {
            string fullPath = EnsureWorkspacePath(path, _workspace.Document.Root);
            string schemaPath = Path.GetRelativePath(Path.GetDirectoryName(fullPath)!, Path.Combine(_workspace.Document.Root, "schemas", "scenario.schema.json"))
                .Replace(Path.DirectorySeparatorChar, '/');
            ScenarioPath = fullPath;
            _savedJson = string.Empty;
            ScenarioJson = new JsonObject
            {
                ["$schema"] = schemaPath,
                ["schemaVersion"] = "1.0",
                ["id"] = "new-scenario",
                ["timeoutMs"] = DefaultTimeoutMilliseconds,
                ["stepBudget"] = 100,
                ["steps"] = new JsonArray(new JsonObject
                {
                    ["id"] = "delay-1",
                    ["action"] = "delay",
                    ["settings"] = new JsonObject { ["delayMs"] = 1 }
                })
            }.ToJsonString(IndentedJson);
            NotifyDocumentStateChanged();
            Result = "New scenario draft created. Save it before running.";
        }
        catch (InvalidDataException exception) { Result = exception.Message; }
    }

    /// <summary>Validates the current scenario draft without runtime side effects.</summary>
    [RelayCommand]
    private void Validate()
    {
        SimuKit.Scenarios.ScenarioLoadResult result = ValidateDraft();
        Result = result.IsValid
            ? $"Scenario '{result.Definition!.Id}' is valid ({result.Definition.Steps.Length} top-level step(s))."
            : string.Join(Environment.NewLine, result.Diagnostics.Select(item => $"{item.Code}: {item.Message}"));
        OnPropertyChanged(nameof(CanRunScenario));
        RunCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Saves a structurally and semantically valid scenario using atomic file replacement.</summary>
    [RelayCommand]
    private async Task SaveAsync(CancellationToken cancellationToken)
    {
        if (_workspace.Document is null || ScenarioPath is null) { Result = "Create or open a scenario before saving."; return; }
        SimuKit.Scenarios.ScenarioLoadResult validation = ValidateDraft();
        if (!validation.IsValid)
        {
            Result = string.Join(Environment.NewLine, validation.Diagnostics.Select(item => $"{item.Code}: {item.Message}"));
            return;
        }
        string temporary = string.Empty;
        try
        {
            string path = EnsureWorkspacePath(ScenarioPath, _workspace.Document.Root);
            byte[] bytes = Encoding.UTF8.GetBytes(ScenarioJson);
            if (bytes.Length > MaximumScenarioBytes) throw new InvalidDataException("Scenario JSON cannot exceed 4 MiB.");
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            await File.WriteAllBytesAsync(temporary, bytes, cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            File.Move(temporary, path, overwrite: true);
            ScenarioPath = path;
            _savedJson = ScenarioJson;
            NotifyDocumentStateChanged();
            Result = $"Saved scenario '{validation.Definition!.Id}'.";
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException or OperationCanceledException)
        {
            Result = exception is OperationCanceledException ? "Scenario save was canceled." : exception.Message;
        }
        finally
        {
            if (temporary.Length > 0 && File.Exists(temporary)) File.Delete(temporary);
        }
    }

    /// <summary>Runs the saved scenario against the active production simulation session.</summary>
    [RelayCommand(IncludeCancelCommand = true, CanExecute = nameof(CanRunScenario))]
    private async Task RunAsync(CancellationToken cancellationToken)
    {
        if (!CanRunScenario) { Result = HasUnsavedChanges ? "Save scenario edits before running." : "A saved scenario and active simulation session are required."; return; }
        try
        {
            string path = EnsureWorkspacePath(ScenarioPath!, _workspace.Document!.Root);
            string reportJson = await _simulation.RunScenarioAsync(path, _workspace.Document.Root, cancellationToken).ConfigureAwait(true);
            bool loaded = LoadRunHistory(reportJson);
            _workspace.RecordScenarioReport(reportJson);
            Result = loaded
                ? $"Scenario '{_lastRunReport!.ScenarioId}' ended with status {LastRunLabel}."
                : "Scenario finished, but its step report could not be displayed.";
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or InvalidOperationException or ArgumentException or OperationCanceledException)
        {
            Result = exception is OperationCanceledException ? "Scenario run was canceled." : exception.Message;
        }
    }

    /// <summary>Adds a valid one millisecond delay step to the graphical workflow.</summary>
    [RelayCommand]
    private void AddStep()
    {
        int number = 1;
        string id;
        HashSet<string> existingIds = CollectStepIds();
        do { id = $"delay-{number++}"; } while (existingIds.Contains(id));
        StudioScenarioStepViewModel step = new(id, "delay")
        {
            JsonTemplate = new JsonObject { ["id"] = id, ["action"] = "delay", ["settings"] = new JsonObject() }
        };
        ConfigureNestedStepCommand(step);
        step.Settings.Add(CreateSetting("delayMs", "1"));
        Steps.Add(step);
        SelectedStep = step;
        CommitSteps();
    }

    /// <summary>Removes the selected step.</summary>
    [RelayCommand]
    private void DeleteStep()
    {
        if (SelectedStep is null) return;
        int index = Steps.IndexOf(SelectedStep);
        StudioScenarioStepViewModel removed = SelectedStep;
        removed.Changed -= Step_Changed;
        Steps.Remove(removed);
        SelectedStep = Steps.Count == 0 ? null : Steps[Math.Min(index, Steps.Count - 1)];
        CommitSteps();
    }

    /// <summary>Adds a default delay child to the selected loop action.</summary>
    [RelayCommand(CanExecute = nameof(CanAddNestedStep))]
    private void AddNestedStep(StudioScenarioStepViewModel? parent)
    {
        AddNestedStepCore(parent);
    }

    private void AddNestedStepCore(StudioScenarioStepViewModel? parent)
    {
        if (parent is null || !CanAddNestedStep(parent)) return;
        int number = 1;
        string id;
        HashSet<string> existingIds = CollectStepIds();
        do { id = $"loop-delay-{number++}"; } while (existingIds.Contains(id));
        parent.HasNestedStepArray = true;
        StudioScenarioStepViewModel child = new(id, "delay")
        {
            JsonTemplate = new JsonObject { ["id"] = id, ["action"] = "delay", ["settings"] = new JsonObject() }
        };
        ConfigureNestedStepCommand(child);
        child.Settings.Add(CreateSetting("delayMs", "1"));
        parent.NestedSteps.Add(child);
        CommitSteps();
    }

    private bool CanAddNestedStep(StudioScenarioStepViewModel? parent) =>
        parent is { IsLoop: true } && CanAddChildAtDepth(parent);

    private bool CanAddChildAtDepth(StudioScenarioStepViewModel parent) =>
        TryGetGraphicalDepth(parent, out int depth) && depth < MaximumGraphicalWorkflowDepth;

    private bool TryGetGraphicalDepth(StudioScenarioStepViewModel target, out int depth)
    {
        foreach (StudioScenarioStepViewModel root in Steps)
            if (TryFindGraphicalDepth(root, target, 0, out depth)) return true;
        depth = -1;
        return false;
    }

    private static bool TryFindGraphicalDepth(StudioScenarioStepViewModel current, StudioScenarioStepViewModel target,
        int currentDepth, out int depth)
    {
        if (ReferenceEquals(current, target)) { depth = currentDepth; return true; }
        foreach (StudioScenarioStepViewModel child in current.NestedSteps)
            if (TryFindGraphicalDepth(child, target, currentDepth + 1, out depth)) return true;
        foreach (StudioScenarioBranchViewModel branch in current.ParallelBranches)
            foreach (StudioScenarioStepViewModel child in branch.Steps)
                if (TryFindGraphicalDepth(child, target, currentDepth + 1, out depth)) return true;
        depth = -1;
        return false;
    }

    private HashSet<string> CollectStepIds()
    {
        HashSet<string> ids = new(StringComparer.Ordinal);
        foreach (StudioScenarioStepViewModel step in Steps) CollectStepIds(step, ids);
        return ids;
    }

    private static void CollectStepIds(StudioScenarioStepViewModel step, HashSet<string> ids)
    {
        ids.Add(step.Id);
        foreach (StudioScenarioStepViewModel child in step.NestedSteps) CollectStepIds(child, ids);
        foreach (StudioScenarioBranchViewModel branch in step.ParallelBranches)
            foreach (StudioScenarioStepViewModel child in branch.Steps) CollectStepIds(child, ids);
    }

    /// <summary>Adds an empty branch to the selected parallel action.</summary>
    [RelayCommand(CanExecute = nameof(CanAddParallelBranch))]
    private void AddParallelBranch(StudioScenarioStepViewModel? parent)
    {
        if (parent is not { IsParallel: true } || !CanAddChildAtDepth(parent)) return;
        AddParallelBranchCore(parent);
    }

    private void AddParallelBranchCore(StudioScenarioStepViewModel parent)
    {
        if (!parent.IsParallel || !CanAddChildAtDepth(parent)) return;
        StudioScenarioBranchViewModel branch = CreateParallelBranch(parent);
        parent.ParallelBranches.Add(branch);
        CommitSteps();
    }

    private bool CanAddParallelBranch() => SelectedStep is { IsParallel: true } parent && CanAddChildAtDepth(parent);

    private StudioScenarioBranchViewModel CreateParallelBranch(StudioScenarioStepViewModel parent)
    {
        StudioScenarioBranchViewModel branch = new();
        branch.RemoveCommand = new RelayCommand(() => parent.ParallelBranches.Remove(branch));
        branch.AddStepCommand = new RelayCommand(() => AddParallelBranchStep(parent, branch), () => CanAddChildAtDepth(parent));
        return branch;
    }

    private void AddParallelBranchStep(StudioScenarioStepViewModel parent, StudioScenarioBranchViewModel branch)
    {
        if (!parent.IsParallel || !parent.ParallelBranches.Contains(branch) || !CanAddChildAtDepth(parent)) return;
        int number = 1;
        string id;
        HashSet<string> existingIds = CollectStepIds();
        do { id = $"parallel-delay-{number++}"; } while (existingIds.Contains(id));
        StudioScenarioStepViewModel child = new(id, "delay")
        {
            JsonTemplate = new JsonObject { ["id"] = id, ["action"] = "delay", ["settings"] = new JsonObject() }
        };
        ConfigureNestedStepCommand(child);
        child.Settings.Add(CreateSetting("delayMs", "1"));
        branch.Steps.Add(child);
        CommitSteps();
    }

    /// <summary>Moves the selected step earlier in the workflow.</summary>
    [RelayCommand]
    private void MoveStepUp() => MoveStep(-1);

    /// <summary>Moves the selected step later in the workflow.</summary>
    [RelayCommand]
    private void MoveStepDown() => MoveStep(1);

    /// <summary>Adds a JSON-valued setting to the selected action.</summary>
    [RelayCommand]
    private void AddSetting()
    {
        if (SelectedStep is null) return;
        int number = 1;
        string name;
        do { name = $"setting{number++}"; } while (SelectedStep.Settings.Any(setting => StringComparer.Ordinal.Equals(setting.Name, name)));
        SelectedStep.Settings.Add(CreateSetting(name, "null"));
    }

    /// <summary>Removes one selected action setting.</summary>
    [RelayCommand]
    private void RemoveSetting(StudioScenarioSettingViewModel? setting)
    {
        if (setting is not null) SelectedStep?.Settings.Remove(setting);
    }

    private void MoveStep(int offset)
    {
        if (SelectedStep is null) return;
        int index = Steps.IndexOf(SelectedStep);
        int target = index + offset;
        if (index < 0 || target < 0 || target >= Steps.Count) return;
        Steps.Move(index, target);
        CommitSteps();
    }

    private void Steps_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.OldItems is not null)
            foreach (StudioScenarioStepViewModel step in e.OldItems) step.Changed -= Step_Changed;
        if (e.NewItems is not null)
            foreach (StudioScenarioStepViewModel step in e.NewItems) step.Changed += Step_Changed;
        OnPropertyChanged(nameof(StepCount));
        if (!_syncingSteps) CommitSteps();
    }

    private void Step_Changed(object? sender, EventArgs e)
    {
        if (!_syncingSteps) CommitSteps();
    }

    private bool LoadRunHistory(string json)
    {
        try
        {
            if (System.Text.Encoding.UTF8.GetByteCount(json) > 10 * 1024 * 1024)
                throw new JsonException("Scenario report exceeds the Studio display limit.");
            using JsonDocument document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 32 });
            SimuKit.Scenarios.ScenarioRunReport report = JsonSerializer.Deserialize<SimuKit.Scenarios.ScenarioRunReport>(document.RootElement.GetRawText())
                ?? throw new JsonException("Scenario report is empty.");
            if (report.Steps.IsDefault || report.Steps.Length > 100_000)
                throw new JsonException("Scenario report step collection is invalid.");

            _lastRunReport = report;
            RunHistory.Clear();
            foreach (SimuKit.Scenarios.ScenarioStepResult step in report.Steps.Take(MaximumVisibleRunSteps))
                RunHistory.Add(new StudioScenarioRunStepViewModel(step));
            OnPropertyChanged(nameof(HasRunHistory));
            OnPropertyChanged(nameof(LastRunLabel));
            OnPropertyChanged(nameof(LastRunDetail));
            OnPropertyChanged(nameof(RunHistorySummary));
            return true;
        }
        catch (JsonException)
        {
            // Keep the previous actual run visible if a result cannot be parsed as a bounded runner report.
            return false;
        }
    }

    partial void OnScenarioPathChanged(string? value) => NotifyDocumentStateChanged();

    partial void OnResultChanged(string value) => OnPropertyChanged(nameof(LastRunDetail));

    partial void OnScenarioJsonChanged(string value)
    {
        NotifyDocumentStateChanged();
        if (!_syncingSteps) LoadStepsFromJson(value);
    }

    partial void OnSelectedStepChanged(StudioScenarioStepViewModel? value)
    {
        if (_observedSelectedStep is not null) _observedSelectedStep.PropertyChanged -= SelectedStep_PropertyChanged;
        _observedSelectedStep = value;
        if (_observedSelectedStep is not null) _observedSelectedStep.PropertyChanged += SelectedStep_PropertyChanged;
        if (value is not null && Steps.Contains(value) && !ReferenceEquals(SelectedWorkflowStep, value))
            SelectedWorkflowStep = value;
        AddSettingCommand.NotifyCanExecuteChanged();
        AddNestedStepCommand.NotifyCanExecuteChanged();
        AddParallelBranchCommand.NotifyCanExecuteChanged();
        DeleteStepCommand.NotifyCanExecuteChanged();
        MoveStepUpCommand.NotifyCanExecuteChanged();
        MoveStepDownCommand.NotifyCanExecuteChanged();
    }

    partial void OnSelectedWorkflowStepChanged(StudioScenarioStepViewModel? value)
    {
        if (value is not null && !ReferenceEquals(SelectedStep, value)) SelectedStep = value;
    }

    private StudioScenarioStepViewModel? _observedSelectedStep;

    private void SelectedStep_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(StudioScenarioStepViewModel.ActionId))
        {
            AddNestedStepCommand.NotifyCanExecuteChanged();
            AddParallelBranchCommand.NotifyCanExecuteChanged();
        }
    }

    partial void OnScenarioTimeoutMsTextChanged(string value)
    {
        if (!_syncingSteps) CommitDocumentSettings();
    }

    partial void OnScenarioStepBudgetTextChanged(string value)
    {
        if (!_syncingSteps) CommitDocumentSettings();
    }

    private void LoadStepsFromJson(string json)
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != JsonValueKind.Object || !document.RootElement.TryGetProperty("steps", out JsonElement array) || array.ValueKind != JsonValueKind.Array)
                throw new JsonException("Scenario JSON must contain a steps array to build the graphical workflow.");
            List<StudioScenarioStepViewModel> parsed = array.EnumerateArray()
                .Select(element => CreateGraphicalStep(element, 0)).ToList();

            _syncingSteps = true;
            try
            {
                ScenarioTimeoutMsText = document.RootElement.TryGetProperty("timeoutMs", out JsonElement timeout) ? timeout.GetRawText() : string.Empty;
                ScenarioStepBudgetText = document.RootElement.TryGetProperty("stepBudget", out JsonElement budget) ? budget.GetRawText() : string.Empty;
                Steps.Clear();
                foreach (StudioScenarioStepViewModel step in parsed) Steps.Add(step);
                SelectedStep = Steps.FirstOrDefault();
            }
            finally { _syncingSteps = false; }
            EditorStatus = $"Graphical view synchronized with {Steps.Count} scenario step(s).";
            OnPropertyChanged(nameof(ScenarioId));
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException)
        {
            EditorStatus = $"Graphical workflow kept at its last valid version: {exception.Message}";
        }
    }

    private StudioScenarioStepViewModel CreateGraphicalStep(JsonElement element, int depth)
    {
        if (depth > 16) throw new JsonException("Nested scenario workflows exceed the graphical editor depth limit.");
        if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty("id", out JsonElement id) || id.ValueKind != JsonValueKind.String ||
            !element.TryGetProperty("action", out JsonElement action) || action.ValueKind != JsonValueKind.String ||
            !element.TryGetProperty("settings", out JsonElement settings) || settings.ValueKind != JsonValueKind.Object)
            throw new JsonException("Every graphical scenario step must have string id/action properties and an object settings value.");

        string actionId = action.GetString()!;
        StudioScenarioStepViewModel step = new(id.GetString()!, actionId)
        {
            JsonTemplate = JsonNode.Parse(element.GetRawText())!.AsObject()
        };
        ConfigureNestedStepCommand(step);
        foreach (JsonProperty property in settings.EnumerateObject())
        {
            if (actionId == SimuKit.Scenarios.ScenarioActionIds.Loop && property.NameEquals("steps") && property.Value.ValueKind == JsonValueKind.Array)
            {
                step.HasNestedStepArray = true;
                foreach (JsonElement child in property.Value.EnumerateArray())
                    step.NestedSteps.Add(CreateGraphicalStep(child, depth + 1));
            }
            else if (actionId == SimuKit.Scenarios.ScenarioActionIds.Parallel && property.NameEquals("branches") && property.Value.ValueKind == JsonValueKind.Array)
            {
                step.HasParallelBranchArray = true;
                foreach (JsonElement branchElement in property.Value.EnumerateArray())
                {
                    if (branchElement.ValueKind != JsonValueKind.Array) throw new JsonException("Every parallel branch must be an array of scenario steps.");
                    StudioScenarioBranchViewModel branch = CreateParallelBranch(step);
                    foreach (JsonElement child in branchElement.EnumerateArray())
                        branch.Steps.Add(CreateGraphicalStep(child, depth + 1));
                    step.ParallelBranches.Add(branch);
                }
            }
            else
            {
                step.Settings.Add(CreateSetting(property.Name, property.Value.GetRawText()));
            }
        }
        return step;
    }

    private void ConfigureNestedStepCommand(StudioScenarioStepViewModel step)
    {
        step.SelectCommand = new RelayCommand(() => SelectedStep = step);
        step.AddNestedStepCommand = new RelayCommand(() => AddNestedStepCore(step), () => CanAddNestedStep(step));
        step.AddParallelBranchCommand = new RelayCommand(() => AddParallelBranchCore(step), () => step.IsParallel && CanAddChildAtDepth(step));
        step.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(StudioScenarioStepViewModel.ActionId))
            {
                (step.AddNestedStepCommand as IRelayCommand)?.NotifyCanExecuteChanged();
                (step.AddParallelBranchCommand as IRelayCommand)?.NotifyCanExecuteChanged();
            }
        };
    }

    private static JsonObject SerializeGraphicalStep(StudioScenarioStepViewModel step)
    {
        JsonObject settings = [];
        foreach (StudioScenarioSettingViewModel setting in step.Settings)
        {
            if (string.IsNullOrWhiteSpace(setting.Name)) throw new InvalidDataException($"Scenario step '{step.Id}' has an empty setting name.");
            if (settings.ContainsKey(setting.Name)) throw new InvalidDataException($"Scenario step '{step.Id}' has duplicate setting '{setting.Name}'.");
            settings[setting.Name] = JsonNode.Parse(setting.ValueJson);
        }
        if (step.HasNestedStepArray)
        {
            JsonArray children = [];
            foreach (StudioScenarioStepViewModel child in step.NestedSteps)
                children.Add(SerializeGraphicalStep(child));
            settings["steps"] = children;
        }
        if (step.IsParallel && step.HasParallelBranchArray)
        {
            JsonArray branches = [];
            foreach (StudioScenarioBranchViewModel branch in step.ParallelBranches)
            {
                JsonArray branchSteps = [];
                foreach (StudioScenarioStepViewModel child in branch.Steps)
                    branchSteps.Add(SerializeGraphicalStep(child));
                branches.Add(branchSteps);
            }
            settings["branches"] = branches;
        }

        JsonObject template = (JsonObject)step.JsonTemplate.DeepClone();
        template["id"] = step.Id;
        template["action"] = step.ActionId;
        template["settings"] = settings;
        return template;
    }

    private void CommitSteps()
    {
        if (string.IsNullOrWhiteSpace(ScenarioJson)) return;
        NotifyCompositeEditCommands();
        try
        {
            JsonObject scenario = JsonNode.Parse(ScenarioJson)?.AsObject() ?? throw new JsonException("Scenario root must be a JSON object.");
            JsonArray steps = [];
            HashSet<string> ids = new(StringComparer.Ordinal);
            foreach (StudioScenarioStepViewModel step in Steps)
            {
                ValidateStepTree(step, ids);
                steps.Add(SerializeGraphicalStep(step));
            }
            scenario["steps"] = steps;
            _syncingSteps = true;
            try { ScenarioJson = scenario.ToJsonString(IndentedJson); }
            finally { _syncingSteps = false; }
            EditorStatus = "Graphical workflow synchronized to canonical scenario JSON.";
            OnPropertyChanged(nameof(ScenarioId));
            NotifyDocumentStateChanged();
        }
        catch (Exception exception) when (exception is JsonException or InvalidDataException or InvalidOperationException)
        {
            EditorStatus = $"Step edit was not synchronized: {exception.Message}";
        }
    }

    private void NotifyCompositeEditCommands()
    {
        foreach (StudioScenarioStepViewModel step in Steps) NotifyCompositeEditCommands(step);
    }

    private void NotifyCompositeEditCommands(StudioScenarioStepViewModel step)
    {
        (step.AddNestedStepCommand as IRelayCommand)?.NotifyCanExecuteChanged();
        (step.AddParallelBranchCommand as IRelayCommand)?.NotifyCanExecuteChanged();
        foreach (StudioScenarioStepViewModel child in step.NestedSteps) NotifyCompositeEditCommands(child);
        foreach (StudioScenarioBranchViewModel branch in step.ParallelBranches)
        {
            (branch.AddStepCommand as IRelayCommand)?.NotifyCanExecuteChanged();
            foreach (StudioScenarioStepViewModel child in branch.Steps) NotifyCompositeEditCommands(child);
        }
    }

    private static void ValidateStepTree(StudioScenarioStepViewModel step, HashSet<string> ids)
    {
        if (string.IsNullOrWhiteSpace(step.Id) || !ids.Add(step.Id))
            throw new InvalidDataException("Scenario step IDs must be non-empty and unique across nested workflows.");
        if (string.IsNullOrWhiteSpace(step.ActionId)) throw new InvalidDataException($"Scenario step '{step.Id}' must declare an action ID.");
        foreach (StudioScenarioStepViewModel child in step.NestedSteps) ValidateStepTree(child, ids);
        foreach (StudioScenarioBranchViewModel branch in step.ParallelBranches)
            foreach (StudioScenarioStepViewModel child in branch.Steps) ValidateStepTree(child, ids);
    }

    private void CommitDocumentSettings()
    {
        if (!int.TryParse(ScenarioTimeoutMsText, out int timeout) || timeout <= 0 ||
            !int.TryParse(ScenarioStepBudgetText, out int budget) || budget <= 0)
        {
            EditorStatus = "Timeout and step budget must be positive whole numbers; the last valid JSON is preserved.";
            return;
        }
        try
        {
            JsonObject scenario = JsonNode.Parse(ScenarioJson)?.AsObject() ?? throw new JsonException("Scenario root must be a JSON object.");
            scenario["timeoutMs"] = timeout;
            scenario["stepBudget"] = budget;
            _syncingSteps = true;
            try { ScenarioJson = scenario.ToJsonString(IndentedJson); }
            finally { _syncingSteps = false; }
            EditorStatus = "Scenario settings synchronized to canonical JSON.";
            NotifyDocumentStateChanged();
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException)
        {
            EditorStatus = $"Scenario settings were not synchronized: {exception.Message}";
        }
    }

    private StudioScenarioSettingViewModel CreateSetting(string name, string valueJson)
    {
        StudioScenarioSettingViewModel setting = new(name, valueJson) { RemoveCommand = RemoveSettingCommand };
        return setting;
    }

    private SimuKit.Scenarios.ScenarioLoadResult ValidateDraft()
    {
        try
        {
            return new SimuKit.Scenarios.ScenarioDocumentLoader().LoadJson(Encoding.UTF8.GetBytes(ScenarioJson), ScenarioPath ?? "scenario.json");
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or JsonException)
        {
            Result = exception.Message;
            return new SimuKit.Scenarios.ScenarioLoadResult(null, []);
        }
    }

    private bool CanRun() => CanRunScenario;

    private void NotifyDocumentStateChanged()
    {
        OnPropertyChanged(nameof(HasScenario));
        OnPropertyChanged(nameof(HasUnsavedChanges));
        OnPropertyChanged(nameof(CanSaveScenario));
        OnPropertyChanged(nameof(CanRunScenario));
        OnPropertyChanged(nameof(ScenarioId));
        RunCommand.NotifyCanExecuteChanged();
        SaveCommand.NotifyCanExecuteChanged();
    }

    private void Workspace_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(WorkspaceViewModel.Document) or nameof(WorkspaceViewModel.IsRunning) or nameof(WorkspaceViewModel.DashboardSimulatorCount))
        {
            OnPropertyChanged(nameof(WorkspaceSimulatorCount));
            NotifyDocumentStateChanged();
        }
    }

    private static string? ReadStringProperty(string json, string propertyName)
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(json);
            return document.RootElement.TryGetProperty(propertyName, out JsonElement value) && value.ValueKind == JsonValueKind.String
                ? value.GetString() : null;
        }
        catch (JsonException) { return null; }
    }

    private static string EnsureWorkspacePath(string path, string workspaceRoot)
    {
        string root = Path.GetFullPath(workspaceRoot);
        string fullPath = Path.GetFullPath(path);
        string relative = Path.GetRelativePath(root, fullPath);
        if (Path.IsPathRooted(relative) || relative == ".." || relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            throw new InvalidDataException("Scenario files must remain inside the workspace root.");
        string current = root;
        foreach (string segment in relative.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar))
        {
            current = Path.Combine(current, segment);
            FileSystemInfo entry = Directory.Exists(current) ? new DirectoryInfo(current) : new FileInfo(current);
            if (entry.Exists && (entry.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("Scenario files cannot traverse symbolic links or reparse points.");
        }
        return fullPath;
    }
}
