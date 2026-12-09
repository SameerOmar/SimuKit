// -----------------------------------------------------------------------
//  <copyright file="WorkspaceViewModel.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Collections.ObjectModel;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SimuKit.Abstractions.Diagnostics;
using SimuKit.Studio.Core;
using SimuKit.Testing;

namespace SimuKit.Studio.ViewModels;

/// <summary>Owns workspace editing, validation, runtime lifecycle and live device controls.</summary>
public partial class WorkspaceViewModel : ObservableObject
{
    private readonly WorkspaceStore _store;
    private readonly WorkspaceValidator _validator;
    private readonly IStudioSimulationController _simulation;
    private readonly IStudioDialogs _dialogs;
    private readonly IStudioDispatcher _dispatcher;
    private CancellationTokenSource? _runtimeRefresh;
    private bool _lastSaveSucceeded;

    /// <summary>Creates the workspace editing and runtime view model.</summary>
    public WorkspaceViewModel(WorkspaceStore store, WorkspaceValidator validator, IStudioSimulationController simulation, IStudioDialogs dialogs,
        IStudioDispatcher dispatcher)
    {
        _store = store;
        _validator = validator;
        _simulation = simulation;
        _dialogs = dialogs;
        _dispatcher = dispatcher;
    }

    /// <summary>Current editable workspace and its profile snapshots.</summary>
    [ObservableProperty]
    private WorkspaceDocument? _document;
    /// <summary>Selected profile being edited.</summary>
    [ObservableProperty]
    private WorkspaceProfileDocument? _selectedProfile;
    /// <summary>Current workspace JSON document text.</summary>
    [ObservableProperty]
    private string _workspaceJson = string.Empty;
    /// <summary>Current selected profile JSON document text.</summary>
    [ObservableProperty]
    private string _profileJson = string.Empty;
    /// <summary>Human-readable status line, including validation and runtime outcomes.</summary>
    [ObservableProperty]
    private string _status = "Open a workspace or create one to begin.";
    /// <summary>Current runtime state and traffic snapshot.</summary>
    [ObservableProperty]
    private StudioSessionSnapshot? _session;
    /// <summary>Current runtime device selected for controls.</summary>
    [ObservableProperty]
    private StudioDeviceSnapshot? _selectedDevice;
    /// <summary>Event JSON parameters, validated as an object before dispatch.</summary>
    [ObservableProperty]
    private string _eventParametersJson = "{}";
    /// <summary>Variable name for the live value editor.</summary>
    [ObservableProperty]
    private string _variableName = string.Empty;
    /// <summary>JSON value for the live variable editor.</summary>
    [ObservableProperty]
    private string _variableValueJson = "null";
    /// <summary>Selected event from the active device profile.</summary>
    [ObservableProperty]
    private string? _selectedEventId;
    /// <summary>Traffic monitor filter text matched against device, kind and diagnostic fields.</summary>
    [ObservableProperty]
    private string _trafficFilter = string.Empty;
    /// <summary>Pauses updates to the traffic panel while runtime tracing continues bounded in the engine.</summary>
    [ObservableProperty]
    private bool _trafficPaused;
    /// <summary>Current bounded runtime report rendered as sanitized JSON.</summary>
    public string ReportJson => GetReportJson();
    /// <summary>Most recent canonical loader diagnostics.</summary>
    public ObservableCollection<Diagnostic> Diagnostics { get; } = [];
    /// <summary>Profile choices available from the currently opened workspace.</summary>
    public ObservableCollection<WorkspaceProfileDocument> Profiles { get; } = [];
    /// <summary>Current runtime traffic, sanitized and bounded by the Engine trace capacity.</summary>
    public IReadOnlyList<StudioTraceSnapshot> Traffic => Session?.Trace ?? [];
    /// <summary>Current filtered trace rows, unless the display is paused.</summary>
    public IReadOnlyList<StudioTraceSnapshot> VisibleTraffic => TrafficPaused ? _pausedTraffic : Traffic
        .Where(record => string.IsNullOrWhiteSpace(TrafficFilter) ||
            (record.DeviceId?.Contains(TrafficFilter, StringComparison.OrdinalIgnoreCase) ?? false) ||
            record.Kind.Contains(TrafficFilter, StringComparison.OrdinalIgnoreCase) ||
            (record.DiagnosticCode?.Contains(TrafficFilter, StringComparison.OrdinalIgnoreCase) ?? false)).TakeLast(2_000).ToArray();
    /// <summary>Whether a runtime session is ready.</summary>
    public bool IsRunning => Session is not null;
    private IReadOnlyList<StudioTraceSnapshot> _pausedTraffic = [];

    /// <summary>Loads a workspace selected in the file picker.</summary>
    [RelayCommand]
    private async Task OpenAsync(CancellationToken cancellationToken)
    {
        string? path = _dialogs.OpenWorkspace(Document?.Root);
        if (path is not null) await LoadAsync(path, cancellationToken).ConfigureAwait(true);
    }

    /// <summary>Creates a new workspace document at a selected path.</summary>
    [RelayCommand]
    private void New()
    {
        string? path = _dialogs.SaveWorkspace(Document?.Root);
        if (path is null) return;
        Document = _store.Create(path);
        WorkspaceJson = Document.Json;
        Profiles.Clear();
        Diagnostics.Clear();
        SelectedProfile = null;
        Status = "New workspace created. Add device profile references in the JSON editor.";
    }

    /// <summary>Saves workspace and all edited profile documents atomically per file.</summary>
    [RelayCommand]
    private async Task SaveAsync(CancellationToken cancellationToken)
    {
        _lastSaveSucceeded = false;
        if (Document is null) { Status = "Open or create a workspace before saving."; return; }
        try
        {
            using JsonDocument workspace = JsonDocument.Parse(WorkspaceJson);
            Document = Document with { Json = WorkspaceJson };
            if (SelectedProfile is not null && Profiles.Contains(SelectedProfile))
            {
                using JsonDocument profile = JsonDocument.Parse(ProfileJson);
                WorkspaceProfileDocument updated = SelectedProfile with { Json = ProfileJson };
                int index = Profiles.IndexOf(SelectedProfile);
                Profiles[index] = updated;
                SelectedProfile = updated;
            }
            Document = Document with { Profiles = [.. Profiles] };
            await _store.SaveAsync(Document, cancellationToken).ConfigureAwait(true);
            _lastSaveSucceeded = true;
            Status = $"Saved {Path.GetFileName(Document.FullPath)}.";
        }
        catch (Exception exception) when (exception is JsonException or IOException or InvalidDataException or UnauthorizedAccessException)
        {
            Status = exception.Message;
        }
    }

    /// <summary>Runs schema and semantic validation before any runtime endpoint is allocated.</summary>
    [RelayCommand]
    private async Task ValidateAsync(CancellationToken cancellationToken)
    {
        if (Document is null) { Status = "Open a workspace before validation."; return; }
        await SaveAsync(cancellationToken).ConfigureAwait(true);
        if (!_lastSaveSucceeded) return;
        try
        {
            WorkspaceValidationResult result = await _validator.ValidateAsync(Document.FullPath, cancellationToken).ConfigureAwait(true);
            Diagnostics.Clear();
            foreach (Diagnostic diagnostic in result.Diagnostics) Diagnostics.Add(diagnostic);
            Status = result.IsValid ? "Workspace is valid. No runtime resources were allocated." : $"Workspace has {Diagnostics.Count} validation diagnostic(s).";
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or JsonException or UnauthorizedAccessException)
        {
            Status = exception.Message;
        }
    }

    /// <summary>Starts a real runtime after canonical preflight validation.</summary>
    [RelayCommand]
    private async Task StartAsync(CancellationToken cancellationToken)
    {
        if (Document is null) { Status = "Open a workspace before starting a session."; return; }
        await ValidateAsync(cancellationToken).ConfigureAwait(true);
        if (!_lastSaveSucceeded || Diagnostics.Any(diagnostic => diagnostic.Severity == SimuKit.Abstractions.Diagnostics.DiagnosticSeverity.Error)) return;
        try
        {
            Session = await _simulation.StartAsync(Document.FullPath, cancellationToken).ConfigureAwait(true);
            SelectedDevice = Session.Devices.FirstOrDefault();
            Status = $"Session {Session.SessionId:D} is ready with {Session.Devices.Length} device(s).";
            _runtimeRefresh = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            _ = RefreshRuntimeAsync(_runtimeRefresh.Token);
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException or SimuKitConfigurationException or OperationCanceledException)
        {
            Status = exception.Message;
        }
    }

    /// <summary>Stops and disposes the current simulation session.</summary>
    [RelayCommand]
    private async Task StopAsync(CancellationToken cancellationToken)
    {
        _runtimeRefresh?.Cancel();
        await _simulation.StopAsync(cancellationToken).ConfigureAwait(true);
        Session = null;
        SelectedDevice = null;
        Status = "Simulation stopped; endpoints and session resources are released.";
    }

    /// <summary>Exports the workspace and its profile files to a selected folder.</summary>
    [RelayCommand]
    private async Task ExportAsync(CancellationToken cancellationToken)
    {
        if (Document is null) { Status = "Open a workspace before export."; return; }
        string? directory = _dialogs.SelectDirectory(Document.Root);
        if (directory is null) return;
        try
        {
            WorkspaceDocument current = Document with { Json = WorkspaceJson, Profiles = [.. Profiles] };
            await _store.ExportAsync(current, directory, cancellationToken).ConfigureAwait(true);
            Status = $"Workspace exported to {directory}.";
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            Status = exception.Message;
        }
    }

    /// <summary>Triggers one selected profile event with validated JSON object parameters.</summary>
    [RelayCommand]
    private async Task TriggerEventAsync(CancellationToken cancellationToken)
    {
        if (SelectedDevice is null) return;
        string? eventId = SelectedEventId ?? SelectedDevice.Events.FirstOrDefault();
        if (eventId is null) return;
        try
        {
            await _simulation.TriggerEventAsync(SelectedDevice.Id, eventId, EventParametersJson, cancellationToken).ConfigureAwait(true);
            Status = $"Triggered event '{eventId}' on '{SelectedDevice.Id}'.";
            Session = _simulation.GetSnapshot();
        }
        catch (Exception exception) when (exception is JsonException or ArgumentException or InvalidOperationException or KeyNotFoundException)
        {
            Status = exception.Message;
        }
    }

    /// <summary>Sets one declared runtime variable using its original JSON value type.</summary>
    [RelayCommand]
    private async Task SetVariableAsync(CancellationToken cancellationToken)
    {
        if (SelectedDevice is null) return;
        try
        {
            await _simulation.SetVariableAsync(SelectedDevice.Id, VariableName, VariableValueJson, cancellationToken).ConfigureAwait(true);
            Session = _simulation.GetSnapshot();
            SelectedDevice = Session?.Devices.FirstOrDefault(device => device.Id == SelectedDevice.Id);
            Status = $"Updated variable '{VariableName}'.";
        }
        catch (Exception exception) when (exception is JsonException or ArgumentException or InvalidOperationException or KeyNotFoundException)
        {
            Status = exception.Message;
        }
    }

    /// <summary>Resets a device in the active session and refreshes its displayed state.</summary>
    [RelayCommand]
    private async Task ResetDeviceAsync(string? deviceId, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(deviceId) || Session is null) return;
        try
        {
            await _simulation.ResetDeviceAsync(deviceId, cancellationToken).ConfigureAwait(true);
            Session = _simulation.GetSnapshot();
            SelectedDevice = Session?.Devices.FirstOrDefault(device => device.Id == deviceId);
            Status = $"Reset device '{deviceId}'.";
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or KeyNotFoundException)
        {
            Status = exception.Message;
        }
    }

    /// <summary>Toggles a declared fault on the selected runtime device.</summary>
    [RelayCommand]
    private async Task ToggleFaultAsync(StudioFaultSnapshot? fault, CancellationToken cancellationToken)
    {
        if (SelectedDevice is null || fault is null) return;
        try
        {
            await _simulation.SetFaultAsync(SelectedDevice.Id, fault.Id, !fault.Enabled, cancellationToken).ConfigureAwait(true);
            Session = _simulation.GetSnapshot();
            SelectedDevice = Session?.Devices.FirstOrDefault(device => device.Id == SelectedDevice.Id);
            Status = $"Fault '{fault.Id}' is now {(!fault.Enabled ? "enabled" : "disabled")}.";
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or KeyNotFoundException)
        {
            Status = exception.Message;
        }
    }

    /// <summary>Reads a selected workspace and its contained profile JSON documents.</summary>
    public async Task LoadAsync(string path, CancellationToken cancellationToken = default)
    {
        await StopIfRunningAsync().ConfigureAwait(true);
        try
        {
            Document = await _store.LoadAsync(path, cancellationToken).ConfigureAwait(true);
            WorkspaceJson = Document.Json;
            Profiles.Clear();
            foreach (WorkspaceProfileDocument profile in Document.Profiles) Profiles.Add(profile);
            SelectedProfile = Profiles.FirstOrDefault();
            Diagnostics.Clear();
            Status = $"Opened {Path.GetFileName(path)} with {Profiles.Count} profile(s).";
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or JsonException or UnauthorizedAccessException)
        {
            Status = exception.Message;
        }
    }

    /// <summary>Sets current JSON from a structured screen while retaining valid JSON text.</summary>
    public void SetProfileJson(string json)
    {
        using JsonDocument parsed = JsonDocument.Parse(json);
        ProfileJson = parsed.RootElement.ValueKind == JsonValueKind.Object
            ? JsonSerializer.Serialize(parsed.RootElement, new JsonSerializerOptions { WriteIndented = true })
            : throw new InvalidDataException("A device profile must remain a JSON object.");
    }

    /// <summary>Copies the current sanitized runtime report as JSON.</summary>
    public string GetReportJson()
    {
        StudioSessionSnapshot? session = _simulation.GetSnapshot();
        if (session is null) return "No active session.";
        return JsonSerializer.Serialize(new { session.SessionId, session.Lifecycle, deviceCount = session.Devices.Length,
            traceCount = session.Trace.Length, session.DroppedTraceRecords, diagnostics = session.Trace.Where(item => item.DiagnosticCode is not null).Select(item => item.DiagnosticCode).Distinct() },
            new JsonSerializerOptions { WriteIndented = true });
    }

    /// <summary>Formats the selected profile JSON without changing unknown data.</summary>
    [RelayCommand]
    private void FormatProfileJson()
    {
        try { SetProfileJson(ProfileJson); Status = "Profile JSON formatted."; }
        catch (Exception exception) when (exception is JsonException or InvalidDataException) { Status = exception.Message; }
    }

    /// <summary>Updates a single property in the current profile document while preserving other properties.</summary>
    public void SetProfileProperty(string propertyName, JsonElement value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(propertyName);
        using JsonDocument profile = JsonDocument.Parse(ProfileJson);
        if (profile.RootElement.ValueKind != JsonValueKind.Object) throw new InvalidDataException("A device profile must be a JSON object.");
        using JsonDocument updatedValue = JsonDocument.Parse(value.GetRawText());
        System.Text.Json.Nodes.JsonObject root = System.Text.Json.Nodes.JsonNode.Parse(profile.RootElement.GetRawText()) as System.Text.Json.Nodes.JsonObject ?? new();
        root[propertyName] = System.Text.Json.Nodes.JsonNode.Parse(updatedValue.RootElement.GetRawText());
        ProfileJson = root.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
    }

    private async Task StopIfRunningAsync()
    {
        if (Session is not null) await StopAsync(CancellationToken.None).ConfigureAwait(true);
    }

    private async Task RefreshRuntimeAsync(CancellationToken cancellationToken)
    {
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(250), cancellationToken).ConfigureAwait(false);
                StudioSessionSnapshot? snapshot = _simulation.GetSnapshot();
                if (snapshot is not null)
                {
                    _dispatcher.Post(() =>
                    {
                        if (TrafficPaused && Session is not null) _pausedTraffic = VisibleTraffic;
                        Session = snapshot;
                        OnPropertyChanged(nameof(VisibleTraffic));
                        OnPropertyChanged(nameof(ReportJson));
                    });
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { }
    }

    partial void OnSelectedProfileChanged(WorkspaceProfileDocument? value) => ProfileJson = value?.Json ?? string.Empty;

    partial void OnSessionChanged(StudioSessionSnapshot? value)
    {
        OnPropertyChanged(nameof(IsRunning));
        OnPropertyChanged(nameof(Traffic));
        OnPropertyChanged(nameof(VisibleTraffic));
        OnPropertyChanged(nameof(ReportJson));
    }

    partial void OnTrafficFilterChanged(string value) => OnPropertyChanged(nameof(VisibleTraffic));

    partial void OnTrafficPausedChanged(bool value)
    {
        if (value) _pausedTraffic = Traffic.TakeLast(2_000).ToArray();
        OnPropertyChanged(nameof(VisibleTraffic));
    }
}
