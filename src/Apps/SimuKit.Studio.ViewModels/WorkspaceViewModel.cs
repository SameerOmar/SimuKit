// -----------------------------------------------------------------------
//  <copyright file="WorkspaceViewModel.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SimuKit.Abstractions.Diagnostics;
using SimuKit.Abstractions.Plugins;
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
    private bool _syncingProtocolFields;
    private bool _syncingRules;
    private bool _syncingBehaviorDesigner;
    private bool _syncingSerialSelection;
    private bool _syncingHttpSettings;
    private bool _syncingFaults;
    private readonly StudioProtocolPreviewService? _protocolPreview;
    private readonly IStudioSerialDiagnosticsService? _serialDiagnostics;
    private readonly StudioHttpRequestService? _httpRequests;
    private readonly StudioReportService _reportService;
    private readonly StudioTraceExportService _traceExportService;
    private long _trafficDisplayClearedThroughSequence = -1;
    private Guid? _trafficSessionId;

    /// <summary>Creates the workspace editing and runtime view model.</summary>
    public WorkspaceViewModel(WorkspaceStore store, WorkspaceValidator validator, IStudioSimulationController simulation, IStudioDialogs dialogs,
        IStudioDispatcher dispatcher, StudioProtocolPreviewService? protocolPreview = null, IStudioSerialDiagnosticsService? serialDiagnostics = null,
        StudioHttpRequestService? httpRequests = null, StudioReportService? reportService = null, StudioTraceExportService? traceExportService = null)
    {
        _store = store;
        _validator = validator;
        _simulation = simulation;
        _dialogs = dialogs;
        _dispatcher = dispatcher;
        _protocolPreview = protocolPreview;
        _serialDiagnostics = serialDiagnostics;
        _httpRequests = httpRequests;
        _reportService = reportService ?? new StudioReportService();
        _traceExportService = traceExportService ?? new StudioTraceExportService();
        Profiles.CollectionChanged += Profiles_CollectionChanged;
        ProtocolFields.CollectionChanged += ProtocolFields_CollectionChanged;
        Rules.CollectionChanged += Rules_CollectionChanged;
        FaultDefinitions.CollectionChanged += FaultDefinitions_CollectionChanged;
        BehaviorStates.CollectionChanged += BehaviorDesigner_CollectionChanged;
        BehaviorVariables.CollectionChanged += BehaviorDesigner_CollectionChanged;
        DeviceEvents.CollectionChanged += BehaviorDesigner_CollectionChanged;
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
    /// <summary>Ordered packet fields for the graphical protocol designer.</summary>
    public ObservableCollection<StudioProtocolFieldViewModel> ProtocolFields { get; } = [];
    /// <summary>Physical serial endpoints currently reported by the operating system.</summary>
    public ObservableCollection<string> PhysicalSerialPorts { get; } = [];
    /// <summary>Supported serial endpoint modes represented by the serial transport schema.</summary>
    public IReadOnlyList<string> SerialPortModes { get; } = ["physical", "virtual"];
    /// <summary>Supported serial parity values.</summary>
    public IReadOnlyList<string> SerialParities { get; } = ["None", "Odd", "Even", "Mark", "Space"];
    /// <summary>Supported serial stop-bit values.</summary>
    public IReadOnlyList<string> SerialStopBits { get; } = ["One", "OnePointFive", "Two"];
    /// <summary>Supported serial handshake values.</summary>
    public IReadOnlyList<string> SerialHandshakes { get; } = ["None", "XOnXOff", "RequestToSend", "RequestToSendXOnXOff"];
    /// <summary>Physical endpoint currently configured by the selected profile.</summary>
    [ObservableProperty] private string? _selectedSerialPort;
    /// <summary>Selected endpoint mode.</summary>
    [ObservableProperty] private string _serialPortMode = "physical";
    /// <summary>Configured baud rate.</summary>
    [ObservableProperty] private int _serialBaudRate = 9600;
    /// <summary>Configured data bits.</summary>
    [ObservableProperty] private int _serialDataBits = 8;
    /// <summary>Configured parity.</summary>
    [ObservableProperty] private string _serialParity = "None";
    /// <summary>Configured stop bits.</summary>
    [ObservableProperty] private string _serialStopBit = "One";
    /// <summary>Configured handshake mode.</summary>
    [ObservableProperty] private string _serialHandshake = "None";
    /// <summary>Result of the latest physical serial endpoint operation.</summary>
    [ObservableProperty] private string _serialDiagnosticsStatus = "Refresh to enumerate physical serial ports.";
    /// <summary>HTTP test device selected from the active simulation session.</summary>
    [ObservableProperty] private string? _httpTestDeviceId;
    /// <summary>HTTP method for an actual active-simulation request.</summary>
    [ObservableProperty] private string _httpRequestMethod = "GET";
    /// <summary>HTTP path and optional query for the actual active-simulation request.</summary>
    [ObservableProperty] private string _httpRequestPath = "/api/status";
    /// <summary>JSON object of request headers for the actual request preview.</summary>
    [ObservableProperty] private string _httpRequestHeadersJson = "{}";
    /// <summary>Request body sent to the active HTTP simulation endpoint.</summary>
    [ObservableProperty] private string _httpRequestBody = string.Empty;
    /// <summary>Request preview status, including whether a request actually reached a running endpoint.</summary>
    [ObservableProperty] private string _httpRequestStatus = "Start the simulation to send an actual HTTP request; offline evaluation is not performed.";
    /// <summary>Last actual HTTP response status.</summary>
    [ObservableProperty] private string _httpResponseStatus = string.Empty;
    /// <summary>Last actual HTTP response headers.</summary>
    [ObservableProperty] private string _httpResponseHeaders = string.Empty;
    /// <summary>Last actual HTTP response body.</summary>
    [ObservableProperty] private string _httpResponseBody = string.Empty;
    /// <summary>Last actual HTTP response duration in milliseconds.</summary>
    [ObservableProperty] private double? _httpElapsedMilliseconds;
    /// <summary>Active loopback HTTP endpoint used by the last request.</summary>
    [ObservableProperty] private string _httpEndpoint = string.Empty;
    /// <summary>Loopback bind address configured for the HTTP transport profile.</summary>
    [ObservableProperty] private string _httpBindHost = "127.0.0.1";
    /// <summary>HTTP transport port; zero requests an available port.</summary>
    [ObservableProperty] private int _httpBindPort;
    /// <summary>Profile endpoint setting validation and synchronization status.</summary>
    [ObservableProperty] private string _httpEndpointSettingsStatus = "HTTP transport binds to loopback; port zero selects an available port.";
    /// <summary>HTTP methods available to the request preview.</summary>
    public IReadOnlyList<string> HttpRequestMethods { get; } = ["GET", "POST", "PUT", "PATCH", "DELETE", "HEAD", "OPTIONS"];
    /// <summary>Ordered generic behavior rules in the selected profile.</summary>
    public ObservableCollection<StudioRuleViewModel> Rules { get; } = [];
    /// <summary>Graphically editable persistent fault definitions in the selected profile.</summary>
    public ObservableCollection<StudioFaultDefinitionViewModel> FaultDefinitions { get; } = [];
    /// <summary>Fault strategies registered by the application plugin registry.</summary>
    public IReadOnlyList<ExtensionDescriptor> AvailableFaultStrategies => _protocolPreview?.FaultStrategies ?? [];
    /// <summary>Graphical state nodes; diagram coordinates are view-only metadata.</summary>
    public ObservableCollection<StudioBehaviorStateViewModel> BehaviorStates { get; } = [];
    /// <summary>Typed behavior variable definitions and initial values.</summary>
    public ObservableCollection<StudioBehaviorVariableViewModel> BehaviorVariables { get; } = [];
    /// <summary>Graphically editable behavior events.</summary>
    public ObservableCollection<StudioDeviceEventViewModel> DeviceEvents { get; } = [];
    /// <summary>Transitions derived from state-guarded rules and event setState actions.</summary>
    public ObservableCollection<StudioBehaviorTransitionViewModel> StateTransitions { get; } = [];
    /// <summary>Currently selected state graph node.</summary>
    [ObservableProperty] private StudioBehaviorStateViewModel? _selectedBehaviorState;
    /// <summary>Currently selected graphical transition row.</summary>
    [ObservableProperty] private StudioBehaviorTransitionViewModel? _selectedStateTransition;
    /// <summary>Currently selected behavior variable.</summary>
    [ObservableProperty] private StudioBehaviorVariableViewModel? _selectedBehaviorVariable;
    /// <summary>Currently selected behavior event.</summary>
    [ObservableProperty] private StudioDeviceEventViewModel? _selectedDeviceEvent;
    /// <summary>Initial runtime state declared by the behavior profile.</summary>
    [ObservableProperty] private string _initialBehaviorState = string.Empty;
    /// <summary>State/event model validation and synchronization feedback.</summary>
    [ObservableProperty] private string _behaviorDesignerStatus = "Select a profile to edit states, variables, and events.";
    /// <summary>Currently selected graphical behavior rule.</summary>
    [ObservableProperty] private StudioRuleViewModel? _selectedRule;
    /// <summary>Status for graphical rule editing and JSON synchronization.</summary>
    [ObservableProperty] private string _ruleDesignerStatus = "Select a profile to edit its rules.";
    /// <summary>Currently selected graphical protocol field.</summary>
    [ObservableProperty]
    private StudioProtocolFieldViewModel? _selectedProtocolField;
    /// <summary>Protocol adapter identifier currently selected in the canonical profile.</summary>
    [ObservableProperty]
    private string _protocolAdapterId = string.Empty;
    /// <summary>Framing adapter identifier currently selected in the canonical profile.</summary>
    [ObservableProperty]
    private string _framingAdapterId = string.Empty;
    /// <summary>Human-readable graphical protocol editor validation or synchronization status.</summary>
    [ObservableProperty]
    private string _protocolDesignerStatus = "Select a packet protocol profile to edit its fields.";
    /// <summary>Registered protocol codecs discoverable by the host.</summary>
    public IReadOnlyList<ExtensionDescriptor> AvailableProtocolAdapters => _protocolPreview?.ProtocolAdapters ?? [];
    /// <summary>Registered framing adapters discoverable by the host.</summary>
    public IReadOnlyList<ExtensionDescriptor> AvailableFramingAdapters => _protocolPreview?.FramingAdapters ?? [];
    /// <summary>Sample JSON payload passed to the selected protocol encoder.</summary>
    [ObservableProperty] private string _protocolSampleJson = "{}";
    /// <summary>Sample HEX input passed to the selected protocol decoder.</summary>
    [ObservableProperty] private string _protocolSampleHex = string.Empty;
    /// <summary>Encoded sample in compact uppercase HEX form.</summary>
    [ObservableProperty] private string _protocolPreviewHex = string.Empty;
    /// <summary>Encoded sample rendered as printable ASCII with dots for other bytes.</summary>
    [ObservableProperty] private string _protocolPreviewAscii = string.Empty;
    /// <summary>Decoded sample JSON or adapter diagnostic.</summary>
    [ObservableProperty] private string _protocolPreviewJson = string.Empty;
    /// <summary>Outcome of the latest protocol adapter preview.</summary>
    [ObservableProperty] private string _protocolPreviewStatus = "Preview uses the registered protocol adapter.";
    /// <summary>Human-readable status line, including validation and runtime outcomes.</summary>
    [ObservableProperty]
    private string _status = "Open a workspace or create one to begin.";
    /// <summary>Current runtime state and traffic snapshot.</summary>
    [ObservableProperty]
    private StudioSessionSnapshot? _session;
    /// <summary>Current runtime device selected for controls.</summary>
    [ObservableProperty]
    private StudioDeviceSnapshot? _selectedDevice;
    /// <summary>Device identifier selected by the Fault Injection device chooser.</summary>
    [ObservableProperty]
    private string? _faultDeviceId;
    /// <summary>Current profile/runtime row selected in the Dashboard inventory.</summary>
    [ObservableProperty]
    private StudioDashboardDeviceViewModel? _selectedDashboardDevice;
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
    /// <summary>Selected trace session, limited to the current runtime session.</summary>
    [ObservableProperty]
    private string _selectedTrafficSession = "All sessions";
    /// <summary>Selected device filter for trace rows.</summary>
    [ObservableProperty]
    private string _selectedTrafficDevice = "All devices";
    /// <summary>Selected inferred traffic direction.</summary>
    [ObservableProperty]
    private string _selectedTrafficDirection = "All directions";
    /// <summary>Selected trace kind filter.</summary>
    [ObservableProperty]
    private string _selectedTrafficMessageType = "All types";
    /// <summary>Trace export format.</summary>
    [ObservableProperty]
    private string _trafficExportFormat = "JSON";
    /// <summary>Selected row shown in the sanitized trace inspector.</summary>
    [ObservableProperty]
    private StudioTraceSnapshot? _selectedTrafficRecord;
    /// <summary>Formats supported for metadata-only trace export.</summary>
    public IReadOnlyList<string> TrafficExportFormats { get; } = ["JSON", "CSV", "Plain text"];
    /// <summary>Direction values inferred from the available trace kinds.</summary>
    public IReadOnlyList<string> TrafficDirectionOptions { get; } = ["All directions", "Receive", "Send", "Runtime"];
    /// <summary>Session selector values currently known to Studio.</summary>
    public IReadOnlyList<string> TrafficSessionOptions => Session is null ? ["All sessions"] : ["All sessions", Session.SessionId.ToString("D")];
    /// <summary>Device selector values from the active session.</summary>
    public IReadOnlyList<string> TrafficDeviceOptions => ["All devices", .. (Session?.Devices.Select(device => device.Id) ?? [])];
    /// <summary>Trace kind selector values from the active session.</summary>
    public IReadOnlyList<string> TrafficMessageTypeOptions => ["All types", .. (Session?.Trace.Select(record => record.Kind).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal) ?? Enumerable.Empty<string>())];
    /// <summary>Whether the trace grid should follow new rows.</summary>
    [ObservableProperty] private bool _trafficAutoScroll = true;
    /// <summary>Current bounded runtime report rendered as sanitized JSON.</summary>
    public string ReportJson => GetReportJson();
    /// <summary>Most recent canonical loader diagnostics.</summary>
    public ObservableCollection<Diagnostic> Diagnostics { get; } = [];
    /// <summary>Profile choices available from the currently opened workspace.</summary>
    public ObservableCollection<WorkspaceProfileDocument> Profiles { get; } = [];
    /// <summary>Current runtime traffic, sanitized and bounded by the Engine trace capacity.</summary>
    public IReadOnlyList<StudioTraceSnapshot> Traffic => Session?.Trace.Where(record => record.Sequence > _trafficDisplayClearedThroughSequence).ToArray() ?? [];
    /// <summary>Current filtered trace rows, unless the display is paused.</summary>
    public IReadOnlyList<StudioTraceSnapshot> VisibleTraffic
    {
        get
        {
            IEnumerable<StudioTraceSnapshot> rows = TrafficPaused ? _pausedTraffic : Traffic;
            if (!StringComparer.Ordinal.Equals(SelectedTrafficSession, "All sessions") &&
                !StringComparer.OrdinalIgnoreCase.Equals(SelectedTrafficSession, Session?.SessionId.ToString("D"))) return [];
            if (!StringComparer.Ordinal.Equals(SelectedTrafficDevice, "All devices"))
                rows = rows.Where(record => StringComparer.Ordinal.Equals(record.DeviceId, SelectedTrafficDevice));
            if (!StringComparer.Ordinal.Equals(SelectedTrafficDirection, "All directions"))
                rows = rows.Where(record => StringComparer.Ordinal.Equals(record.Direction, SelectedTrafficDirection));
            if (!StringComparer.Ordinal.Equals(SelectedTrafficMessageType, "All types"))
                rows = rows.Where(record => StringComparer.Ordinal.Equals(record.Kind, SelectedTrafficMessageType));
            if (!string.IsNullOrWhiteSpace(TrafficFilter))
                rows = rows.Where(record =>
                    record.Sequence.ToString(CultureInfo.InvariantCulture).Contains(TrafficFilter, StringComparison.OrdinalIgnoreCase) ||
                    (record.DeviceId?.Contains(TrafficFilter, StringComparison.OrdinalIgnoreCase) ?? false) ||
                    record.Kind.Contains(TrafficFilter, StringComparison.OrdinalIgnoreCase) ||
                    (record.CorrelationId?.Contains(TrafficFilter, StringComparison.OrdinalIgnoreCase) ?? false) ||
                    (record.DiagnosticCode?.Contains(TrafficFilter, StringComparison.OrdinalIgnoreCase) ?? false));
            return rows.TakeLast(2_000).ToArray();
        }
    }
    /// <summary>Sanitized JSON metadata for the selected trace record.</summary>
    public string SelectedTrafficDetailsJson => SelectedTrafficRecord is null
        ? "Select a trace row to inspect its payload-free metadata."
        : JsonSerializer.Serialize(new
        {
            sessionId = Session?.SessionId.ToString("D"),
            SelectedTrafficRecord.Sequence,
            SelectedTrafficRecord.Timestamp,
            SelectedTrafficRecord.DeviceId,
            SelectedTrafficRecord.Direction,
            SelectedTrafficRecord.Kind,
            SelectedTrafficRecord.CorrelationId,
            SelectedTrafficRecord.PayloadLength,
            SelectedTrafficRecord.DiagnosticCode,
            payloadMode = "metadata-only"
        }, new JsonSerializerOptions { WriteIndented = true });
    /// <summary>Number of records in the current filtered view.</summary>
    public int VisibleTrafficCount => VisibleTraffic.Count;
    /// <summary>Receive and send totals for the currently retained session trace.</summary>
    public string TrafficDirectionSummary
    {
        get
        {
            int receive = Traffic.Count(record => record.Direction == "Receive");
            int send = Traffic.Count(record => record.Direction == "Send");
            return $"{receive} / {send}";
        }
    }
    /// <summary>Current session identifier or a useful stopped-session label.</summary>
    public string TraceSessionLabel => Session is null ? "No active session · display is empty" : $"Session {Session.SessionId:D} · live display";
    /// <summary>Action label for the live trace display pause toggle.</summary>
    public string TrafficPauseLabel => TrafficPaused ? "Resume display" : "Pause display";
    /// <summary>Number of simulator trace records discarded before the retained window.</summary>
    public int TrafficDroppedRecords => Session?.DroppedTraceRecords ?? 0;
    /// <summary>Recent runtime fault records from the active session trace.</summary>
    public IReadOnlyList<StudioTraceSnapshot> RuntimeFaultHistory => Session?.Trace
        .Where(record => record.Kind.StartsWith("Fault", StringComparison.OrdinalIgnoreCase) ||
            (record.DiagnosticCode?.StartsWith("FAULT_", StringComparison.OrdinalIgnoreCase) ?? false))
        .TakeLast(500).ToArray() ?? [];
    /// <summary>Imported and locally executed scenario reports retained for the current Studio session.</summary>
    public ObservableCollection<StudioTestReport> TestReports { get; } = [];
    /// <summary>Report selected for inspection or export; empty selects the current runtime summary.</summary>
    [ObservableProperty] private StudioTestReport? _selectedTestReport;
    /// <summary>Case filter used by the report details table.</summary>
    [ObservableProperty] private string _reportCaseFilter = string.Empty;
    /// <summary>Report format selected for export.</summary>
    [ObservableProperty] private string _reportExportFormat = "JSON";
    /// <summary>Selected assertion or scenario step in the report results table.</summary>
    [ObservableProperty] private StudioReportCase? _selectedReportCase;
    /// <summary>Formats available for test report export.</summary>
    public IReadOnlyList<string> ReportExportFormats { get; } = ["JSON", "HTML", "JUnit XML"];
    /// <summary>Source label for the report currently displayed.</summary>
    /// <summary>Selected report or a sanitized summary of the active local session.</summary>
    public StudioTestReport? DisplayedReport => SelectedTestReport ?? CreateCurrentRuntimeReport();
    /// <summary>Source label for the report currently displayed.</summary>
    public string ReportSource => DisplayedReport?.Source ?? "No active local session";
    /// <summary>Detailed assertion rows for the selected imported or scenario report.</summary>
    public IReadOnlyList<StudioReportCase> SelectedReportCases => DisplayedReport?.Cases ?? [];
    /// <summary>Filtered testcase rows for the selected report.</summary>
    public IReadOnlyList<StudioReportCase> VisibleReportCases => string.IsNullOrWhiteSpace(ReportCaseFilter)
        ? SelectedReportCases
        : SelectedReportCases.Where(item => item.Name.Contains(ReportCaseFilter, StringComparison.OrdinalIgnoreCase) ||
            item.Status.Contains(ReportCaseFilter, StringComparison.OrdinalIgnoreCase) ||
            (item.FailureCode?.Contains(ReportCaseFilter, StringComparison.OrdinalIgnoreCase) ?? false) ||
            (item.FailureMessage?.Contains(ReportCaseFilter, StringComparison.OrdinalIgnoreCase) ?? false)).ToArray();
    /// <summary>Whether the current report/filter has any testcase rows.</summary>
    public bool HasVisibleReportCases => VisibleReportCases.Count > 0;
    /// <summary>Pass count and total case count for the displayed report.</summary>
    public string ReportPassSummary => DisplayedReport is { Cases.Length: > 0 } report
        ? $"{report.Cases.Count(item => item.Status == "Passed")} / {report.Cases.Length}" : "—";
    /// <summary>Whether the displayed report has failed or timed out cases.</summary>
    public bool ReportHasFailures => DisplayedReport?.Cases.Any(item => item.Status is "Failed" or "TimedOut") ?? false;
    /// <summary>Failed case summary for the displayed report.</summary>
    public string ReportFailureSummary
    {
        get
        {
            StudioTestReport? report = DisplayedReport;
            if (report is null || report.Cases.Length == 0) return "No test cases in this report";
            int failures = report.Cases.Count(item => item.Status is "Failed" or "TimedOut");
            return failures == 0 ? "No failed cases" : $"{failures} failed or timed out";
        }
    }
    /// <summary>Total recorded case duration when the imported or local report provides it.</summary>
    public string ReportDurationSummary
    {
        get
        {
            IReadOnlyList<StudioReportCase> cases = DisplayedReport?.Cases ?? [];
            double[] durations = cases.Where(item => item.DurationMilliseconds.HasValue).Select(item => item.DurationMilliseconds!.Value).ToArray();
            return durations.Length == 0 ? "—" : $"{durations.Sum() / 1000d:0.00} s";
        }
    }
    /// <summary>Actual message count from a runtime trace or a report's trace summary.</summary>
    public string ReportMessageSummary
    {
        get
        {
            if (SelectedTestReport is null && Session is not null)
                return Session.Trace.Count(IsTransportMessageRecord).ToString(CultureInfo.InvariantCulture);
            StudioTestReport? report = SelectedTestReport;
            if (report is null || report.TraceCounts.Count == 0) return "—";
            int count = report.TraceCounts.Where(pair => pair.Key.Contains("transport", StringComparison.OrdinalIgnoreCase) ||
                pair.Key.Contains("message", StringComparison.OrdinalIgnoreCase)).Sum(pair => pair.Value);
            return count.ToString(CultureInfo.InvariantCulture);
        }
    }
    /// <summary>Payload-free timeline records associated with the selected live runtime summary.</summary>
    public IReadOnlyList<StudioTraceSnapshot> ReportTimeline => SelectedTestReport is null
        ? Session?.Trace.TakeLast(2_000).ToArray() ?? [] : [];
    /// <summary>Whether an associated execution timeline is available.</summary>
    public bool HasReportTimeline => ReportTimeline.Count > 0;
    /// <summary>Whether the selected report represents the active local session's trace.</summary>
    public bool CanOpenLiveTrace => SelectedTestReport is null && Session is not null;
    /// <summary>Profile and runtime rows for the dashboard's device inventory.</summary>
    public ObservableCollection<StudioDashboardDeviceViewModel> DashboardDevices { get; } = [];
    /// <summary>Number of devices represented by the active runtime snapshot.</summary>
    public int DashboardRunningDeviceCount => Session?.Devices.Length ?? 0;
    /// <summary>Total configured devices in the workspace.</summary>
    public int DashboardDeviceCount => DashboardDevices.Count;
    /// <summary>Non-transport runtime records retained in the current bounded trace snapshot.</summary>
    public int DashboardRuntimeEventCount => Session?.Trace.Count(record => !IsTransportMessageRecord(record)) ?? 0;
    /// <summary>Transport message records retained in the current bounded trace snapshot.</summary>
    public int DashboardMessageCount => Session?.Trace.Count(IsTransportMessageRecord) ?? 0;
    /// <summary>Whether a runtime session is ready.</summary>
    public bool IsRunning => Session is not null;
    private IReadOnlyList<StudioTraceSnapshot> _pausedTraffic = [];

    /// <summary>Exports the currently visible, payload-free trace rows.</summary>
    [RelayCommand]
    private async Task ExportTrafficAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<StudioTraceSnapshot> rows = VisibleTraffic;
        if (rows.Count == 0) { Status = "There are no visible trace records to export."; return; }
        string format = TrafficExportFormat switch { "CSV" => "csv", "Plain text" => "text", _ => "json" };
        string? path = _dialogs.SaveTraceExport(Document?.Root, format);
        if (path is null) return;
        try
        {
            string content = format switch
            {
                "csv" => _traceExportService.ExportCsv(rows, Session?.SessionId),
                "text" => _traceExportService.ExportPlainText(rows, Session?.SessionId),
                _ => _traceExportService.ExportJson(rows, Session?.SessionId, DateTimeOffset.UtcNow)
            };
            await _traceExportService.WriteAtomicAsync(path, content, cancellationToken).ConfigureAwait(true);
            Status = $"Exported {rows.Count} visible trace records as {format.ToUpperInvariant()} (metadata only; packet payloads are not retained).";
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException or OperationCanceledException)
        {
            if (exception is not OperationCanceledException) Status = $"Trace export failed: {exception.Message}";
        }
    }

    /// <summary>Clears only rows from the current display; simulator history and recording files remain intact.</summary>
    [RelayCommand]
    private void ClearDisplayedTraffic()
    {
        _trafficDisplayClearedThroughSequence = Session?.Trace.LastOrDefault()?.Sequence ?? _trafficDisplayClearedThroughSequence;
        _pausedTraffic = [];
        SelectedTrafficRecord = null;
        OnPropertyChanged(nameof(Traffic));
        NotifyTrafficChanged();
        Status = "Cleared the displayed trace collection. Simulator history and persisted recordings were not changed.";
    }

    /// <summary>Toggles whether new snapshots update the displayed trace grid.</summary>
    [RelayCommand]
    private void ToggleTrafficPause() => TrafficPaused = !TrafficPaused;

    /// <summary>Clears retained trace history in the active simulator after explicit confirmation.</summary>
    [RelayCommand]
    private void ClearSimulatorTraceHistory()
    {
        if (Session is null) { Status = "Start a simulation before clearing simulator trace history."; return; }
        if (!_dialogs.ConfirmClearSimulatorTraceHistory()) return;
        try
        {
            if (!_simulation.ClearTraceHistory()) { Status = "The active simulator session is no longer available."; return; }
            _trafficDisplayClearedThroughSequence = -1;
            _pausedTraffic = [];
            SelectedTrafficRecord = null;
            Session = _simulation.GetSnapshot();
            NotifyTrafficChanged();
            Status = "Cleared in-memory simulator trace history. New records will continue; persisted recordings were not deleted.";
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException)
        {
            Status = $"Could not clear simulator trace history: {exception.Message}";
        }
    }

    private void NotifyTrafficChanged()
    {
        OnPropertyChanged(nameof(Traffic));
        OnPropertyChanged(nameof(VisibleTraffic));
        OnPropertyChanged(nameof(VisibleTrafficCount));
        OnPropertyChanged(nameof(TrafficDroppedRecords));
        OnPropertyChanged(nameof(TrafficDirectionSummary));
        OnPropertyChanged(nameof(TraceSessionLabel));
        OnPropertyChanged(nameof(TrafficPauseLabel));
        OnPropertyChanged(nameof(TrafficSessionOptions));
        OnPropertyChanged(nameof(TrafficDeviceOptions));
        OnPropertyChanged(nameof(TrafficMessageTypeOptions));
    }

    /// <summary>Loads a workspace selected in the file picker.</summary>
    [RelayCommand]
    private async Task OpenAsync(CancellationToken cancellationToken)
    {
        string? path = _dialogs.OpenWorkspace(Document?.Root);
        if (path is not null) await LoadAsync(path, cancellationToken).ConfigureAwait(true);
    }

    /// <summary>Adds a byte field to the selected configurable packet protocol.</summary>
    [RelayCommand]
    private void AddProtocolField()
    {
        if (SelectedProfile is null) { ProtocolDesignerStatus = "Select a profile first."; return; }
        if (!StringComparer.Ordinal.Equals(ProtocolAdapterId, "protocol.packet"))
        {
            ProtocolDesignerStatus = "Select a registered configurable packet codec before adding packet fields.";
            return;
        }
        StudioProtocolFieldViewModel field = new($"field{ProtocolFields.Count + 1}",
            ProtocolFields.Count == 0 ? 0 : ProtocolFields.Max(item => item.OffsetValue + item.EncodedLength), "uint8", 1, "bigEndian");
        field.Changed += ProtocolField_Changed;
        ProtocolFields.Add(field);
        SelectedProtocolField = field;
        CommitProtocolFields();
    }

    /// <summary>Removes the selected packet field.</summary>
    [RelayCommand]
    private void DeleteProtocolField()
    {
        if (SelectedProtocolField is null) return;
        StudioProtocolFieldViewModel removed = SelectedProtocolField;
        removed.Changed -= ProtocolField_Changed;
        ProtocolFields.Remove(removed);
        SelectedProtocolField = ProtocolFields.FirstOrDefault();
        CommitProtocolFields();
    }

    /// <summary>Moves the selected packet field one position earlier.</summary>
    [RelayCommand]
    private void MoveProtocolFieldUp() => MoveProtocolField(-1);

    /// <summary>Moves the selected packet field one position later.</summary>
    [RelayCommand]
    private void MoveProtocolFieldDown() => MoveProtocolField(1);

    private void MoveProtocolField(int offset)
    {
        if (SelectedProtocolField is null) return;
        int current = ProtocolFields.IndexOf(SelectedProtocolField);
        int target = current + offset;
        if (current < 0 || target < 0 || target >= ProtocolFields.Count) return;
        ProtocolFields.Move(current, target);
        CommitProtocolFields();
    }

    /// <summary>Encodes and immediately decodes the sample through the selected registered adapter.</summary>
    [RelayCommand]
    private void EncodeProtocolSample()
    {
        if (_protocolPreview is null) { ProtocolPreviewStatus = "Protocol preview service is unavailable."; return; }
        try
        {
            StudioProtocolPreview preview = _protocolPreview.Encode(ProfileJson, ProtocolSampleJson);
            ProtocolPreviewHex = preview.Hex;
            ProtocolSampleHex = preview.Hex;
            ProtocolPreviewAscii = preview.Ascii;
            ProtocolPreviewJson = preview.DecodedJson;
            ProtocolPreviewStatus = preview.Status;
        }
        catch (Exception exception) when (exception is JsonException or InvalidDataException or InvalidOperationException or ArgumentException)
        {
            ProtocolPreviewStatus = exception.Message;
        }
    }

    /// <summary>Decodes the entered HEX sample through the selected registered adapter.</summary>
    [RelayCommand]
    private void DecodeProtocolSample()
    {
        if (_protocolPreview is null) { ProtocolPreviewStatus = "Protocol preview service is unavailable."; return; }
        try
        {
            StudioProtocolPreview preview = _protocolPreview.Decode(ProfileJson, ProtocolSampleHex);
            ProtocolPreviewHex = preview.Hex;
            ProtocolPreviewAscii = preview.Ascii;
            ProtocolPreviewJson = preview.DecodedJson;
            ProtocolPreviewStatus = preview.Status;
        }
        catch (Exception exception) when (exception is JsonException or InvalidDataException or InvalidOperationException or ArgumentException)
        {
            ProtocolPreviewStatus = exception.Message;
        }
    }

    private void ProtocolField_Changed(object? sender, EventArgs e) => CommitProtocolFields();

    private void ProtocolFields_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.NewItems is not null)
            foreach (StudioProtocolFieldViewModel item in e.NewItems) item.Changed += ProtocolField_Changed;
        if (e.OldItems is not null)
            foreach (StudioProtocolFieldViewModel item in e.OldItems) item.Changed -= ProtocolField_Changed;
    }

    private void LoadProtocolFields()
    {
        _syncingProtocolFields = true;
        try
        {
            if (string.IsNullOrWhiteSpace(ProfileJson))
            {
                ProtocolFields.Clear();
                ProtocolAdapterId = string.Empty;
                FramingAdapterId = string.Empty;
                ProtocolDesignerStatus = "This profile has no configurable packet field layout.";
                return;
            }
            JsonObject root = JsonNode.Parse(ProfileJson) as JsonObject ?? throw new InvalidDataException("The profile must be a JSON object.");
            JsonObject? protocol = root["protocol"] as JsonObject;
            JsonArray? fields = (protocol?["settings"] as JsonObject)?["fields"] as JsonArray;
            List<StudioProtocolFieldViewModel> loaded = [];
            foreach (JsonNode? node in fields ?? [])
            {
                if (node is not JsonObject field || field["name"] is null || field["offset"] is null || field["type"] is null) continue;
                var vm = new StudioProtocolFieldViewModel(field["name"]!.GetValue<string>(), field["offset"]!.GetValue<int>(),
                    field["type"]!.GetValue<string>(), field["length"]?.GetValue<int>() ?? 1,
                    field["byteOrder"]?.GetValue<string>() ?? "bigEndian");
                loaded.Add(vm);
            }
            ProtocolFields.Clear();
            ProtocolAdapterId = protocol?["plugin"]?.GetValue<string>() ?? string.Empty;
            FramingAdapterId = (root["framing"] as JsonObject)?["plugin"]?.GetValue<string>() ?? "framing.passthrough";
            foreach (StudioProtocolFieldViewModel vm in loaded) ProtocolFields.Add(vm);
            SelectedProtocolField = ProtocolFields.FirstOrDefault();
            ProtocolDesignerStatus = fields is null ? "This profile has no configurable packet field layout." :
                ProtocolFields.Count == 0 ? "Configurable packet protocol has no fields." : $"{ProtocolFields.Count} packet field(s) loaded.";
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException or InvalidDataException)
        {
            ProtocolDesignerStatus = $"Graphical fields were not refreshed: {exception.Message}";
        }
        finally { _syncingProtocolFields = false; }
    }

    private void CommitProtocolFields()
    {
        if (_syncingProtocolFields || SelectedProfile is null || !StringComparer.Ordinal.Equals(ProtocolAdapterId, "protocol.packet")) return;
        try
        {
            JsonObject root = JsonNode.Parse(ProfileJson) as JsonObject ?? throw new InvalidDataException("The profile must be a JSON object.");
            JsonObject protocol = root["protocol"] as JsonObject ?? throw new InvalidDataException("The profile has no protocol object.");
            JsonObject settings = protocol["settings"] as JsonObject ?? new JsonObject();
            JsonArray fields = [];
            foreach (StudioProtocolFieldViewModel field in ProtocolFields)
            {
                if (string.IsNullOrWhiteSpace(field.NameValue) || field.OffsetValue < 0 || field.LengthValue < 1)
                    throw new InvalidDataException("Each packet field needs a name, non-negative offset, and positive length.");
                JsonObject item = new() { ["name"] = field.NameValue, ["offset"] = field.OffsetValue, ["type"] = field.TypeValue };
                if (field.TypeValue is "hex" or "bytes" or "ascii") item["length"] = field.LengthValue;
                if (field.TypeValue is "uint16" or "int16" or "uint32" or "int32") item["byteOrder"] = field.ByteOrderValue;
                fields.Add(item);
            }
            settings["fields"] = fields;
            protocol["plugin"] = "protocol.packet";
            protocol["settings"] = settings;
            using JsonDocument updated = JsonDocument.Parse(root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
            _syncingProtocolFields = true;
            ProfileJson = JsonSerializer.Serialize(updated.RootElement, new JsonSerializerOptions { WriteIndented = true });
            WorkspaceProfileDocument updatedProfile = SelectedProfile with { Json = ProfileJson };
            int index = Profiles.IndexOf(SelectedProfile);
            if (index >= 0) Profiles[index] = updatedProfile;
            SelectedProfile = updatedProfile;
            ProtocolAdapterId = "protocol.packet";
            ProtocolDesignerStatus = $"{ProtocolFields.Count} field(s) synchronized to the canonical profile JSON.";
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException or InvalidDataException or ArgumentException)
        {
            ProtocolDesignerStatus = $"Fields not saved to JSON: {exception.Message}";
        }
        finally { _syncingProtocolFields = false; }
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
        await SetRuntimeFaultAsync(fault.Id, !fault.Enabled, cancellationToken).ConfigureAwait(true);
    }

    /// <summary>Activates a declared fault in the current runtime without changing the saved profile.</summary>
    [RelayCommand]
    private async Task ActivateRuntimeFaultAsync(StudioFaultDefinitionViewModel? fault, CancellationToken cancellationToken)
    {
        if (SelectedDevice is null || fault is null) return;
        await SetRuntimeFaultAsync(fault.Id, true, cancellationToken).ConfigureAwait(true);
    }

    /// <summary>Clears a declared fault from the current runtime while preserving its saved definition.</summary>
    [RelayCommand]
    private async Task ClearRuntimeFaultAsync(StudioFaultDefinitionViewModel? fault, CancellationToken cancellationToken)
    {
        if (SelectedDevice is null || fault is null) return;
        await SetRuntimeFaultAsync(fault.Id, false, cancellationToken).ConfigureAwait(true);
    }

    private async Task SetRuntimeFaultAsync(string faultId, bool enabled, CancellationToken cancellationToken)
    {
        try
        {
            string deviceId = SelectedDevice!.Id;
            await _simulation.SetFaultAsync(deviceId, faultId, enabled, cancellationToken).ConfigureAwait(true);
            Session = _simulation.GetSnapshot();
            SelectedDevice = Session?.Devices.FirstOrDefault(device => device.Id == deviceId);
            Status = enabled
                ? $"Runtime fault '{faultId}' was activated. The saved profile definition was not changed."
                : $"Runtime fault '{faultId}' was cleared. Its saved profile definition was retained.";
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        { Status = $"Runtime fault change for '{faultId}' was canceled."; }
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
        if (SelectedTestReport is not null) return _reportService.ExportJson(SelectedTestReport);
        StudioTestReport? report = CreateCurrentRuntimeReport();
        return report is null ? "No active session or imported report." : _reportService.ExportJson(report);
    }

    private StudioTestReport? CreateCurrentRuntimeReport()
    {
        StudioSessionSnapshot? session = _simulation?.GetSnapshot() ?? Session;
        if (session is null) return null;
        IEnumerable<StudioReportDevice> devices = DashboardDevices.Select(device => new StudioReportDevice(device.Id, device.Name, device.Transport));
        return _reportService.CreateRuntimeReport(session, devices, DateTimeOffset.UtcNow);
    }

    /// <summary>Imports a bounded JSON or JUnit XML report as non-executable data.</summary>
    [RelayCommand]
    private async Task ImportTestReportAsync(CancellationToken cancellationToken)
    {
        string? path = _dialogs?.OpenTestReport(Document?.Root);
        if (path is null) return;
        try
        {
            StudioTestReport report = await _reportService.ImportFileAsync(path, cancellationToken).ConfigureAwait(true);
            TestReports.Add(report);
            SelectedTestReport = report;
            Status = $"Imported report as data ({report.Source}); {report.Cases.Length} test case(s). No tests were executed.";
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException or System.Xml.XmlException or OperationCanceledException)
        {
            if (exception is not OperationCanceledException) Status = $"Report import failed: {exception.Message}";
        }
    }

    /// <summary>Exports the selected report or current sanitized runtime summary.</summary>
    [RelayCommand]
    private async Task ExportTestReportAsync(CancellationToken cancellationToken)
    {
        StudioTestReport? report = SelectedTestReport;
        if (report is null)
        {
            report = CreateCurrentRuntimeReport();
            if (report is null) { Status = "Select an imported report or start a local session before exporting."; return; }
        }

        string format = ReportExportFormat switch { "HTML" => "html", "JUnit XML" => "junit", _ => "json" };
        string? path = _dialogs?.SaveTestReport(Document?.Root, format);
        if (path is null) return;
        try
        {
            string content = format switch
            {
                "html" => _reportService.ExportHtml(report),
                "junit" => _reportService.ExportJUnit(report),
                _ => _reportService.ExportJson(report)
            };
            await _reportService.WriteAtomicAsync(path, content, cancellationToken).ConfigureAwait(true);
            Status = $"Exported {report.Source} report as {format.ToUpperInvariant()}.";
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException or OperationCanceledException)
        {
            if (exception is not OperationCanceledException) Status = $"Report export failed: {exception.Message}";
        }
    }

    /// <summary>Stores a locally executed scenario result separately from imported reports.</summary>
    public void RecordScenarioReport(string json)
    {
        try
        {
            StudioTestReport report = _reportService.CreateScenarioReport(json);
            TestReports.Add(report);
            SelectedTestReport = report;
            Status = $"Local scenario report recorded ({report.Cases.Length} step result(s)).";
        }
        catch (Exception exception) when (exception is JsonException or InvalidDataException or ArgumentException)
        {
            Status = $"Scenario report could not be loaded into Test Sessions: {exception.Message}";
        }
    }

    partial void OnSelectedTestReportChanged(StudioTestReport? value)
    {
        OnPropertyChanged(nameof(ReportJson));
        OnPropertyChanged(nameof(DisplayedReport));
        OnPropertyChanged(nameof(ReportSource));
        NotifyReportMetricsChanged();
        SelectedReportCase = VisibleReportCases.FirstOrDefault();
    }

    partial void OnReportCaseFilterChanged(string value)
    {
        OnPropertyChanged(nameof(VisibleReportCases));
        OnPropertyChanged(nameof(HasVisibleReportCases));
        if (SelectedReportCase is not null && !VisibleReportCases.Contains(SelectedReportCase))
            SelectedReportCase = VisibleReportCases.FirstOrDefault();
    }

    partial void OnSelectedReportCaseChanged(StudioReportCase? value)
    {
        OnPropertyChanged(nameof(HasSelectedReportCase));
        OnPropertyChanged(nameof(HasSelectedCaseFailure));
    }

    /// <summary>Whether a report case is available to inspect.</summary>
    public bool HasSelectedReportCase => SelectedReportCase is not null;
    /// <summary>Whether selected testcase data includes a failure description.</summary>
    public bool HasSelectedCaseFailure => SelectedReportCase is not null &&
        (!string.IsNullOrWhiteSpace(SelectedReportCase.FailureMessage) || !string.IsNullOrWhiteSpace(SelectedReportCase.FailureCode));

    /// <summary>Returns the report inspector to the current local runtime summary.</summary>
    [RelayCommand]
    private void ShowCurrentRuntimeReport() => SelectedTestReport = null;

    /// <summary>Formats the selected profile JSON without changing unknown data.</summary>
    [RelayCommand]
    private void FormatProfileJson()
    {
        try { SetProfileJson(ProfileJson); Status = "Profile JSON formatted."; }
        catch (Exception exception) when (exception is JsonException or InvalidDataException) { Status = exception.Message; }
    }

    /// <summary>Refreshes the physical serial port list reported by this operating system.</summary>
    [RelayCommand]
    private async Task RefreshPhysicalSerialPortsAsync(CancellationToken cancellationToken)
    {
        if (_serialDiagnostics is null) { SerialDiagnosticsStatus = "Serial diagnostics are unavailable."; return; }
        try
        {
            IReadOnlyList<string> ports = await _serialDiagnostics.GetPhysicalPortsAsync(cancellationToken).ConfigureAwait(true);
            PhysicalSerialPorts.Clear();
            foreach (string port in ports) PhysicalSerialPorts.Add(port);
            SerialDiagnosticsStatus = ports.Count == 0
                ? "The OS reported no physical serial ports. Virtual ports are managed by providers in Virtual Port Manager."
                : $"OS enumeration found {ports.Count} physical port(s). Enumeration does not test whether a port can be opened.";
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        { SerialDiagnosticsStatus = "Serial port refresh canceled."; }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException or PlatformNotSupportedException or System.ComponentModel.Win32Exception)
        { SerialDiagnosticsStatus = $"Port enumeration failed: {exception.Message}"; }
    }

    /// <summary>Applies the selected operating-system port to this serial profile.</summary>
    [RelayCommand]
    private void UseSelectedSerialPort()
    {
        if (string.IsNullOrWhiteSpace(SelectedSerialPort))
        { SerialDiagnosticsStatus = "Select a port before applying it to the profile."; return; }
        SerialPortMode = "physical";
        ApplySerialSettings();
    }

    /// <summary>Writes the graphical serial settings to the selected profile JSON.</summary>
    [RelayCommand]
    private void ApplySerialSettings() => CommitSerialSettings();

    /// <summary>Temporarily opens and releases the configured physical endpoint after explicit confirmation.</summary>
    [RelayCommand(IncludeCancelCommand = true)]
    private async Task TestSerialEndpointAsync(CancellationToken cancellationToken)
    {
        if (_serialDiagnostics is null) { SerialDiagnosticsStatus = "Serial diagnostics are unavailable."; return; }
        if (_simulation.GetSnapshot() is not null)
        { SerialDiagnosticsStatus = "Stop the active simulation before testing an endpoint; Studio will not compete with a running session."; return; }
        try
        {
            using JsonDocument profile = JsonDocument.Parse(ProfileJson);
            JsonElement transport = profile.RootElement.GetProperty("transport");
            if (!StringComparer.Ordinal.Equals(transport.GetProperty("plugin").GetString(), "transport.serial"))
            { SerialDiagnosticsStatus = "Select a serial device profile first."; return; }
            JsonElement settings = transport.GetProperty("settings");
            string mode = settings.TryGetProperty("portMode", out JsonElement modeElement) ? modeElement.GetString() ?? "physical" : "physical";
            if (!StringComparer.Ordinal.Equals(mode, "physical"))
            { SerialDiagnosticsStatus = "The selected profile uses a virtual endpoint. Select physical mode and a port to run this OS endpoint test."; return; }
            string? portName = SelectedSerialPort;
            if (string.IsNullOrWhiteSpace(portName) && settings.TryGetProperty("portName", out JsonElement configuredPort)) portName = configuredPort.GetString();
            if (string.IsNullOrWhiteSpace(portName))
            { SerialDiagnosticsStatus = "Choose or enter a physical port name before testing."; return; }
            if (!_dialogs.ConfirmSerialEndpointAccess(portName))
            { SerialDiagnosticsStatus = "Endpoint test canceled; no port was opened."; return; }
            SerialDiagnosticsStatus = $"Attempting to open {portName}…";
            SerialOpenDiagnostic diagnostic = await _serialDiagnostics.TestOpenAsync(portName, settings, cancellationToken).ConfigureAwait(true);
            SerialDiagnosticsStatus = diagnostic.Opened
                ? $"Port opened successfully: {diagnostic.Detail}"
                : $"Port open failed: {diagnostic.Detail}";
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        { SerialDiagnosticsStatus = "Endpoint test canceled. Temporary resources were released."; }
        catch (Exception exception) when (exception is JsonException or KeyNotFoundException or InvalidOperationException or IOException or UnauthorizedAccessException or ArgumentException or PlatformNotSupportedException or System.ComponentModel.Win32Exception)
        { SerialDiagnosticsStatus = $"Endpoint test could not run: {exception.Message}"; }
    }

    /// <summary>Sends a real sample request to the selected HTTP device in the active simulation.</summary>
    [RelayCommand]
    private async Task SendHttpRequestAsync(CancellationToken cancellationToken)
    {
        if (Session is null)
        {
            HttpRequestStatus = "No request was sent. Start the simulation to send an actual HTTP request; offline evaluation is not performed.";
            return;
        }
        if (_httpRequests is null)
        {
            HttpRequestStatus = "HTTP request service is unavailable.";
            return;
        }
        try
        {
            string? profileId = null;
            if (!string.IsNullOrWhiteSpace(ProfileJson))
            {
                using JsonDocument profile = JsonDocument.Parse(ProfileJson);
                if (profile.RootElement.TryGetProperty("id", out JsonElement id) && id.ValueKind == JsonValueKind.String) profileId = id.GetString();
            }
            StudioDeviceSnapshot? target = Session.Devices.FirstOrDefault(device => device.Id == HttpTestDeviceId && device.Endpoint.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
                ?? Session.Devices.FirstOrDefault(device => device.Id == profileId && device.Endpoint.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
                ?? Session.Devices.FirstOrDefault(device => device.Endpoint.StartsWith("http://", StringComparison.OrdinalIgnoreCase));
            if (target is null)
            {
                HttpRequestStatus = "No active HTTP device is available in this simulation. No offline evaluation was performed.";
                return;
            }
            HttpEndpoint = target.Endpoint;
            HttpRequestStatus = $"Sending an actual {HttpRequestMethod} request to the active simulation endpoint…";
            StudioHttpRequestResult response = await _httpRequests.SendAsync(target.Endpoint, HttpRequestMethod, HttpRequestPath,
                HttpRequestHeadersJson, HttpRequestBody, cancellationToken).ConfigureAwait(true);
            HttpResponseStatus = $"{response.StatusCode} {response.ReasonPhrase}".TrimEnd();
            HttpResponseHeaders = response.Headers;
            HttpResponseBody = response.Body;
            HttpElapsedMilliseconds = response.ElapsedMilliseconds;
            HttpRequestStatus = $"Actual HTTP request completed in {response.ElapsedMilliseconds:F1} ms. The active simulation handled this request.";
            Session = _simulation.GetSnapshot();
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        { HttpRequestStatus = "HTTP request canceled."; }
        catch (Exception exception) when (exception is not OperationCanceledException)
        { HttpRequestStatus = $"HTTP request failed: {exception.Message}"; }
    }

    /// <summary>Adds a valid generic HTTP request rule.</summary>
    [RelayCommand]
    private void AddRule()
    {
        StudioRuleViewModel rule = new($"rule-{Rules.Count + 1}", Rules.Count, "http", "GET /", "{}");
        rule.PropertyChanged += Rule_PropertyChanged;
        Rules.Add(rule);
        SelectedRule = rule;
        CommitRules();
    }

    /// <summary>Duplicates the selected rule with a unique identifier.</summary>
    [RelayCommand]
    private void DuplicateRule()
    {
        if (SelectedRule is null) return;
        string id = $"{SelectedRule.Id}-copy";
        int suffix = 2;
        while (Rules.Any(rule => StringComparer.Ordinal.Equals(rule.Id, id))) id = $"{SelectedRule.Id}-copy-{suffix++}";
        StudioRuleViewModel clone = new(id, SelectedRule.Priority, SelectedRule.MatcherType, SelectedRule.MatcherValue, SelectedRule.ResponseJson, SelectedRule.Id, SelectedRule.Original, SelectedRule.TransitionTo);
        foreach (StudioRuleConditionViewModel condition in SelectedRule.Conditions)
            clone.Conditions.Add(new(condition.Kind, condition.Name, condition.Operation, condition.ValueJson, condition.Original));
        foreach (StudioRuleActionViewModel action in SelectedRule.Actions)
            clone.Actions.Add(new(action.Type, action.Variable, action.ValueJson, action.Target, action.Expression, action.Original));
        clone.PropertyChanged += Rule_PropertyChanged;
        Rules.Add(clone); SelectedRule = clone; CommitRules();
    }

    /// <summary>Deletes the selected rule.</summary>
    [RelayCommand]
    private void DeleteRule()
    {
        if (SelectedRule is null) return;
        SelectedRule.PropertyChanged -= Rule_PropertyChanged;
        Rules.Remove(SelectedRule); SelectedRule = Rules.FirstOrDefault(); CommitRules();
    }

    /// <summary>Moves the selected rule one position earlier in tie order.</summary>
    [RelayCommand]
    private void MoveRuleUp() => MoveRule(-1);

    /// <summary>Moves the selected rule one position later in tie order.</summary>
    [RelayCommand]
    private void MoveRuleDown() => MoveRule(1);

    private void MoveRule(int delta)
    {
        int index = SelectedRule is null ? -1 : Rules.IndexOf(SelectedRule);
        int target = index + delta;
        if (index < 0 || target < 0 || target >= Rules.Count) return;
        Rules.Move(index, target); CommitRules();
    }

    /// <summary>Adds a variable equality condition to the selected rule.</summary>
    [RelayCommand] private void AddRuleCondition() { if (SelectedRule is null) return; SelectedRule.Conditions.Add(new("variable", string.Empty, "equals", "null")); CommitRules(); }
    /// <summary>Removes the selected rule's last condition.</summary>
    [RelayCommand] private void RemoveRuleCondition() { if (SelectedRule is { Conditions.Count: > 0 } rule) { rule.Conditions.RemoveAt(rule.Conditions.Count - 1); CommitRules(); } }
    /// <summary>Adds a setVariable action to the selected rule.</summary>
    [RelayCommand] private void AddRuleAction() { if (SelectedRule is null) return; SelectedRule.Actions.Add(new("setVariable", string.Empty, "null", string.Empty, string.Empty)); CommitRules(); }
    /// <summary>Removes the selected rule's last action.</summary>
    [RelayCommand] private void RemoveRuleAction() { if (SelectedRule is { Actions.Count: > 0 } rule) { rule.Actions.RemoveAt(rule.Actions.Count - 1); CommitRules(); } }

    /// <summary>Adds a persistent profile fault using a registered strategy.</summary>
    [RelayCommand(CanExecute = nameof(CanAddFaultDefinition))]
    private void AddFaultDefinition()
    {
        if (SelectedProfile is null) return;
        int index = 1;
        string id;
        do { id = $"fault-{index++}"; } while (FaultDefinitions.Any(fault => StringComparer.Ordinal.Equals(fault.Id, id)));
        FaultDefinitions.Add(new StudioFaultDefinitionViewModel(id, AvailableFaultStrategies.FirstOrDefault()?.Id ?? string.Empty,
            false, Rules.FirstOrDefault()?.Id ?? string.Empty, string.Empty, "1", "{}"));
        CommitFaultDefinitions();
    }

    private bool CanAddFaultDefinition() => SelectedProfile is not null;

    /// <summary>Removes one saved profile fault definition.</summary>
    [RelayCommand]
    private void RemoveFaultDefinition(StudioFaultDefinitionViewModel? fault)
    {
        if (fault is null) return;
        FaultDefinitions.Remove(fault);
        CommitFaultDefinitions();
    }

    private void FaultDefinitions_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.OldItems is not null) foreach (StudioFaultDefinitionViewModel item in e.OldItems) item.PropertyChanged -= FaultDefinition_PropertyChanged;
        if (e.NewItems is not null) foreach (StudioFaultDefinitionViewModel item in e.NewItems) item.PropertyChanged += FaultDefinition_PropertyChanged;
        if (e.Action != NotifyCollectionChangedAction.Move) CommitFaultDefinitions();
    }

    private void FaultDefinition_PropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e) => CommitFaultDefinitions();

    private void LoadFaultDefinitions()
    {
        if (_syncingFaults) return;
        _syncingFaults = true;
        try
        {
            using JsonDocument document = JsonDocument.Parse(ProfileJson);
            List<StudioFaultDefinitionViewModel> loaded = [];
            if (document.RootElement.TryGetProperty("faults", out JsonElement faults) && faults.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement item in faults.EnumerateArray())
                {
                    JsonElement action = item.GetProperty("action");
                    JsonElement trigger = item.TryGetProperty("trigger", out JsonElement value) ? value : default;
                    string settings = action.TryGetProperty("settings", out JsonElement settingsValue) ? settingsValue.GetRawText() : "{}";
                    string occurrence = trigger.ValueKind == JsonValueKind.Object && trigger.TryGetProperty("occurrence", out JsonElement occurrenceValue) ? occurrenceValue.GetRawText() : string.Empty;
                    string probability = trigger.ValueKind == JsonValueKind.Object && trigger.TryGetProperty("probability", out JsonElement probabilityValue) ? probabilityValue.GetRawText() : "1";
                    loaded.Add(new StudioFaultDefinitionViewModel(item.GetProperty("id").GetString() ?? string.Empty,
                        action.GetProperty("plugin").GetString() ?? string.Empty,
                        !item.TryGetProperty("enabled", out JsonElement enabled) || enabled.GetBoolean(),
                        trigger.ValueKind == JsonValueKind.Object && trigger.TryGetProperty("ruleId", out JsonElement rule) ? rule.GetString() ?? string.Empty : string.Empty,
                        occurrence, probability, settings, JsonNode.Parse(item.GetRawText()) as JsonObject));
                }
            }

            foreach (StudioFaultDefinitionViewModel item in FaultDefinitions) item.PropertyChanged -= FaultDefinition_PropertyChanged;
            FaultDefinitions.Clear();
            foreach (StudioFaultDefinitionViewModel item in loaded) FaultDefinitions.Add(item);
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException or KeyNotFoundException)
        {
            Status = $"Fault definitions were not reloaded; the last valid graphical model is retained. {exception.Message}";
        }
        finally { _syncingFaults = false; }
    }

    private void CommitFaultDefinitions()
    {
        if (_syncingFaults || SelectedProfile is null || string.IsNullOrWhiteSpace(ProfileJson)) return;
        try
        {
            JsonObject root = JsonNode.Parse(ProfileJson) as JsonObject ?? throw new InvalidDataException("The profile must be a JSON object.");
            JsonArray existing = root["faults"] as JsonArray ?? new JsonArray();
            Dictionary<string, JsonObject> preserved = existing.OfType<JsonObject>().Where(node => node["id"] is not null)
                .GroupBy(node => node["id"]!.GetValue<string>(), StringComparer.Ordinal).ToDictionary(group => group.Key, group => (JsonObject)group.First().DeepClone(), StringComparer.Ordinal);
            JsonArray updated = new();
            HashSet<string> ids = new(StringComparer.Ordinal);
            foreach (StudioFaultDefinitionViewModel fault in FaultDefinitions)
            {
                if (!System.Text.RegularExpressions.Regex.IsMatch(fault.Id, "^[a-zA-Z0-9][a-zA-Z0-9._-]*$") || !ids.Add(fault.Id))
                    throw new InvalidDataException("Fault identifiers must be unique and use letters, digits, dot, underscore, or hyphen.");
                if (!AvailableFaultStrategies.Any(descriptor => StringComparer.Ordinal.Equals(descriptor.Id, fault.StrategyId)))
                    throw new InvalidDataException($"Fault strategy '{fault.StrategyId}' is not registered.");
                if (string.IsNullOrWhiteSpace(fault.RuleId)) throw new InvalidDataException($"Fault '{fault.Id}' requires a rule ID trigger.");
                if (!Rules.Any(rule => StringComparer.Ordinal.Equals(rule.Id, fault.RuleId))) throw new InvalidDataException($"Fault '{fault.Id}' references an unknown rule '{fault.RuleId}'.");
                long occurrence = 0;
                if (fault.Occurrence.Length > 0 && (!long.TryParse(fault.Occurrence, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out occurrence) || occurrence <= 0))
                    throw new InvalidDataException($"Fault '{fault.Id}' occurrence must be a positive integer.");
                if (!double.TryParse(fault.Probability, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double probability) || !double.IsFinite(probability) || probability is < 0 or > 1)
                    throw new InvalidDataException($"Fault '{fault.Id}' probability must be between zero and one.");
                if (!string.IsNullOrWhiteSpace(fault.SettingsError)) throw new InvalidDataException($"Fault '{fault.Id}' strategy settings are invalid: {fault.SettingsError}");
                JsonObject actionSettings = JsonNode.Parse(fault.SettingsJson) as JsonObject ?? throw new InvalidDataException($"Fault '{fault.Id}' settings must be a JSON object.");
                JsonObject item = preserved.TryGetValue(fault.SourceId, out JsonObject? old) || preserved.TryGetValue(fault.Id, out old)
                    ? (JsonObject)old.DeepClone() : (JsonObject)fault.Original.DeepClone();
                item["id"] = fault.Id;
                item["enabled"] = fault.Enabled;
                JsonObject trigger = item["trigger"] as JsonObject ?? new JsonObject();
                trigger["ruleId"] = fault.RuleId;
                if (fault.Occurrence.Length > 0) trigger["occurrence"] = occurrence; else trigger.Remove("occurrence");
                trigger["probability"] = probability;
                item["trigger"] = trigger;
                JsonObject action = item["action"] as JsonObject ?? new JsonObject();
                action["plugin"] = fault.StrategyId;
                action["settings"] = actionSettings;
                item["action"] = action;
                updated.Add(item);
            }

            root["faults"] = updated;
            _syncingFaults = true;
            ProfileJson = root.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
            WorkspaceProfileDocument updatedProfile = SelectedProfile with { Json = ProfileJson };
            int profileIndex = Profiles.IndexOf(SelectedProfile);
            if (profileIndex >= 0) Profiles[profileIndex] = updatedProfile;
            SelectedProfile = updatedProfile;
            Status = $"{FaultDefinitions.Count} fault definition(s) synchronized to the profile. Runtime instances remain session-scoped.";
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException or InvalidDataException or ArgumentException)
        {
            Status = $"Fault changes were not saved to the profile: {exception.Message}";
        }
        finally { _syncingFaults = false; }
    }

    private void Rules_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        OnPropertyChanged(nameof(Rules));
    }

    partial void OnSelectedRuleChanged(StudioRuleViewModel? oldValue, StudioRuleViewModel? newValue)
    {
        if (oldValue is not null)
        {
            oldValue.Conditions.CollectionChanged -= RuleParts_CollectionChanged;
            oldValue.Actions.CollectionChanged -= RuleParts_CollectionChanged;
            foreach (StudioRuleConditionViewModel part in oldValue.Conditions) part.PropertyChanged -= RulePart_PropertyChanged;
            foreach (StudioRuleActionViewModel part in oldValue.Actions) part.PropertyChanged -= RulePart_PropertyChanged;
        }
        if (newValue is not null)
        {
            newValue.Conditions.CollectionChanged += RuleParts_CollectionChanged;
            newValue.Actions.CollectionChanged += RuleParts_CollectionChanged;
            foreach (StudioRuleConditionViewModel part in newValue.Conditions) part.PropertyChanged += RulePart_PropertyChanged;
            foreach (StudioRuleActionViewModel part in newValue.Actions) part.PropertyChanged += RulePart_PropertyChanged;
        }
    }

    private void RuleParts_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.OldItems is not null) foreach (object item in e.OldItems) if (item is System.ComponentModel.INotifyPropertyChanged changed) changed.PropertyChanged -= RulePart_PropertyChanged;
        if (e.NewItems is not null) foreach (object item in e.NewItems) if (item is System.ComponentModel.INotifyPropertyChanged changed) changed.PropertyChanged += RulePart_PropertyChanged;
        CommitRules();
        RebuildStateTransitions();
    }

    private void RulePart_PropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        RebuildStateTransitions();
        CommitRules();
    }

    /// <summary>Adds a new state node to the selected generic behavior profile.</summary>
    [RelayCommand]
    private void AddBehaviorState()
    {
        string name = $"State{BehaviorStates.Count + 1}";
        int suffix = 2;
        while (BehaviorStates.Any(state => StringComparer.Ordinal.Equals(state.Name, name))) name = $"State{BehaviorStates.Count + suffix++}";
        StudioBehaviorStateViewModel state = new(name, 42 + (BehaviorStates.Count % 3) * 190, 38 + (BehaviorStates.Count / 3) * 96, BehaviorStates.Count == 0);
        state.PropertyChanged += BehaviorState_PropertyChanged;
        BehaviorStates.Add(state); SelectedBehaviorState = state;
        if (state.IsInitial) InitialBehaviorState = name;
        CommitBehaviorDesigner();
        RebuildStateTransitions();
    }

    /// <summary>Deletes the selected state when it has no remaining rule or event references.</summary>
    [RelayCommand]
    private void DeleteBehaviorState()
    {
        if (SelectedBehaviorState is not { } state) return;
        if (BehaviorStates.Count <= 1) { BehaviorDesignerStatus = "A behavior must retain at least one state."; return; }
        bool referenced = Rules.Any(rule => StringComparer.Ordinal.Equals(rule.TransitionTo, state.Name) || rule.Conditions.Any(condition => condition.Kind == "state" && condition.Name == state.Name)) ||
            DeviceEvents.Any(ev => ev.RequiredState == state.Name || ev.Actions.Any(action => action.Type == "setState" && action.ValueJson.Trim('"') == state.Name));
        if (referenced) { BehaviorDesignerStatus = "Remove this state's rule and event references before deleting it."; return; }
        state.PropertyChanged -= BehaviorState_PropertyChanged;
        BehaviorStates.Remove(state);
        if (InitialBehaviorState == state.Name) { InitialBehaviorState = BehaviorStates[0].Name; BehaviorStates[0].IsInitial = true; }
        SelectedBehaviorState = BehaviorStates.FirstOrDefault(); CommitBehaviorDesigner();
    }

    /// <summary>Makes the selected state the behavior's initial state.</summary>
    [RelayCommand]
    private void SetInitialBehaviorState()
    {
        if (SelectedBehaviorState is null) return;
        InitialBehaviorState = SelectedBehaviorState.Name;
        foreach (StudioBehaviorStateViewModel state in BehaviorStates) state.IsInitial = ReferenceEquals(state, SelectedBehaviorState);
        CommitBehaviorDesigner();
    }

    /// <summary>Adds a typed integer behavior variable.</summary>
    [RelayCommand]
    private void AddBehaviorVariable()
    {
        string name = $"variable{BehaviorVariables.Count + 1}"; int suffix = 2;
        while (BehaviorVariables.Any(variable => StringComparer.Ordinal.Equals(variable.Name, name))) name = $"variable{BehaviorVariables.Count + suffix++}";
        StudioBehaviorVariableViewModel variable = new(name, "integer", "0");
        variable.PropertyChanged += BehaviorPart_PropertyChanged; BehaviorVariables.Add(variable); SelectedBehaviorVariable = variable;
    }

    /// <summary>Deletes the selected variable when no rule or event references it.</summary>
    [RelayCommand]
    private void DeleteBehaviorVariable()
    {
        if (SelectedBehaviorVariable is not { } variable) return;
        if (Rules.Any(rule => rule.Conditions.Any(condition => condition.Kind == "variable" && condition.Name == variable.Name) || rule.Actions.Any(action => action.Variable == variable.Name)) ||
            DeviceEvents.Any(ev => ev.Actions.Any(action => action.Variable == variable.Name)))
        { BehaviorDesignerStatus = "Remove this variable's rule and event references before deleting it."; return; }
        variable.PropertyChanged -= BehaviorPart_PropertyChanged; BehaviorVariables.Remove(variable); SelectedBehaviorVariable = null; CommitBehaviorDesigner();
    }

    /// <summary>Adds a new manually triggerable behavior event.</summary>
    [RelayCommand]
    private void AddDeviceEvent()
    {
        string id = $"event{DeviceEvents.Count + 1}"; int suffix = 2;
        while (DeviceEvents.Any(item => StringComparer.Ordinal.Equals(item.Id, id))) id = $"event{DeviceEvents.Count + suffix++}";
        StudioDeviceEventViewModel ev = new(id, id, string.Empty, "{}", new JsonObject());
        AttachDeviceEvent(ev); DeviceEvents.Add(ev); SelectedDeviceEvent = ev; CommitBehaviorDesigner();
    }

    /// <summary>Deletes the selected event declaration.</summary>
    [RelayCommand]
    private void DeleteDeviceEvent()
    {
        if (SelectedDeviceEvent is not { } ev) return;
        DetachDeviceEvent(ev); DeviceEvents.Remove(ev); SelectedDeviceEvent = DeviceEvents.FirstOrDefault(); CommitBehaviorDesigner();
    }

    /// <summary>Adds a variable assignment action to the selected event.</summary>
    [RelayCommand]
    private void AddDeviceEventAction()
    {
        if (SelectedDeviceEvent is null) return;
        SelectedDeviceEvent.Actions.Add(new StudioRuleActionViewModel("setVariable", string.Empty, "null", string.Empty, string.Empty, new JsonObject()));
    }

    /// <summary>Removes the last action from the selected event.</summary>
    [RelayCommand]
    private void RemoveDeviceEventAction()
    {
        if (SelectedDeviceEvent is { Actions.Count: > 0 } ev) ev.Actions.RemoveAt(ev.Actions.Count - 1);
    }

    /// <summary>Creates a manual event transition from the selected state to another declared state.</summary>
    [RelayCommand]
    private void AddStateTransition()
    {
        StudioBehaviorStateViewModel? source = SelectedBehaviorState ?? BehaviorStates.FirstOrDefault(state => state.IsInitial);
        StudioBehaviorStateViewModel? target = BehaviorStates.FirstOrDefault(state => !ReferenceEquals(state, source));
        if (source is null || target is null) { BehaviorDesignerStatus = "Add at least two states before creating a transition."; return; }
        string id = $"{source.Name}-{target.Name}"; int suffix = 2; string candidate = id;
        while (DeviceEvents.Any(ev => StringComparer.Ordinal.Equals(ev.Id, candidate))) candidate = $"{id}-{suffix++}";
        JsonObject action = new() { ["type"] = "setState", ["value"] = target.Name };
        StudioDeviceEventViewModel ev = new(candidate, candidate, source.Name, "{}", new JsonObject());
        ev.Actions.Add(new StudioRuleActionViewModel("setState", string.Empty, JsonSerializer.Serialize(target.Name), string.Empty, string.Empty, action));
        AttachDeviceEvent(ev); DeviceEvents.Add(ev); SelectedDeviceEvent = ev; RebuildStateTransitions(); CommitBehaviorDesigner();
    }

    /// <summary>Checks state membership, initial-state choice, event references, and event JSON fields.</summary>
    [RelayCommand]
    private void ValidateBehaviorDesigner()
    {
        if (BehaviorStates.Count == 0 || BehaviorStates.Select(state => state.Name).Distinct(StringComparer.Ordinal).Count() != BehaviorStates.Count)
        { BehaviorDesignerStatus = "State names must be unique and at least one state is required."; return; }
        if (!BehaviorStates.Any(state => state.Name == InitialBehaviorState)) { BehaviorDesignerStatus = "Initial state must name a declared state."; return; }
        if (DeviceEvents.Select(ev => ev.Id).Distinct(StringComparer.Ordinal).Count() != DeviceEvents.Count) { BehaviorDesignerStatus = "Event identifiers must be unique."; return; }
        foreach (StudioDeviceEventViewModel ev in DeviceEvents)
        {
            if (ev.RequiredState.Length > 0 && !BehaviorStates.Any(state => state.Name == ev.RequiredState)) { BehaviorDesignerStatus = $"Event '{ev.Id}' references an undeclared state."; return; }
            try { using JsonDocument _ = JsonDocument.Parse(ev.ParametersJson); }
            catch (JsonException exception) { BehaviorDesignerStatus = $"Event '{ev.Id}' parameters are invalid JSON: {exception.Message}"; return; }
        }
        BehaviorDesignerStatus = "State, variable, and event declarations passed the editor's reference checks. Full profile validation remains available from Profiles.";
    }

    private void LoadBehaviorDesigner()
    {
        if (_syncingBehaviorDesigner) return;
        _syncingBehaviorDesigner = true;
        try
        {
            JsonObject root = JsonNode.Parse(ProfileJson) as JsonObject ?? throw new InvalidDataException("The profile must be a JSON object.");
            JsonObject behavior = root["behavior"] as JsonObject ?? new JsonObject();
            string initial = behavior["initialState"]?.GetValue<string>() ?? string.Empty;
            string[] stateNames = (behavior["states"] as JsonArray ?? new JsonArray()).Select(node => node?.GetValue<string>() ?? string.Empty).ToArray();
            foreach (StudioBehaviorStateViewModel state in BehaviorStates) state.PropertyChanged -= BehaviorState_PropertyChanged;
            BehaviorStates.Clear();
            for (int index = 0; index < stateNames.Length; index++)
            {
                StudioBehaviorStateViewModel state = new(stateNames[index], 42 + (index % 3) * 190, 38 + (index / 3) * 96, stateNames[index] == initial);
                state.PropertyChanged += BehaviorState_PropertyChanged; BehaviorStates.Add(state);
            }
            InitialBehaviorState = initial; SelectedBehaviorState = BehaviorStates.FirstOrDefault();

            foreach (StudioBehaviorVariableViewModel variable in BehaviorVariables) variable.PropertyChanged -= BehaviorPart_PropertyChanged;
            BehaviorVariables.Clear();
            foreach (KeyValuePair<string, JsonNode?> pair in (behavior["variables"] as JsonObject ?? new JsonObject()))
            {
                string value = pair.Value?.ToJsonString(new JsonSerializerOptions { WriteIndented = true }) ?? "null";
                StudioBehaviorVariableViewModel variable = new(pair.Key, GetJsonValueType(value), value, pair.Value);
                variable.PropertyChanged += BehaviorPart_PropertyChanged; BehaviorVariables.Add(variable);
            }
            SelectedBehaviorVariable = BehaviorVariables.FirstOrDefault();

            foreach (StudioDeviceEventViewModel ev in DeviceEvents) DetachDeviceEvent(ev);
            DeviceEvents.Clear();
            foreach (JsonObject item in (root["events"] as JsonArray ?? new JsonArray()).OfType<JsonObject>())
            {
                StudioDeviceEventViewModel ev = new(item["id"]?.GetValue<string>() ?? string.Empty, item["displayName"]?.GetValue<string>() ?? item["id"]?.GetValue<string>() ?? string.Empty,
                    item["requiredState"]?.GetValue<string>() ?? string.Empty, item["parameters"]?.ToJsonString(new JsonSerializerOptions { WriteIndented = true }) ?? "{}", item);
                foreach (JsonObject action in (item["actions"] as JsonArray ?? new JsonArray()).OfType<JsonObject>())
                    ev.Actions.Add(new(action["type"]?.GetValue<string>() ?? "setVariable", action["variable"]?.GetValue<string>() ?? string.Empty,
                        action["value"]?.ToJsonString() ?? "null", action["target"]?.GetValue<string>() ?? string.Empty,
                        action["expression"]?.GetValue<string>() ?? string.Empty, action));
                AttachDeviceEvent(ev); DeviceEvents.Add(ev);
            }
            SelectedDeviceEvent = DeviceEvents.FirstOrDefault(); RebuildStateTransitions();
            BehaviorDesignerStatus = $"Loaded {BehaviorStates.Count} state(s), {BehaviorVariables.Count} variable(s), and {DeviceEvents.Count} event(s).";
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException or InvalidDataException)
        { BehaviorDesignerStatus = $"Model was not refreshed; the last valid editor state is retained. {exception.Message}"; }
        finally { _syncingBehaviorDesigner = false; }
    }

    private void CommitBehaviorDesigner()
    {
        if (_syncingBehaviorDesigner || SelectedProfile is null || string.IsNullOrWhiteSpace(ProfileJson)) return;
        try
        {
            if (BehaviorStates.Select(state => state.Name).Any(string.IsNullOrWhiteSpace) || BehaviorStates.Select(state => state.Name).Distinct(StringComparer.Ordinal).Count() != BehaviorStates.Count)
                throw new InvalidDataException("State names must be non-empty and unique.");
            if (!BehaviorStates.Any(state => state.Name == InitialBehaviorState)) throw new InvalidDataException("Initial state must name a declared state.");
            JsonObject root = JsonNode.Parse(ProfileJson) as JsonObject ?? throw new InvalidDataException("The profile must be a JSON object.");
            JsonObject behavior = root["behavior"] as JsonObject ?? new JsonObject { ["plugin"] = "behavior.generic" };
            JsonArray states = new(); foreach (StudioBehaviorStateViewModel state in BehaviorStates) states.Add(state.Name);
            behavior["states"] = states; behavior["initialState"] = InitialBehaviorState;
            JsonObject variables = new();
            foreach (StudioBehaviorVariableViewModel variable in BehaviorVariables)
            {
                if (string.IsNullOrWhiteSpace(variable.Name) || variables.ContainsKey(variable.Name)) throw new InvalidDataException("Variable names must be non-empty and unique.");
                JsonNode? value = JsonNode.Parse(variable.InitialValueJson);
                string valueType = GetJsonValueType(variable.InitialValueJson);
                if (!StringComparer.Ordinal.Equals(valueType, variable.DataType)) throw new InvalidDataException($"Variable '{variable.Name}' value does not match type '{variable.DataType}'.");
                variables[variable.Name] = value;
            }
            behavior["variables"] = variables; root["behavior"] = behavior;

            Dictionary<string, string> renamedStates = BehaviorStates.Where(state => state.OriginalName != state.Name).ToDictionary(state => state.OriginalName, state => state.Name, StringComparer.Ordinal);
            foreach (JsonObject rule in (root["rules"] as JsonArray ?? new JsonArray()).OfType<JsonObject>())
            {
                if (rule["transitionTo"] is JsonValue target && renamedStates.TryGetValue(target.GetValue<string>(), out string? renamed)) rule["transitionTo"] = renamed;
                foreach (JsonObject condition in (rule["conditions"] as JsonArray ?? new JsonArray()).OfType<JsonObject>())
                    if (condition["state"] is JsonValue state && renamedStates.TryGetValue(state.GetValue<string>(), out string? rename)) condition["state"] = rename;
                foreach (JsonObject action in (rule["actions"] as JsonArray ?? new JsonArray()).OfType<JsonObject>())
                    if (action["type"]?.GetValue<string>() == "setState" && action["value"] is JsonValue state && renamedStates.TryGetValue(state.GetValue<string>(), out string? renamedTarget)) action["value"] = renamedTarget;
            }
            JsonArray events = new();
            foreach (StudioDeviceEventViewModel ev in DeviceEvents)
            {
                if (string.IsNullOrWhiteSpace(ev.Id) || events.OfType<JsonObject>().Any(item => item["id"]?.GetValue<string>() == ev.Id)) throw new InvalidDataException("Event identifiers must be non-empty and unique.");
                JsonObject item = (JsonObject)ev.Original.DeepClone(); item["id"] = ev.Id;
                if (ev.DisplayName.Length > 0) item["displayName"] = ev.DisplayName; else item.Remove("displayName");
                if (ev.RequiredState.Length > 0)
                {
                    string state = renamedStates.GetValueOrDefault(ev.RequiredState, ev.RequiredState);
                    if (!BehaviorStates.Any(candidate => candidate.Name == state)) throw new InvalidDataException($"Event '{ev.Id}' requires undeclared state '{state}'.");
                    item["requiredState"] = state;
                }
                else item.Remove("requiredState");
                item["parameters"] = JsonNode.Parse(ev.ParametersJson) as JsonObject ?? throw new InvalidDataException($"Event '{ev.Id}' parameters must be a JSON object.");
                JsonArray actions = new();
                foreach (StudioRuleActionViewModel action in ev.Actions)
                {
                    JsonObject actionNode = (JsonObject)action.Original.DeepClone(); actionNode["type"] = action.Type;
                    if (action.Variable.Length > 0) actionNode["variable"] = action.Variable; else actionNode.Remove("variable");
                    if (action.Expression.Length > 0) actionNode["expression"] = action.Expression; else actionNode.Remove("expression");
                    if (action.Type is "setVariable" or "setState" or "increment") actionNode["value"] = JsonNode.Parse(action.ValueJson);
                    actions.Add(actionNode);
                }
                item["actions"] = actions; events.Add(item);
            }
            root["events"] = events;

            _syncingBehaviorDesigner = true;
            ProfileJson = root.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
            foreach (StudioBehaviorStateViewModel state in BehaviorStates) state.AcceptCurrentName();
            foreach (StudioDeviceEventViewModel ev in DeviceEvents)
            {
                ev.RequiredState = renamedStates.GetValueOrDefault(ev.RequiredState, ev.RequiredState);
                foreach (StudioRuleActionViewModel action in ev.Actions.Where(action => action.Type == "setState"))
                {
                    string? currentTarget = JsonNode.Parse(action.ValueJson)?.GetValue<string>();
                    if (currentTarget is not null && renamedStates.TryGetValue(currentTarget, out string? renamedTarget)) action.ValueJson = JsonSerializer.Serialize(renamedTarget);
                }
            }
            WorkspaceProfileDocument updated = SelectedProfile with { Json = ProfileJson };
            int index = Profiles.IndexOf(SelectedProfile); if (index >= 0) Profiles[index] = updated;
            SelectedProfile = updated; RebuildStateTransitions();
            BehaviorDesignerStatus = $"Synchronized {BehaviorStates.Count} state(s), {BehaviorVariables.Count} variable(s), and {DeviceEvents.Count} event(s) to profile JSON.";
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException or InvalidDataException or ArgumentException)
        { BehaviorDesignerStatus = $"Model changes are not saved to profile JSON: {exception.Message}"; }
        finally { _syncingBehaviorDesigner = false; }
    }

    private void BehaviorDesigner_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        OnPropertyChanged(nameof(BehaviorStates)); OnPropertyChanged(nameof(BehaviorVariables)); OnPropertyChanged(nameof(DeviceEvents));
        CommitBehaviorDesigner();
    }

    partial void OnSelectedBehaviorStateChanged(StudioBehaviorStateViewModel? oldValue, StudioBehaviorStateViewModel? newValue)
    {
        if (oldValue is not null) oldValue.IsSelected = false;
        if (newValue is not null) newValue.IsSelected = true;
    }

    private void BehaviorState_PropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (sender is StudioBehaviorStateViewModel state && e.PropertyName == nameof(state.Name) && state.OriginalName == InitialBehaviorState) InitialBehaviorState = state.Name;
        if (sender is StudioBehaviorStateViewModel changed && e.PropertyName == nameof(changed.IsInitial) && changed.IsInitial && !_syncingBehaviorDesigner) InitialBehaviorState = changed.Name;
        RebuildStateTransitions();
        if (!_syncingBehaviorDesigner && e.PropertyName is nameof(StudioBehaviorStateViewModel.Name) or nameof(StudioBehaviorStateViewModel.IsInitial)) CommitBehaviorDesigner();
    }

    private void BehaviorPart_PropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e) => CommitBehaviorDesigner();
    private void DeviceEvent_PropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e) => CommitBehaviorDesigner();
    private void DeviceEventActions_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.OldItems is not null) foreach (StudioRuleActionViewModel item in e.OldItems) item.PropertyChanged -= DeviceEvent_PropertyChanged;
        if (e.NewItems is not null) foreach (StudioRuleActionViewModel item in e.NewItems) item.PropertyChanged += DeviceEvent_PropertyChanged;
        CommitBehaviorDesigner();
    }

    private void AttachDeviceEvent(StudioDeviceEventViewModel ev)
    {
        ev.PropertyChanged += DeviceEvent_PropertyChanged; ev.Actions.CollectionChanged += DeviceEventActions_CollectionChanged;
        foreach (StudioRuleActionViewModel action in ev.Actions) action.PropertyChanged += DeviceEvent_PropertyChanged;
    }
    private void DetachDeviceEvent(StudioDeviceEventViewModel ev)
    {
        ev.PropertyChanged -= DeviceEvent_PropertyChanged; ev.Actions.CollectionChanged -= DeviceEventActions_CollectionChanged;
        foreach (StudioRuleActionViewModel action in ev.Actions) action.PropertyChanged -= DeviceEvent_PropertyChanged;
    }

    private void RebuildStateTransitions()
    {
        StateTransitions.Clear();
        Dictionary<string, StudioBehaviorStateViewModel> states = BehaviorStates.ToDictionary(state => state.Name, StringComparer.Ordinal);
        foreach (StudioRuleViewModel rule in Rules)
        {
            string? from = rule.Conditions.FirstOrDefault(condition => condition.Kind == "state")?.Name;
            if (from is not null && states.TryGetValue(from, out StudioBehaviorStateViewModel? source) && states.TryGetValue(rule.TransitionTo, out StudioBehaviorStateViewModel? target))
                StateTransitions.Add(new(rule.Id, source, target));
            else if (from is null && states.TryGetValue(rule.TransitionTo, out StudioBehaviorStateViewModel? unguardedTarget))
                foreach (StudioBehaviorStateViewModel anyState in BehaviorStates)
                    StateTransitions.Add(new($"{rule.Id} · any state", anyState, unguardedTarget));
        }
        foreach (StudioDeviceEventViewModel ev in DeviceEvents)
        {
            foreach (StudioRuleActionViewModel action in ev.Actions.Where(action => action.Type == "setState"))
            {
                string targetName = JsonNode.Parse(action.ValueJson)?.GetValue<string>() ?? string.Empty;
                if (!states.TryGetValue(targetName, out StudioBehaviorStateViewModel? target)) continue;
                if (states.TryGetValue(ev.RequiredState, out StudioBehaviorStateViewModel? source)) StateTransitions.Add(new(ev.Id, source, target));
                else foreach (StudioBehaviorStateViewModel anyState in BehaviorStates) StateTransitions.Add(new($"{ev.Id} · any state", anyState, target));
            }
        }
    }

    private static string GetJsonValueType(string json)
    {
        using JsonDocument document = JsonDocument.Parse(json);
        return document.RootElement.ValueKind switch
        {
            JsonValueKind.String => "string", JsonValueKind.Number when document.RootElement.TryGetInt64(out _) => "integer",
            JsonValueKind.Number => "number", JsonValueKind.True or JsonValueKind.False => "boolean", JsonValueKind.Object => "object",
            JsonValueKind.Array => "array", JsonValueKind.Null => "null", _ => throw new JsonException("Unsupported variable value type.")
        };
    }

    private void Rule_PropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        RebuildStateTransitions();
        CommitRules();
    }

    private void LoadRules()
    {
        if (_syncingRules) return;
        _syncingRules = true;
        try
        {
            JsonObject root = JsonNode.Parse(ProfileJson) as JsonObject ?? throw new InvalidDataException("The profile must be a JSON object.");
            List<StudioRuleViewModel> loaded = [];
            foreach (JsonObject node in (root["rules"] as JsonArray ?? new JsonArray()).OfType<JsonObject>())
            {
                JsonObject match = node["match"] as JsonObject ?? new JsonObject();
                string type = match["type"]?.GetValue<string>() ?? (match.ContainsKey("method") || match.ContainsKey("path") ? "http" : "ascii");
                string value = type switch
                {
                    "http" => $"{match["method"]?.GetValue<string>() ?? "GET"} {match["path"]?.GetValue<string>() ?? "/"}",
                    "hex" => match["value"]?.GetValue<string>() ?? string.Empty,
                    _ => match["value"]?.GetValue<string>() ?? string.Empty,
                };
                string id = node["id"]?.GetValue<string>() ?? "rule";
                StudioRuleViewModel model = new(id, node["priority"]?.GetValue<int>() ?? 0, type, value,
                    node["response"]?.ToJsonString(new JsonSerializerOptions { WriteIndented = true }) ?? "{}", id, node,
                    node["transitionTo"]?.GetValue<string>() ?? string.Empty);
                foreach (JsonObject condition in (node["conditions"] as JsonArray ?? new JsonArray()).OfType<JsonObject>())
                {
                    string kind = condition["state"] is null ? "variable" : "state";
                    model.Conditions.Add(new(kind, condition[kind]?.GetValue<string>() ?? string.Empty,
                        condition["operator"]?.GetValue<string>() ?? "equals", condition["value"]?.ToJsonString() ?? "null", condition));
                }
                foreach (JsonObject action in (node["actions"] as JsonArray ?? new JsonArray()).OfType<JsonObject>())
                    model.Actions.Add(new(action["type"]?.GetValue<string>() ?? "setVariable", action["variable"]?.GetValue<string>() ?? string.Empty,
                        action["value"]?.ToJsonString() ?? "null", action["target"]?.GetValue<string>() ?? string.Empty,
                        action["expression"]?.GetValue<string>() ?? string.Empty, action));
                loaded.Add(model);
            }
            foreach (StudioRuleViewModel rule in Rules) rule.PropertyChanged -= Rule_PropertyChanged;
            Rules.Clear();
            foreach (StudioRuleViewModel rule in loaded) { rule.PropertyChanged += Rule_PropertyChanged; Rules.Add(rule); }
            SelectedRule = Rules.FirstOrDefault();
            RuleDesignerStatus = $"{Rules.Count} rule(s) loaded from the profile.";
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException or InvalidDataException)
        {
            RuleDesignerStatus = $"Rules were not reloaded; the last valid graphical model is retained. {exception.Message}";
        }
        finally { _syncingRules = false; }
    }

    private void CommitRules()
    {
        if (_syncingRules || SelectedProfile is null || string.IsNullOrWhiteSpace(ProfileJson)) return;
        try
        {
            JsonObject root = JsonNode.Parse(ProfileJson) as JsonObject ?? throw new InvalidDataException("The profile must be a JSON object.");
            JsonArray existing = root["rules"] as JsonArray ?? new JsonArray();
            Dictionary<string, JsonObject> preserved = existing.OfType<JsonObject>().Where(node => node["id"] is not null)
                .GroupBy(node => node["id"]!.GetValue<string>(), StringComparer.Ordinal).ToDictionary(group => group.Key, group => (JsonObject)group.First().DeepClone(), StringComparer.Ordinal);
            JsonArray updatedRules = new();
            foreach (StudioRuleViewModel rule in Rules)
            {
                if (!System.Text.RegularExpressions.Regex.IsMatch(rule.Id, "^[a-zA-Z0-9][a-zA-Z0-9._-]*$") || !int.TryParse(rule.Priority.ToString(), out _))
                    throw new InvalidDataException("Rule identifiers must use letters, digits, dot, underscore, or hyphen.");
                JsonObject node = preserved.TryGetValue(rule.SourceId, out JsonObject? old) || preserved.TryGetValue(rule.Id, out old)
                    ? (JsonObject)old.DeepClone() : (JsonObject)rule.Original.DeepClone();
                node["id"] = rule.Id; node["priority"] = rule.Priority;
                JsonObject match = node["match"] as JsonObject ?? new JsonObject();
                switch (rule.MatcherType)
                {
                    case "http":
                        string[] request = rule.MatcherValue.Trim().Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
                        if (request.Length != 2) throw new InvalidDataException("HTTP match must use METHOD /path format.");
                        match["method"] = request[0].ToUpperInvariant(); match["path"] = request[1]; match.Remove("type"); match.Remove("value"); break;
                    case "hex": match["type"] = "hex"; match["value"] = rule.MatcherValue; match.Remove("method"); match.Remove("path"); break;
                    case "ascii": match["type"] = "ascii"; match["value"] = rule.MatcherValue; match.Remove("method"); match.Remove("path"); break;
                    default: throw new InvalidDataException("Select a supported generic matcher (HTTP, HEX, or ASCII).");
                }
                node["match"] = match;
                JsonNode? response = JsonNode.Parse(rule.ResponseJson);
                node["response"] = response as JsonObject ?? throw new InvalidDataException("Response configuration must be a JSON object.");
                if (rule.TransitionTo.Length > 0) node["transitionTo"] = rule.TransitionTo; else node.Remove("transitionTo");
                JsonArray conditions = new();
                foreach (StudioRuleConditionViewModel condition in rule.Conditions)
                {
                    if (string.IsNullOrWhiteSpace(condition.Name)) throw new InvalidDataException("Each rule condition requires a state or variable name.");
                    JsonObject item = (JsonObject)condition.Original.DeepClone();
                    item.Remove("state"); item.Remove("variable"); item.Remove("operator"); item.Remove("value");
                    if (condition.Kind == "state") item["state"] = condition.Name;
                    else if (condition.Kind == "variable")
                    {
                        item["variable"] = condition.Name; item["operator"] = condition.Operation;
                        item["value"] = JsonNode.Parse(condition.ValueJson);
                    }
                    else throw new InvalidDataException("Condition kind must be state or variable.");
                    conditions.Add(item);
                }
                JsonArray actions = new();
                foreach (StudioRuleActionViewModel action in rule.Actions)
                {
                    JsonObject item = (JsonObject)action.Original.DeepClone();
                    item["type"] = action.Type;
                    if (action.Variable.Length > 0) item["variable"] = action.Variable; else item.Remove("variable");
                    if (action.Target.Length > 0) item["target"] = action.Target; else item.Remove("target");
                    if (action.Expression.Length > 0) item["expression"] = action.Expression; else item.Remove("expression");
                    if (action.Type is "setVariable" or "send") item["value"] = JsonNode.Parse(action.ValueJson);
                    actions.Add(item);
                }
                node["conditions"] = conditions; node["actions"] = actions;
                updatedRules.Add(node);
            }
            root["rules"] = updatedRules;
            _syncingRules = true;
            ProfileJson = root.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
            WorkspaceProfileDocument updated = SelectedProfile with { Json = ProfileJson };
            int profileIndex = Profiles.IndexOf(SelectedProfile); if (profileIndex >= 0) Profiles[profileIndex] = updated;
            SelectedProfile = updated;
            RuleDesignerStatus = $"{Rules.Count} rule(s) synchronized. Conditions and actions on existing rules are preserved.";
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException or InvalidDataException or ArgumentException)
        {
            RuleDesignerStatus = $"Rule changes are not saved to the profile: {exception.Message}";
        }
        finally { _syncingRules = false; }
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
                        NotifyTrafficChanged();
                        OnPropertyChanged(nameof(ReportJson));
                        OnPropertyChanged(nameof(DisplayedReport));
                        OnPropertyChanged(nameof(ReportSource));
                        NotifyReportMetricsChanged();
                    });
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { }
    }

    partial void OnSelectedProfileChanged(WorkspaceProfileDocument? value)
    {
        AddFaultDefinitionCommand.NotifyCanExecuteChanged();
        ProfileJson = value?.Json ?? string.Empty;
        if (value is null) return;
        string profileId = GetProfileId(value);
        SelectedDashboardDevice = DashboardDevices.FirstOrDefault(device => StringComparer.Ordinal.Equals(device.Id, profileId));
    }

    partial void OnProfileJsonChanged(string value)
    {
        if (!_syncingProtocolFields) LoadProtocolFields();
        if (!_syncingRules) LoadRules();
        if (!_syncingBehaviorDesigner) LoadBehaviorDesigner();
        if (!_syncingSerialSelection) LoadSerialPortSelection();
        if (!_syncingHttpSettings) LoadHttpEndpointSettings();
        if (!_syncingFaults) LoadFaultDefinitions();
    }

    private void LoadSerialPortSelection()
    {
        if (_syncingSerialSelection) return;
        _syncingSerialSelection = true;
        try
        {
            SelectedSerialPort = null;
            SerialPortMode = "physical";
            SerialBaudRate = 9600;
            SerialDataBits = 8;
            SerialParity = "None";
            SerialStopBit = "One";
            SerialHandshake = "None";
            using JsonDocument profile = JsonDocument.Parse(ProfileJson);
            if (!profile.RootElement.TryGetProperty("transport", out JsonElement transport) ||
                !transport.TryGetProperty("settings", out JsonElement settings)) return;
            SelectedSerialPort = settings.TryGetProperty("portName", out JsonElement name) ? name.GetString() : null;
            SerialPortMode = GetSettingString(settings, "portMode", "physical");
            SerialBaudRate = GetSettingInt(settings, "baudRate", 9600);
            SerialDataBits = GetSettingInt(settings, "dataBits", 8);
            SerialParity = GetSettingString(settings, "parity", "None");
            SerialStopBit = GetSettingString(settings, "stopBits", "One");
            SerialHandshake = GetSettingString(settings, "handshake", "None");
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException)
        { SerialDiagnosticsStatus = "Port selection was not refreshed because profile JSON is invalid."; }
        finally { _syncingSerialSelection = false; }
    }

    private void LoadHttpEndpointSettings()
    {
        if (_syncingHttpSettings || string.IsNullOrWhiteSpace(ProfileJson)) return;
        _syncingHttpSettings = true;
        try
        {
            HttpBindHost = "127.0.0.1";
            HttpBindPort = 0;
            using JsonDocument profile = JsonDocument.Parse(ProfileJson);
            if (!profile.RootElement.TryGetProperty("transport", out JsonElement transport) ||
                !transport.TryGetProperty("plugin", out JsonElement plugin) || plugin.GetString() != "transport.http" ||
                !transport.TryGetProperty("settings", out JsonElement settings)) return;
            HttpBindHost = GetSettingString(settings, "host", "127.0.0.1");
            HttpBindPort = GetSettingInt(settings, "port", 0);
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException)
        { HttpEndpointSettingsStatus = "HTTP endpoint settings were not refreshed because profile JSON is invalid."; }
        finally { _syncingHttpSettings = false; }
    }

    /// <summary>Writes loopback host and port settings into the canonical HTTP profile.</summary>
    [RelayCommand]
    private void ApplyHttpEndpointSettings()
    {
        if (SelectedProfile is null || string.IsNullOrWhiteSpace(ProfileJson)) return;
        try
        {
            if (!IPAddress.TryParse(HttpBindHost, out IPAddress? address) || !IPAddress.IsLoopback(address))
                throw new InvalidDataException("HTTP simulation bind address must be an explicit IPv4 or IPv6 loopback address.");
            if (HttpBindPort is < 0 or > 65535) throw new InvalidDataException("HTTP port must be between 0 and 65535.");
            JsonObject root = JsonNode.Parse(ProfileJson) as JsonObject ?? throw new InvalidDataException("The profile must be a JSON object.");
            JsonObject transport = root["transport"] as JsonObject ?? throw new InvalidDataException("The profile has no transport object.");
            if (!StringComparer.Ordinal.Equals(transport["plugin"]?.GetValue<string>(), "transport.http"))
                throw new InvalidDataException("The selected profile does not use the HTTP transport.");
            JsonObject settings = transport["settings"] as JsonObject ?? new JsonObject();
            settings["host"] = address.ToString();
            settings["port"] = HttpBindPort;
            transport["settings"] = settings;
            _syncingHttpSettings = true;
            ProfileJson = root.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
            WorkspaceProfileDocument updated = SelectedProfile with { Json = ProfileJson };
            int index = Profiles.IndexOf(SelectedProfile);
            if (index >= 0) Profiles[index] = updated;
            SelectedProfile = updated;
            HttpEndpointSettingsStatus = Session is null
                ? "HTTP endpoint settings were applied to the profile. Save it before starting the simulation."
                : "HTTP endpoint settings were applied to the profile. Stop and restart the simulation to use them.";
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException or InvalidDataException)
        { HttpEndpointSettingsStatus = $"HTTP endpoint settings were not applied: {exception.Message}"; }
        finally { _syncingHttpSettings = false; }
    }

    private void CommitSerialSettings()
    {
        if (SelectedProfile is null || string.IsNullOrWhiteSpace(ProfileJson)) return;
        try
        {
            JsonObject root = JsonNode.Parse(ProfileJson) as JsonObject ?? throw new InvalidDataException("The profile must be a JSON object.");
            JsonObject transport = root["transport"] as JsonObject ?? throw new InvalidDataException("The profile has no transport object.");
            if (!StringComparer.Ordinal.Equals(transport["plugin"]?.GetValue<string>(), "transport.serial")) return;
            JsonObject settings = transport["settings"] as JsonObject ?? new JsonObject();
            if (SerialBaudRate is < 1 or > 12000000) throw new InvalidDataException("Baud rate must be between 1 and 12,000,000.");
            if (SerialDataBits is < 5 or > 8) throw new InvalidDataException("Data bits must be between 5 and 8.");
            if (!SerialPortModes.Contains(SerialPortMode, StringComparer.Ordinal) || !SerialParities.Contains(SerialParity, StringComparer.Ordinal) ||
                !SerialStopBits.Contains(SerialStopBit, StringComparer.Ordinal) || !SerialHandshakes.Contains(SerialHandshake, StringComparer.Ordinal))
                throw new InvalidDataException("One or more serial selections are unsupported.");
            settings["portMode"] = SerialPortMode;
            if (SerialPortMode == "physical")
            {
                if (string.IsNullOrWhiteSpace(SelectedSerialPort)) throw new InvalidDataException("Select a physical port name.");
                settings["portName"] = SelectedSerialPort;
            }
            else settings.Remove("portName");
            settings["baudRate"] = SerialBaudRate;
            settings["dataBits"] = SerialDataBits;
            settings["parity"] = SerialParity;
            settings["stopBits"] = SerialStopBit;
            settings["handshake"] = SerialHandshake;
            transport["settings"] = settings;
            _syncingSerialSelection = true;
            ProfileJson = root.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
            WorkspaceProfileDocument updated = SelectedProfile with { Json = ProfileJson };
            int index = Profiles.IndexOf(SelectedProfile);
            if (index >= 0) Profiles[index] = updated;
            SelectedProfile = updated;
            SerialDiagnosticsStatus = "Graphical serial settings were applied to the profile. Save the profile to persist them.";
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException or InvalidDataException)
        { SerialDiagnosticsStatus = $"Port selection was not written to profile JSON: {exception.Message}"; }
        finally { _syncingSerialSelection = false; }
    }

    private static string GetSettingString(JsonElement settings, string name, string fallback) =>
        settings.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() ?? fallback : fallback;

    private static int GetSettingInt(JsonElement settings, string name, int fallback) =>
        settings.TryGetProperty(name, out JsonElement value) && value.TryGetInt32(out int result) ? result : fallback;

    partial void OnInitialBehaviorStateChanged(string value)
    {
        if (_syncingBehaviorDesigner) return;
        _syncingBehaviorDesigner = true;
        try { foreach (StudioBehaviorStateViewModel state in BehaviorStates) state.IsInitial = StringComparer.Ordinal.Equals(state.Name, value); }
        finally { _syncingBehaviorDesigner = false; }
        CommitBehaviorDesigner();
    }

    partial void OnProtocolAdapterIdChanged(string value)
    {
        if (_syncingProtocolFields || SelectedProfile is null || string.IsNullOrWhiteSpace(value)) return;
        try
        {
            JsonObject root = JsonNode.Parse(ProfileJson) as JsonObject ?? throw new InvalidDataException("The profile must be a JSON object.");
            JsonObject protocol = root["protocol"] as JsonObject ?? new JsonObject();
            protocol["plugin"] = value;
            root["protocol"] = protocol;
            _syncingProtocolFields = true;
            ProfileJson = root.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
            WorkspaceProfileDocument updated = SelectedProfile with { Json = ProfileJson };
            int index = Profiles.IndexOf(SelectedProfile);
            if (index >= 0) Profiles[index] = updated;
            SelectedProfile = updated;
            LoadProtocolFields();
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException or InvalidDataException)
        {
            ProtocolDesignerStatus = $"Could not change protocol adapter: {exception.Message}";
        }
        finally { _syncingProtocolFields = false; }
    }

    partial void OnFramingAdapterIdChanged(string value)
    {
        if (_syncingProtocolFields || SelectedProfile is null || string.IsNullOrWhiteSpace(value)) return;
        try
        {
            JsonObject root = JsonNode.Parse(ProfileJson) as JsonObject ?? throw new InvalidDataException("The profile must be a JSON object.");
            JsonObject framing = root["framing"] as JsonObject ?? new JsonObject();
            framing["plugin"] = value;
            root["framing"] = framing;
            _syncingProtocolFields = true;
            ProfileJson = root.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
            WorkspaceProfileDocument updated = SelectedProfile with { Json = ProfileJson };
            int index = Profiles.IndexOf(SelectedProfile);
            if (index >= 0) Profiles[index] = updated;
            SelectedProfile = updated;
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException or InvalidDataException)
        {
            ProtocolDesignerStatus = $"Could not change framing adapter: {exception.Message}";
        }
        finally { _syncingProtocolFields = false; }
    }

    partial void OnSelectedDashboardDeviceChanged(StudioDashboardDeviceViewModel? value)
    {
        if (value is null) return;
        SelectedProfile = Profiles.FirstOrDefault(profile => StringComparer.Ordinal.Equals(GetProfileId(profile), value.Id));
        SelectedDevice = Session?.Devices.FirstOrDefault(device => StringComparer.Ordinal.Equals(device.Id, value.Id));
    }

    partial void OnSelectedDeviceChanged(StudioDeviceSnapshot? value)
    {
        if (value is null) return;
        if (!StringComparer.Ordinal.Equals(FaultDeviceId, value.Id)) FaultDeviceId = value.Id;
        SelectedDashboardDevice = DashboardDevices.FirstOrDefault(device => StringComparer.Ordinal.Equals(device.Id, value.Id));
    }

    partial void OnSessionChanged(StudioSessionSnapshot? value)
    {
        if (_trafficSessionId != value?.SessionId)
        {
            _trafficSessionId = value?.SessionId;
            _trafficDisplayClearedThroughSequence = -1;
            _pausedTraffic = [];
            SelectedTrafficRecord = null;
        }
        OnPropertyChanged(nameof(IsRunning));
        if (value is null)
        {
            FaultDeviceId = null;
            HttpTestDeviceId = null;
            HttpEndpoint = string.Empty;
        }
        else if (!value.Devices.Any(device => device.Id == HttpTestDeviceId && device.Endpoint.StartsWith("http://", StringComparison.OrdinalIgnoreCase)))
        {
            StudioDeviceSnapshot? httpDevice = value.Devices.FirstOrDefault(device => device.Endpoint.StartsWith("http://", StringComparison.OrdinalIgnoreCase));
            HttpTestDeviceId = httpDevice?.Id;
            HttpEndpoint = httpDevice?.Endpoint ?? string.Empty;
        }
        if (value is not null)
        {
            string? selectedFaultDevice = value.Devices.Any(device => device.Id == FaultDeviceId)
                ? FaultDeviceId : value.Devices.FirstOrDefault()?.Id;
            FaultDeviceId = selectedFaultDevice;
            SelectedDevice = value.Devices.FirstOrDefault(device => device.Id == selectedFaultDevice);
        }
        RefreshDashboardDevices();
        OnPropertyChanged(nameof(DashboardRunningDeviceCount));
        OnPropertyChanged(nameof(DashboardDeviceCount));
        OnPropertyChanged(nameof(DashboardRuntimeEventCount));
        OnPropertyChanged(nameof(DashboardMessageCount));
        NotifyTrafficChanged();
        OnPropertyChanged(nameof(RuntimeFaultHistory));
        OnPropertyChanged(nameof(ReportJson));
        OnPropertyChanged(nameof(DisplayedReport));
        NotifyReportMetricsChanged();
    }

    partial void OnFaultDeviceIdChanged(string? value)
    {
        if (value is null || Session is null) return;
        StudioDeviceSnapshot? device = Session.Devices.FirstOrDefault(item => item.Id == value);
        if (device is not null && !ReferenceEquals(SelectedDevice, device)) SelectedDevice = device;
    }

    partial void OnHttpTestDeviceIdChanged(string? value)
    {
        HttpEndpoint = Session?.Devices.FirstOrDefault(device => device.Id == value && device.Endpoint.StartsWith("http://", StringComparison.OrdinalIgnoreCase))?.Endpoint ?? string.Empty;
    }

    partial void OnTrafficFilterChanged(string value) => NotifyTrafficChanged();

    partial void OnSelectedTrafficSessionChanged(string value) => NotifyTrafficChanged();
    partial void OnSelectedTrafficDeviceChanged(string value) => NotifyTrafficChanged();
    partial void OnSelectedTrafficDirectionChanged(string value) => NotifyTrafficChanged();
    partial void OnSelectedTrafficMessageTypeChanged(string value) => NotifyTrafficChanged();

    partial void OnSelectedTrafficRecordChanged(StudioTraceSnapshot? value) => OnPropertyChanged(nameof(SelectedTrafficDetailsJson));

    partial void OnTrafficPausedChanged(bool value)
    {
        if (value) _pausedTraffic = Traffic.TakeLast(2_000).ToArray();
        NotifyTrafficChanged();
        OnPropertyChanged(nameof(TrafficPauseLabel));
    }

    private void Profiles_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        RefreshDashboardDevices();
    }

    private void RefreshDashboardDevices()
    {
        StudioDashboardDeviceViewModel[] rows = BuildDashboardDevices().ToArray();
        if (DashboardDevices.SequenceEqual(rows)) return;
        DashboardDevices.Clear();
        foreach (StudioDashboardDeviceViewModel row in rows) DashboardDevices.Add(row);
        OnPropertyChanged(nameof(DashboardDeviceCount));
    }

    private void NotifyReportMetricsChanged()
    {
        OnPropertyChanged(nameof(SelectedReportCases));
        OnPropertyChanged(nameof(VisibleReportCases));
        OnPropertyChanged(nameof(HasVisibleReportCases));
        OnPropertyChanged(nameof(ReportPassSummary));
        OnPropertyChanged(nameof(ReportHasFailures));
        OnPropertyChanged(nameof(ReportFailureSummary));
        OnPropertyChanged(nameof(ReportDurationSummary));
        OnPropertyChanged(nameof(ReportMessageSummary));
        OnPropertyChanged(nameof(ReportTimeline));
        OnPropertyChanged(nameof(HasReportTimeline));
        OnPropertyChanged(nameof(CanOpenLiveTrace));
    }

    private IReadOnlyList<StudioDashboardDeviceViewModel> BuildDashboardDevices()
    {
        Dictionary<string, StudioDeviceSnapshot> activeDevices = Session?.Devices.ToDictionary(device => device.Id, StringComparer.Ordinal)
            ?? new Dictionary<string, StudioDeviceSnapshot>(StringComparer.Ordinal);
        List<StudioDashboardDeviceViewModel> rows = new(Profiles.Count);
        foreach (WorkspaceProfileDocument profile in Profiles)
        {
            string id = GetProfileId(profile);
            string name = Path.GetFileNameWithoutExtension(profile.Reference);
            string transport = "Unknown";
            bool enabled = true;
            try
            {
                using JsonDocument document = JsonDocument.Parse(profile.Json);
                JsonElement root = document.RootElement;
                if (root.TryGetProperty("name", out JsonElement nameElement) && nameElement.ValueKind == JsonValueKind.String)
                    name = nameElement.GetString() ?? name;
                if (root.TryGetProperty("enabled", out JsonElement enabledElement) && enabledElement.ValueKind is JsonValueKind.True or JsonValueKind.False)
                    enabled = enabledElement.GetBoolean();
                if (root.TryGetProperty("transport", out JsonElement transportElement) && transportElement.ValueKind == JsonValueKind.Object &&
                    transportElement.TryGetProperty("plugin", out JsonElement pluginElement) && pluginElement.ValueKind == JsonValueKind.String)
                    transport = FormatTransportName(pluginElement.GetString());
            }
            catch (JsonException) { }

            bool running = activeDevices.TryGetValue(id, out StudioDeviceSnapshot? runtime);
            rows.Add(new StudioDashboardDeviceViewModel(id, runtime?.Name ?? name, transport,
                runtime?.Endpoint ?? "Not allocated", running ? "Running" : enabled ? "Stopped" : "Disabled", running));
        }
        return rows;
    }

    private static string FormatTransportName(string? pluginId)
    {
        if (string.IsNullOrWhiteSpace(pluginId)) return "Unknown";
        string name = pluginId.Split('.', StringSplitOptions.RemoveEmptyEntries).LastOrDefault() ?? pluginId;
        return StringComparer.OrdinalIgnoreCase.Equals(name, "http") ? "HTTP" : char.ToUpperInvariant(name[0]) + name[1..];
    }

    private static bool IsTransportMessageRecord(StudioTraceSnapshot record) =>
        record.Kind.StartsWith("Transport", StringComparison.OrdinalIgnoreCase) ||
        record.Kind.StartsWith("Send", StringComparison.OrdinalIgnoreCase) ||
        record.Kind.Contains("Message", StringComparison.OrdinalIgnoreCase);

    private static string GetProfileId(WorkspaceProfileDocument profile)
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(profile.Json);
            if (document.RootElement.ValueKind == JsonValueKind.Object && document.RootElement.TryGetProperty("id", out JsonElement id) &&
                id.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(id.GetString()))
                return id.GetString()!;
        }
        catch (JsonException) { }
        return profile.Reference;
    }
}
