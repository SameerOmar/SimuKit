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
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SimuKit.Abstractions.Diagnostics;
using SimuKit.Abstractions.Plugins;
using SimuKit.Studio.Core;
using SimuKit.Testing;

namespace SimuKit.Studio.ViewModels;

/// <summary>Owns workspace editing, validation, runtime lifecycle and live simulator controls.</summary>
public partial class WorkspaceViewModel : ObservableObject
{
    private string[] _behaviorStateNames = [];
    private string[] _behaviorVariableNames = [];
    private string[] _ruleTransitionStateOptions = [string.Empty];
    private const int DashboardTrafficRowLimit = 6;
    private readonly WorkspaceStore _store;
    private readonly WorkspaceValidator _validator;
    private readonly IStudioSimulationController _simulation;
    private readonly IStudioDialogs _dialogs;
    private readonly IStudioDispatcher _dispatcher;
    private CancellationTokenSource? _runtimeRefresh;
    private bool _lastSaveSucceeded;

    /// <summary>Whether the most recent workspace save completed successfully.</summary>
    public bool LastSaveSucceeded => _lastSaveSucceeded;
    private bool _syncingProtocolFields;
    private string? _activePacketLayoutName;
    private StudioPacketLayoutViewModel? _activePacketLayout;
    private bool _syncingRules;
    private bool _syncingBehaviorDesigner;
    private bool _syncingProfileMetadata;
    private bool _selectingProfile;
    private bool _savingProfileSnapshot;
    private bool _validationHasRun;
    private bool _syncingSerialSelection;
    private bool _syncingHttpSettings;
    private string? _liveEventProjectionId;
    private string? _lastLiveSimulatorId;
    private readonly Dictionary<string, string> _liveEventParameterValues = new(StringComparer.Ordinal);
    private bool _syncingFaults;
    private readonly StudioProtocolPreviewService? _protocolPreview;
    private readonly IStudioSerialDiagnosticsService? _serialDiagnostics;
    private readonly StudioHttpRequestService? _httpRequests;
    private readonly StudioReportService _reportService;
    private readonly StudioTraceExportService _traceExportService;
    private readonly StudioRulePreviewService? _rulePreview;
    private long _trafficDisplayClearedThroughSequence = -1;
    private Guid? _trafficSessionId;

    /// <summary>Creates the workspace editing and runtime view model.</summary>
    public WorkspaceViewModel(WorkspaceStore store, WorkspaceValidator validator, IStudioSimulationController simulation, IStudioDialogs dialogs,
        IStudioDispatcher dispatcher, StudioProtocolPreviewService? protocolPreview = null, IStudioSerialDiagnosticsService? serialDiagnostics = null,
        StudioHttpRequestService? httpRequests = null, StudioReportService? reportService = null, StudioTraceExportService? traceExportService = null,
        StudioRulePreviewService? rulePreview = null)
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
        _rulePreview = rulePreview;
        Profiles.CollectionChanged += Profiles_CollectionChanged;
        Diagnostics.CollectionChanged += Diagnostics_CollectionChanged;
        ProtocolFields.CollectionChanged += ProtocolFields_CollectionChanged;
        Rules.CollectionChanged += Rules_CollectionChanged;
        FaultDefinitions.CollectionChanged += FaultDefinitions_CollectionChanged;
        BehaviorStates.CollectionChanged += BehaviorDesigner_CollectionChanged;
        BehaviorVariables.CollectionChanged += BehaviorDesigner_CollectionChanged;
        SimulatorEvents.CollectionChanged += BehaviorDesigner_CollectionChanged;
    }

    /// <summary>Current editable workspace and its profile snapshots.</summary>
    [ObservableProperty]
    private WorkspaceDocument? _document;
    /// <summary>Selected profile being edited.</summary>
    [ObservableProperty]
    private WorkspaceProfileDocument? _selectedProfile;
    /// <summary>Editable portable profile name shown in the graphical metadata editor.</summary>
    [ObservableProperty] private string _selectedProfileName = "No profile selected";
    /// <summary>Editable profile description shown in the graphical metadata editor.</summary>
    [ObservableProperty] private string _selectedProfileDescription = string.Empty;
    /// <summary>Editable enabled flag from the selected profile's canonical JSON.</summary>
    [ObservableProperty] private bool _selectedProfileEnabled = true;
    /// <summary>Current workspace JSON document text.</summary>
    [ObservableProperty]
    private string _workspaceJson = string.Empty;
    /// <summary>Current selected profile JSON document text.</summary>
    [ObservableProperty]
    private string _profileJson = string.Empty;
    /// <summary>Explains whether workspace validation has run and whether its results match current edits.</summary>
    [ObservableProperty] private string _validationStatus = "Workspace has not been validated.";
    /// <summary>Whether the advanced JSON editor is showing the workspace document instead of a simulator profile.</summary>
    [ObservableProperty] private bool _isWorkspaceJsonEditorSelected;
    /// <summary>File name currently displayed above the advanced JSON editor.</summary>
    public string ActiveJsonFileName => IsWorkspaceJsonEditorSelected
        ? (Document is null ? "No workspace selected" : Path.GetFileName(Document.FullPath))
        : SelectedProfile?.Reference ?? "Select a simulator profile";
    /// <summary>Workspace file name shown in the Profiles inventory.</summary>
    public string WorkspaceFileName => Document is null ? "No workspace open" : Path.GetFileName(Document.FullPath);
    /// <summary>JSON text currently displayed by the advanced editor.</summary>
    public string ActiveJsonEditorText
    {
        get => IsWorkspaceJsonEditorSelected ? WorkspaceJson : ProfileJson;
        set
        {
            if (IsWorkspaceJsonEditorSelected) WorkspaceJson = value;
            else ProfileJson = value;
        }
    }
    /// <summary>Ordered packet fields for the graphical protocol designer.</summary>
    public ObservableCollection<StudioProtocolFieldViewModel> ProtocolFields { get; } = [];
    /// <summary>Graphical named request/response packet layouts.</summary>
    public ObservableCollection<StudioPacketLayoutViewModel> PacketLayouts { get; } = [];
    /// <summary>Selected packet layout whose fields are shown in the packet designer.</summary>
    [ObservableProperty] private StudioPacketLayoutViewModel? _selectedPacketLayout;
    /// <summary>Whether this profile uses named packet layouts.</summary>
    public bool IsNamedPacketLayoutMode => PacketLayouts.Count > 0;
    /// <summary>Whether the packet checksum editor applies to the current single-layout settings.</summary>
    public bool IsSinglePacketLayoutMode => IsPacketProtocolSelected && !IsNamedPacketLayoutMode;
    /// <summary>Ordered control and delegated data definitions for graphical composite framing.</summary>
    public ObservableCollection<StudioCompositeFrameDefinitionViewModel> CompositeFrameDefinitions { get; } = [];
    /// <summary>Selected composite framing definition being edited.</summary>
    [ObservableProperty] private StudioCompositeFrameDefinitionViewModel? _selectedCompositeFrameDefinition;
    /// <summary>Frame definition chosen for outbound data.</summary>
    [ObservableProperty] private string _compositeOutboundFrame = "data";
    /// <summary>Maximum buffered composite stream size.</summary>
    [ObservableProperty] private int _compositeMaximumFrameSize = 1024 * 1024;
    /// <summary>Offset-ordered packet fields and checksum ranges shown in the graphical packet strip.</summary>
    public ObservableCollection<StudioProtocolSegmentViewModel> ProtocolSegments { get; } = [];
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
    /// <summary>RTS line policy values; Auto leaves control to the transport handshake.</summary>
    public IReadOnlyList<string> SerialRtsModes { get; } = ["Auto", "Enabled", "Disabled"];
    /// <summary>Whether the selected profile currently uses the serial transport.</summary>
    public bool IsSerialProfile
    {
        get
        {
            try
            {
                using JsonDocument profile = JsonDocument.Parse(ProfileJson);
                return profile.RootElement.TryGetProperty("transport", out JsonElement transport) &&
                    transport.TryGetProperty("plugin", out JsonElement plugin) &&
                    StringComparer.Ordinal.Equals(plugin.GetString(), "transport.serial");
            }
            catch (JsonException) { return false; }
        }
    }
    /// <summary>Whether serial controls should explain that another profile must be selected.</summary>
    public bool IsNotSerialProfile => !IsSerialProfile;
    /// <summary>Whether the selected profile currently uses the HTTP transport.</summary>
    public bool IsHttpProfile
    {
        get
        {
            try
            {
                using JsonDocument profile = JsonDocument.Parse(ProfileJson);
                return profile.RootElement.TryGetProperty("transport", out JsonElement transport) &&
                    transport.TryGetProperty("plugin", out JsonElement plugin) &&
                    StringComparer.Ordinal.Equals(plugin.GetString(), "transport.http");
            }
            catch (JsonException) { return false; }
        }
    }
    /// <summary>Whether the current profile cannot edit HTTP endpoint settings.</summary>
    public bool IsNotHttpProfile => !IsHttpProfile;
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
    /// <summary>Serial read timeout in milliseconds; zero means no timeout.</summary>
    [ObservableProperty] private int _serialReadTimeoutMilliseconds;
    /// <summary>Serial write timeout in milliseconds; zero means no timeout.</summary>
    [ObservableProperty] private int _serialWriteTimeoutMilliseconds;
    /// <summary>Whether the serial transport should assert the DTR control line.</summary>
    [ObservableProperty] private bool _serialDtrEnabled;
    /// <summary>RTS control-line policy; Auto leaves it unset for transport or handshake control.</summary>
    [ObservableProperty] private string _serialRtsMode = "Auto";
    /// <summary>Serial receive buffer size in bytes.</summary>
    [ObservableProperty] private int _serialReadBufferSize = 4096;
    /// <summary>Maximum serial write size in bytes.</summary>
    [ObservableProperty] private int _serialMaximumWriteBytes = 1024 * 1024;
    /// <summary>Capacity of the serial transport's bounded write queue.</summary>
    [ObservableProperty] private int _serialQueueCapacity = 64;
    /// <summary>Result of the latest physical serial endpoint operation.</summary>
    [ObservableProperty] private string _serialDiagnosticsStatus = "Refresh to enumerate physical serial ports.";
    /// <summary>HTTP test simulator selected from the active simulation session.</summary>
    [ObservableProperty] private string? _httpTestSimulatorId;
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
    /// <summary>Effective HTTP URL or the dynamic-port allocation preview.</summary>
    public string HttpEffectiveEndpointPreview => !string.IsNullOrWhiteSpace(HttpEndpoint)
        ? HttpEndpoint
        : HttpBindPort == 0 ? $"http://{HttpBindHost}:<assigned on start>/" : $"http://{HttpBindHost}:{HttpBindPort}/";
    /// <summary>Profile endpoint setting validation and synchronization status.</summary>
    [ObservableProperty] private string _httpEndpointSettingsStatus = "HTTP transport binds to loopback; port zero selects an available port.";
    /// <summary>HTTP methods available to the request preview.</summary>
    public IReadOnlyList<string> HttpRequestMethods { get; } = ["GET", "POST", "PUT", "PATCH", "DELETE", "HEAD", "OPTIONS"];
    /// <summary>Generic HTTP body matcher operations implemented by the behavior plugin.</summary>
    public IReadOnlyList<string> HttpBodyMatchOperations { get; } = ["equals", "notEquals", "greaterThan", "lessThan"];
    /// <summary>Whether graphical HTTP request match conditions are expanded.</summary>
    [ObservableProperty] private bool _httpMatchEditorExpanded;
    /// <summary>Whether graphical HTTP response header rows are expanded.</summary>
    [ObservableProperty] private bool _httpResponseHeadersExpanded;
    /// <summary>Built-in response representations supported by the graphical rule editor.</summary>
    public IReadOnlyList<string> RuleResponseFormats { get; } = ["json", "binary"];
    /// <summary>Binary response encodings supported by the generic behavior engine.</summary>
    public IReadOnlyList<string> RuleResponseEncodings { get; } = ["hex", "ascii"];
    /// <summary>Ordered generic behavior rules in the selected profile.</summary>
    public ObservableCollection<StudioRuleViewModel> Rules { get; } = [];
    /// <summary>Matcher kinds supported by the composed generic behavior engine.</summary>
    public IReadOnlyList<string> RuleMatcherTypes { get; } = ["http", "hex", "ascii"];
    /// <summary>Graphically editable persistent fault definitions in the selected profile.</summary>
    public ObservableCollection<StudioFaultDefinitionViewModel> FaultDefinitions { get; } = [];
    /// <summary>Fault strategies registered by the application plugin registry.</summary>
    public IReadOnlyList<ExtensionDescriptor> AvailableFaultStrategies => _protocolPreview?.FaultStrategies ?? [];
    /// <summary>Graphical state nodes; diagram coordinates are view-only metadata.</summary>
    public ObservableCollection<StudioBehaviorStateViewModel> BehaviorStates { get; } = [];
    /// <summary>Deterministic seed used by the registered generic behavior's seeded expressions.</summary>
    [ObservableProperty] private string _behaviorRandomSeed = "15111065706836454659";
    /// <summary>Declared state names for rule condition selectors.</summary>
    public IReadOnlyList<string> BehaviorStateNames => _behaviorStateNames;
    /// <summary>Optional rule transition targets: empty means no state transition.</summary>
    public IReadOnlyList<string> RuleTransitionStateOptions => _ruleTransitionStateOptions;
    /// <summary>Typed behavior variable definitions and initial values.</summary>
    public ObservableCollection<StudioBehaviorVariableViewModel> BehaviorVariables { get; } = [];
    /// <summary>Declared variable names for rule condition selectors.</summary>
    public IReadOnlyList<string> BehaviorVariableNames => _behaviorVariableNames;
    /// <summary>Graphically editable behavior events.</summary>
    public ObservableCollection<StudioSimulatorEventViewModel> SimulatorEvents { get; } = [];
    /// <summary>Typed scalar input editors for the selected runtime event.</summary>
    [ObservableProperty] private ObservableCollection<StudioLiveEventParameterViewModel> _liveEventParameters = [];
    /// <summary>Transitions derived from state-guarded rules and event setState actions.</summary>
    public ObservableCollection<StudioBehaviorTransitionViewModel> StateTransitions { get; } = [];
    /// <summary>Currently selected state graph node.</summary>
    [ObservableProperty] private StudioBehaviorStateViewModel? _selectedBehaviorState;
    /// <summary>Currently selected graphical transition row.</summary>
    [ObservableProperty] private StudioBehaviorTransitionViewModel? _selectedStateTransition;
    /// <summary>Currently selected behavior variable.</summary>
    [ObservableProperty] private StudioBehaviorVariableViewModel? _selectedBehaviorVariable;
    /// <summary>Currently selected behavior event.</summary>
    [ObservableProperty] private StudioSimulatorEventViewModel? _selectedSimulatorEvent;
    /// <summary>Initial runtime state declared by the behavior profile.</summary>
    [ObservableProperty] private string _initialBehaviorState = string.Empty;
    /// <summary>State/event model validation and synchronization feedback.</summary>
    [ObservableProperty] private string _behaviorDesignerStatus = "Select a profile to edit states, variables, and events.";
    /// <summary>Currently selected graphical behavior rule.</summary>
    [ObservableProperty] private StudioRuleViewModel? _selectedRule;
    /// <summary>Whether a graphical behavior rule is selected for editing.</summary>
    public bool HasSelectedRule => SelectedRule is not null;
    /// <summary>Status for graphical rule editing and JSON synchronization.</summary>
    [ObservableProperty] private string _ruleDesignerStatus = "Select a profile to edit its rules.";
    /// <summary>Whether a profile-level response is configured for messages unmatched by rules.</summary>
    [ObservableProperty] private bool _hasDefaultResponse;
    /// <summary>Representation of the profile-level unmatched response.</summary>
    [ObservableProperty] private string _defaultResponseFormat = "json";
    /// <summary>Whether the profile-level response uses a JSON body.</summary>
    public bool IsDefaultResponseJson => DefaultResponseFormat == "json";
    /// <summary>Whether the profile-level response uses a binary value.</summary>
    public bool IsDefaultResponseBinary => DefaultResponseFormat == "binary";
    /// <summary>HTTP status code returned by a JSON default response.</summary>
    [ObservableProperty] private int _defaultResponseStatusCode = 200;
    /// <summary>Content type returned by a JSON default response.</summary>
    [ObservableProperty] private string _defaultResponseContentType = "application/json";
    /// <summary>Body text or JSON value for a default response.</summary>
    [ObservableProperty] private string _defaultResponseBody = "{}";
    /// <summary>Whether the default response body editor contains a JSON value.</summary>
    [ObservableProperty] private bool _defaultResponseBodyIsJson = true;
    /// <summary>Whether the default JSON response body parses successfully.</summary>
    public bool IsDefaultResponseBodyValid => !DefaultResponseBodyIsJson || IsJsonValue(DefaultResponseBody);
    /// <summary>Whether the current default response body contains invalid JSON.</summary>
    public bool HasInvalidDefaultResponseBody => !IsDefaultResponseBodyValid;
    /// <summary>Encoding used by a binary default response.</summary>
    [ObservableProperty] private string _defaultResponseEncoding = "ascii";
    /// <summary>Binary value or template returned when no rule matches.</summary>
    [ObservableProperty] private string _defaultResponseValue = string.Empty;
    /// <summary>Delay applied to a default response.</summary>
    [ObservableProperty] private int _defaultResponseDelayMs;
    /// <summary>Whether a binary default response uses the configured framing adapter.</summary>
    [ObservableProperty] private bool _defaultResponseApplyFraming = true;
    /// <summary>Sample HTTP method used by the isolated rule preview.</summary>
    [ObservableProperty] private string _rulePreviewMethod = "GET";
    /// <summary>Sample request path used by the isolated rule preview.</summary>
    [ObservableProperty] private string _rulePreviewPath = "/";
    /// <summary>Sample JSON request body used by the isolated rule preview.</summary>
    [ObservableProperty] private string _rulePreviewPayloadJson = "{}";
    /// <summary>Optional raw frame bytes for HEX and ASCII matchers.</summary>
    [ObservableProperty] private string _rulePreviewRawFrameHex = string.Empty;
    /// <summary>Sample request headers represented as a JSON object.</summary>
    [ObservableProperty] private string _rulePreviewHeadersJson = "{}";
    /// <summary>Sample query values represented as a JSON object.</summary>
    [ObservableProperty] private string _rulePreviewQueryJson = "{}";
    /// <summary>Sample request content type.</summary>
    [ObservableProperty] private string _rulePreviewContentType = "application/json";
    /// <summary>Behavior state supplied to isolated rule conditions.</summary>
    [ObservableProperty] private string _rulePreviewState = string.Empty;
    /// <summary>Result of the most recent isolated rule evaluation.</summary>
    [ObservableProperty] private string _rulePreviewStatus = "Preview evaluates the registered behavior adapter without sending transport traffic.";
    /// <summary>Currently selected graphical protocol field.</summary>
    [ObservableProperty]
    private StudioProtocolFieldViewModel? _selectedProtocolField;
    /// <summary>Packet field names available as graphical dependency references.</summary>
    public ObservableCollection<string> AvailableProtocolFieldNames { get; } = [];
    /// <summary>Protocol adapter identifier currently selected in the canonical profile.</summary>
    [ObservableProperty]
    private string _protocolAdapterId = string.Empty;
    /// <summary>Checksum algorithms supported by the registered configurable packet codec schema.</summary>
    public IReadOnlyList<string> ProtocolChecksumAlgorithms { get; } = ["None", "sum8", "xor8", "crc16-modbus", "crc32-iso", "crc"];
    /// <summary>Byte-order values supported by packet fields and checksums.</summary>
    public IReadOnlyList<string> ProtocolByteOrders { get; } = ["bigEndian", "littleEndian"];
    /// <summary>Checksum offset placement modes supported by protocol.packet.</summary>
    public IReadOnlyList<string> ProtocolChecksumOffsetModes { get; } = ["absolute", "endRelative"];
    /// <summary>Custom CRC widths supported by the packet settings schema.</summary>
    public IReadOnlyList<int> ProtocolChecksumWidths { get; } = [8, 16, 32];
    /// <summary>Selected packet checksum algorithm, or None when no checksum field is configured.</summary>
    [ObservableProperty] private string _protocolChecksumAlgorithm = "None";
    /// <summary>Byte offset where the checksum is stored in the packet.</summary>
    [ObservableProperty] private int _protocolChecksumOffset;
    /// <summary>Whether the checksum offset is absolute or measured backward from packet end.</summary>
    [ObservableProperty] private string _protocolChecksumOffsetMode = "absolute";
    /// <summary>Byte order used to write a multi-byte checksum.</summary>
    [ObservableProperty] private string _protocolChecksumByteOrder = "littleEndian";
    /// <summary>Custom CRC width in bits; supported values are 8, 16, and 32.</summary>
    [ObservableProperty] private int _protocolChecksumWidth = 16;
    /// <summary>Custom CRC polynomial.</summary>
    [ObservableProperty] private uint _protocolChecksumPolynomial = 0xA001;
    /// <summary>Custom CRC initial register value.</summary>
    [ObservableProperty] private uint _protocolChecksumInitialValue = 0xFFFF;
    /// <summary>Whether the custom CRC reflects input bytes.</summary>
    [ObservableProperty] private bool _protocolChecksumReflectInput = true;
    /// <summary>Whether the custom CRC reflects the output value.</summary>
    [ObservableProperty] private bool _protocolChecksumReflectOutput = true;
    /// <summary>Custom CRC output XOR value.</summary>
    [ObservableProperty] private uint _protocolChecksumXorOut;
    /// <summary>First packet byte included in checksum coverage.</summary>
    [ObservableProperty] private int _protocolChecksumCoverageStart;
    /// <summary>Whether checksum coverage extends to the end of the packet.</summary>
    [ObservableProperty] private bool _protocolChecksumCoverageToEnd = true;
    /// <summary>Explicit checksum coverage byte count when coverage-to-end is disabled.</summary>
    [ObservableProperty] private int _protocolChecksumCoverageLength = 1;
    private int _configuredProtocolPacketLength;
    /// <summary>Encoded packet size implied by the current field and checksum offsets.</summary>
    public int ProtocolPacketLength
    {
        get
        {
            int estimatedPacketLength = EstimateProtocolPacketLength();
            Dictionary<string, int> resolved = ResolveProtocolFieldOffsets(estimatedPacketLength);
            long fieldEnd = ProtocolFields.Select(packetField => (long)resolved.GetValueOrDefault(packetField.NameValue) + packetField.EncodedLength).DefaultIfEmpty(0).Max();
            int checksumWidth = GetProtocolChecksumWidth(ProtocolChecksumAlgorithm, ProtocolChecksumWidth);
            long checksumEnd = !HasProtocolChecksum ? 0 : ProtocolChecksumOffsetMode == "endRelative"
                ? estimatedPacketLength
                : (long)ProtocolChecksumOffset + checksumWidth;
            return (int)Math.Clamp(Math.Max(Math.Max(fieldEnd, checksumEnd), estimatedPacketLength), 0, int.MaxValue);
        }
    }
    /// <summary>Whether the selected framing adapter uses the registered delimiter settings schema.</summary>
    public bool IsDelimiterFramingSelected => StringComparer.Ordinal.Equals(FramingAdapterId, "framing.delimiter");
    /// <summary>Whether the selected framing adapter uses length-prefix settings.</summary>
    public bool IsLengthPrefixFramingSelected => StringComparer.Ordinal.Equals(FramingAdapterId, "framing.length-prefix");
    /// <summary>Whether the selected framing adapter uses time-gap settings.</summary>
    public bool IsTimeGapFramingSelected => StringComparer.Ordinal.Equals(FramingAdapterId, "framing.time-gap");
    /// <summary>Whether the selected framing adapter uses fixed-length settings.</summary>
    public bool IsFixedLengthFramingSelected => StringComparer.Ordinal.Equals(FramingAdapterId, "framing.fixed");
    /// <summary>Whether the selected framing adapter uses escaped-delimiter settings.</summary>
    public bool IsEscapedDelimiterFramingSelected => StringComparer.Ordinal.Equals(FramingAdapterId, "framing.escaped-delimiter");
    /// <summary>Whether the selected framing adapter is the composite stream adapter.</summary>
    public bool IsCompositeFramingSelected => StringComparer.Ordinal.Equals(FramingAdapterId, "framing.composite");
    /// <summary>Hexadecimal start marker for delimiter framing.</summary>
    [ObservableProperty] private string _framingStartBytes = "02";
    /// <summary>Hexadecimal end marker for delimiter framing.</summary>
    [ObservableProperty] private string _framingEndBytes = "03";
    /// <summary>Maximum allowed delimiter-framed message size.</summary>
    [ObservableProperty] private int _framingMaximumFrameSize = 1024;
    /// <summary>Offset of the encoded length prefix.</summary>
    [ObservableProperty] private int _framingLengthFieldOffset;
    /// <summary>Allowed encoded length-prefix widths.</summary>
    public IReadOnlyList<int> FramingLengthFieldWidths { get; } = [1, 2, 4];
    /// <summary>Width of the encoded length prefix.</summary>
    [ObservableProperty] private int _framingLengthFieldWidth = 2;
    /// <summary>Byte order of the encoded length prefix.</summary>
    [ObservableProperty] private string _framingLengthByteOrder = "bigEndian";
    /// <summary>Whether the encoded length includes the prefix bytes.</summary>
    [ObservableProperty] private bool _framingLengthIncludesPrefix;
    /// <summary>Maximum accepted length-prefixed frame size.</summary>
    [ObservableProperty] private int _framingLengthMaximumFrameSize = 1024 * 1024;
    /// <summary>Allowed inter-byte silence for completing a time-gap frame in milliseconds.</summary>
    [ObservableProperty] private int _framingGapMilliseconds = 20;
    /// <summary>Maximum accepted time-gap frame size.</summary>
    [ObservableProperty] private int _framingTimeGapMaximumFrameSize = 1024 * 1024;
    /// <summary>Exact byte length of each fixed frame.</summary>
    [ObservableProperty] private int _framingFixedLength = 8;
    /// <summary>Start byte for escaped-delimiter framing.</summary>
    [ObservableProperty] private string _framingEscapedStartByte = "02";
    /// <summary>End byte for escaped-delimiter framing.</summary>
    [ObservableProperty] private string _framingEscapedEndByte = "03";
    /// <summary>Escape byte for escaped-delimiter framing.</summary>
    [ObservableProperty] private string _framingEscapeByte = "10";
    /// <summary>XOR value applied to escaped reserved bytes.</summary>
    [ObservableProperty] private int _framingEscapeXor = 32;
    /// <summary>Maximum escaped frame size.</summary>
    [ObservableProperty] private int _framingEscapedMaximumFrameSize = 1024;
    /// <summary>Whether the selected packet codec exposes checksum settings.</summary>
    public bool HasProtocolChecksum => !StringComparer.Ordinal.Equals(ProtocolChecksumAlgorithm, "None");
    /// <summary>Whether custom CRC parameters should be shown.</summary>
    public bool IsCustomProtocolChecksum => StringComparer.Ordinal.Equals(ProtocolChecksumAlgorithm, "crc");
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
    /// <summary>Registered protocol adapter IDs usable in the protocol selector.</summary>
    public IReadOnlyList<string> AvailableProtocolAdapterIds => AvailableProtocolAdapters.Select(adapter => adapter.Id).ToArray();
    /// <summary>Registered framing adapter IDs usable in the framing selector.</summary>
    public IReadOnlyList<string> AvailableFramingAdapterIds => AvailableFramingAdapters.Select(adapter => adapter.Id).ToArray();
    /// <summary>Registered child framers that can be selected inside a composite without recursion.</summary>
    public IReadOnlyList<string> AvailableCompositeChildAdapterIds => AvailableFramingAdapterIds.Where(static id => !StringComparer.Ordinal.Equals(id, "framing.composite")).ToArray();
    /// <summary>Whether the selected codec supports the graphical packet-field model.</summary>
    public bool IsPacketProtocolSelected => StringComparer.Ordinal.Equals(ProtocolAdapterId, "protocol.packet");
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
    /// <summary>Current runtime simulator selected for controls.</summary>
    [ObservableProperty]
    private StudioSimulatorSnapshot? _selectedSimulator;
    /// <summary>Stable selected simulator key used by selectors while runtime snapshots are replaced.</summary>
    [ObservableProperty] private string? _selectedLiveSimulatorId;
    /// <summary>Stable selector items whose identity does not change with runtime snapshot records.</summary>
    public ObservableCollection<StudioRuntimeSimulatorOption> RuntimeSimulatorOptions { get; } = [];
    /// <summary>Selected stable runtime simulator selector item.</summary>
    [ObservableProperty] private StudioRuntimeSimulatorOption? _selectedLiveSimulatorOption;
    /// <summary>Simulator identifier selected by the Fault Injection simulator chooser.</summary>
    [ObservableProperty]
    private string? _faultSimulatorId;
    /// <summary>Current profile/runtime row selected in the Dashboard inventory.</summary>
    [ObservableProperty]
    private StudioDashboardSimulatorViewModel? _selectedDashboardSimulator;
    /// <summary>Profile-declared fault selected for the Dashboard's session-scoped activate/clear controls.</summary>
    [ObservableProperty]
    private StudioFaultDefinitionViewModel? _selectedDashboardFaultDefinition;
    /// <summary>Event JSON parameters, validated as an object before dispatch.</summary>
    [ObservableProperty]
    private string _eventParametersJson = "{}";
    /// <summary>Variable name for the live value editor.</summary>
    [ObservableProperty]
    private string _variableName = string.Empty;
    /// <summary>JSON value for the live variable editor.</summary>
    [ObservableProperty]
    private string _variableValueJson = "null";
    /// <summary>Selected event from the active simulator profile.</summary>
    [ObservableProperty]
    private string? _selectedEventId;
    /// <summary>Traffic monitor filter text matched against simulator, kind and diagnostic fields.</summary>
    [ObservableProperty]
    private string _trafficFilter = string.Empty;
    /// <summary>Pauses updates to the traffic panel while runtime tracing continues bounded in the engine.</summary>
    [ObservableProperty]
    private bool _trafficPaused;
    /// <summary>Selected trace session, limited to the current runtime session.</summary>
    [ObservableProperty]
    private string _selectedTrafficSession = "All sessions";
    /// <summary>Selected simulator filter for trace rows.</summary>
    [ObservableProperty]
    private string _selectedTrafficSimulator = "All simulators";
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
    /// <summary>Simulator selector values from the active session.</summary>
    public IReadOnlyList<string> TrafficSimulatorOptions => ["All simulators", .. (Session?.Simulators.Select(simulator => simulator.Id) ?? [])];
    /// <summary>Trace kind selector values from the active session.</summary>
    public IReadOnlyList<string> TrafficMessageTypeOptions => ["All types", .. (Session?.Trace.Select(record => record.Kind).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal) ?? Enumerable.Empty<string>())];
    /// <summary>Whether the trace grid should follow new rows.</summary>
    [ObservableProperty] private bool _trafficAutoScroll = true;
    [ObservableProperty] private bool _isSimulatorLifecycleBusy;
    /// <summary>Maximum communication history records surfaced in the Studio trace view.</summary>
    [ObservableProperty] private int _trafficHistoryLimit = 2_000;
    /// <summary>Whether clearing retained simulator trace history requires confirmation.</summary>
    public bool ConfirmDestructiveActions { get; set; } = true;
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
            if (!StringComparer.Ordinal.Equals(SelectedTrafficSimulator, "All simulators"))
                rows = rows.Where(record => StringComparer.Ordinal.Equals(record.SimulatorId, SelectedTrafficSimulator));
            if (!StringComparer.Ordinal.Equals(SelectedTrafficDirection, "All directions"))
                rows = rows.Where(record => StringComparer.Ordinal.Equals(record.Direction, SelectedTrafficDirection));
            if (!StringComparer.Ordinal.Equals(SelectedTrafficMessageType, "All types"))
                rows = rows.Where(record => StringComparer.Ordinal.Equals(record.Kind, SelectedTrafficMessageType));
            if (!string.IsNullOrWhiteSpace(TrafficFilter))
                rows = rows.Where(record =>
                    record.Sequence.ToString(CultureInfo.InvariantCulture).Contains(TrafficFilter, StringComparison.OrdinalIgnoreCase) ||
                    (record.SimulatorId?.Contains(TrafficFilter, StringComparison.OrdinalIgnoreCase) ?? false) ||
                    record.Kind.Contains(TrafficFilter, StringComparison.OrdinalIgnoreCase) ||
                    (record.CorrelationId?.Contains(TrafficFilter, StringComparison.OrdinalIgnoreCase) ?? false) ||
                    (record.DiagnosticCode?.Contains(TrafficFilter, StringComparison.OrdinalIgnoreCase) ?? false));
            return rows.TakeLast(TrafficHistoryLimit).ToArray();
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
            SelectedTrafficRecord.SimulatorId,
            SelectedTrafficRecord.Direction,
            SelectedTrafficRecord.Kind,
            SelectedTrafficRecord.CorrelationId,
            SelectedTrafficRecord.PayloadLength,
            SelectedTrafficRecord.DiagnosticCode,
            payloadMode = "metadata-only"
        }, new JsonSerializerOptions { WriteIndented = true });
    /// <summary>Number of records in the current filtered view.</summary>
    public int VisibleTrafficCount => VisibleTraffic.Count;
    /// <summary>Whether the current filter displays any trace records.</summary>
    public bool HasVisibleTraffic => VisibleTrafficCount > 0;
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
    /// <summary>Whether the current session has retained any fault-related diagnostics.</summary>
    public bool HasRuntimeFaultHistory => RuntimeFaultHistory.Count > 0;
    /// <summary>Number of currently active runtime fault instances on the selected simulator.</summary>
    public int ActiveRuntimeFaultCount => SelectedSimulator?.Faults.Count(fault => fault.Enabled) ?? 0;
    /// <summary>Whether the selected profile fault is declared and currently inactive in the selected runtime simulator.</summary>
    public bool CanActivateSelectedDashboardFault => IsRunning && SelectedDashboardFaultDefinition is { } fault &&
        SelectedSimulator?.Faults.Any(runtimeFault => StringComparer.Ordinal.Equals(runtimeFault.Id, fault.Id) && !runtimeFault.Enabled) == true;
    /// <summary>Whether the selected profile fault is active in the selected runtime simulator.</summary>
    public bool CanClearSelectedDashboardFault => IsRunning && SelectedDashboardFaultDefinition is { } fault &&
        SelectedSimulator?.Faults.Any(runtimeFault => StringComparer.Ordinal.Equals(runtimeFault.Id, fault.Id) && runtimeFault.Enabled) == true;
    /// <summary>Whether a saved fault definition is selected for Dashboard configuration.</summary>
    public bool HasSelectedDashboardFaultDefinition => SelectedDashboardFaultDefinition is not null;
    /// <summary>State label from the selected live simulator, falling back to the configured inventory row.</summary>
    public string DashboardSimulatorStateLabel => SelectedSimulator?.State ?? SelectedDashboardSimulator?.State ?? "No simulator selected";
    /// <summary>Latest selected-simulator runtime activity or a clear no-session message.</summary>
    public string DashboardStateActivityLabel => SelectedSimulator is null ? "No active session" : SelectedRuntimeLastActivity;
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
    /// <summary>Profile and runtime rows for the dashboard's simulator inventory.</summary>
    public ObservableCollection<StudioDashboardSimulatorViewModel> DashboardSimulators { get; } = [];
    /// <summary>Number of simulators represented by the active runtime snapshot.</summary>
    public int DashboardRunningSimulatorCount => Session?.Simulators.Count(simulator => simulator.IsRunning) ?? 0;
    /// <summary>Total configured simulators in the workspace.</summary>
    public int DashboardSimulatorCount => DashboardSimulators.Count;
    /// <summary>Number of configured serial simulator profiles in the workspace.</summary>
    public int DashboardSerialSimulatorCount => DashboardSimulators.Count(simulator => StringComparer.Ordinal.Equals(simulator.Transport, "Serial"));
    /// <summary>Number of configured HTTP simulator profiles in the workspace.</summary>
    public int DashboardHttpSimulatorCount => DashboardSimulators.Count(simulator => StringComparer.Ordinal.Equals(simulator.Transport, "HTTP"));
    /// <summary>Whether a profile row is selected in a simulator inventory.</summary>
    public bool HasSelectedDashboardSimulator => SelectedDashboardSimulator is not null;
    /// <summary>Whether the selected profile currently has a matching active runtime simulator.</summary>
    public bool HasSelectedRuntimeSimulator => SelectedDashboardSimulator is { IsRunning: true } &&
        StringComparer.Ordinal.Equals(SelectedDashboardSimulator.Id, SelectedSimulator?.Id);
    /// <summary>Whether the selected enabled simulator can be started independently.</summary>
    public bool CanStartSelectedSimulator => !IsSimulatorLifecycleBusy && SelectedDashboardSimulator is { IsEnabled: true, IsRunning: false } selected &&
        (Session is null || Session.Simulators.Any(simulator => StringComparer.Ordinal.Equals(simulator.Id, selected.Id)));
    /// <summary>Whether the selected simulator can be stopped independently.</summary>
    public bool CanStopSelectedSimulator => !IsSimulatorLifecycleBusy && Session is not null && SelectedDashboardSimulator is { IsRunning: true };
    /// <summary>Whether a configured simulator row can start or stop its runtime independently.</summary>
    public bool CanToggleSimulator(StudioDashboardSimulatorViewModel? simulator) => !IsSimulatorLifecycleBusy && simulator is not null &&
        (simulator.IsRunning || (simulator.IsEnabled && (Session is null || Session.Simulators.Any(runtime => StringComparer.Ordinal.Equals(runtime.Id, simulator.Id)))));
    /// <summary>Variables from the selected active simulator snapshot, sorted by name.</summary>
    public IReadOnlyList<KeyValuePair<string, JsonElement>> SelectedRuntimeVariables => SelectedSimulator?.Variables
        .OrderBy(pair => pair.Key, StringComparer.Ordinal).ToArray() ?? [];
    /// <summary>Friendly selected runtime activity summary without packet payloads.</summary>
    public string SelectedRuntimeLastActivity => LiveRecentEvents.FirstOrDefault()?.Kind ?? "No runtime activity";
    /// <summary>Current session status for the Simulators inspector.</summary>
    public string SimulatorManagerSessionLabel => Session is null ? "No active session" : $"Session {Session.SessionId:D} · {Session.Simulators.Count(simulator => simulator.IsRunning)} of {Session.Simulators.Length} simulator(s) running";
    /// <summary>Non-transport runtime records retained in the current bounded trace snapshot.</summary>
    public int DashboardRuntimeEventCount => Session?.Trace.Count(record => !IsTransportMessageRecord(record)) ?? 0;
    /// <summary>Transport message records retained in the current bounded trace snapshot.</summary>
    public int DashboardMessageCount => Session?.Trace.Count(IsTransportMessageRecord) ?? 0;
    /// <summary>Most recent dashboard traffic rows, bounded independently of the full Logs &amp; Traces view.</summary>
    public IReadOnlyList<StudioTraceSnapshot> DashboardTrafficRows => VisibleTraffic.TakeLast(DashboardTrafficRowLimit).ToArray();
    /// <summary>Whether a runtime session is ready.</summary>
    public bool IsRunning => Session is not null;
    /// <summary>Whether a workspace document is currently open.</summary>
    public bool HasWorkspace => Document is not null;
    /// <summary>Whether an external profile can be imported into the current stopped workspace.</summary>
    public bool CanImportSimulatorProfile => Document is not null && Session is null && !IsSimulatorLifecycleBusy;
    /// <summary>Whether the selected profile can be cloned into the current stopped workspace.</summary>
    public bool CanCloneProfile => Document is not null && SelectedProfile is not null && Session is null && !IsSimulatorLifecycleBusy;
    /// <summary>Whether a simulator profile is selected.</summary>
    public bool HasSelectedProfile => SelectedProfile is not null;
    /// <summary>Whether workspace validation currently has no diagnostics.</summary>
    public bool HasNoDiagnostics => Diagnostics.Count == 0;
    /// <summary>Workspace display name read from the portable workspace JSON.</summary>
    public string WorkspaceDisplayName => ReadJsonString(WorkspaceJson, "name") ?? (Document is null ? "No workspace" : Path.GetFileNameWithoutExtension(Document.FullPath));
    /// <summary>Selected profile schema version.</summary>
    public string SelectedProfileSchemaVersion => ReadJsonString(ProfileJson, "schemaVersion") ?? "—";
    /// <summary>Selected profile transport category shown in the profile inventory.</summary>
    public string SelectedProfileType
    {
        get
        {
            try
            {
                using JsonDocument profile = JsonDocument.Parse(ProfileJson);
                string? plugin = profile.RootElement.TryGetProperty("transport", out JsonElement transport) &&
                    transport.TryGetProperty("plugin", out JsonElement pluginElement) ? pluginElement.GetString() : null;
                return plugin switch { "transport.serial" => "Serial", "transport.http" => "HTTP", null => "Unknown", _ => "Other" };
            }
            catch (JsonException) { return "Invalid JSON"; }
        }
    }
    /// <summary>Selected profile enabled state, when declared in its canonical JSON.</summary>
    public string SelectedProfileEnabledLabel
    {
        get
        {
            try
            {
                using JsonDocument profile = JsonDocument.Parse(ProfileJson);
                return profile.RootElement.TryGetProperty("enabled", out JsonElement enabled) &&
                    enabled.ValueKind is JsonValueKind.True or JsonValueKind.False ? (enabled.GetBoolean() ? "Enabled" : "Disabled") : "Not specified";
            }
            catch (JsonException) { return "Unavailable"; }
        }
    }
    /// <summary>Whether no runtime session is active.</summary>
    public bool IsNotRunning => Session is null;
    /// <summary>Whether the selected runtime simulator declares any faults.</summary>
    public bool HasRuntimeFaults => SelectedSimulator is { Faults.IsDefaultOrEmpty: false };
    /// <summary>Whether the selected runtime simulator has no faults to list.</summary>
    public bool HasNoRuntimeFaults => !HasRuntimeFaults;
    /// <summary>Whether the selected runtime simulator declares events that can be triggered.</summary>
    public IReadOnlyList<string> AvailableLiveEventIds => SimulatorEvents.Select(item => item.Id).ToArray();
    /// <summary>Friendly lifecycle label for the active session summary.</summary>
    public string RuntimeLifecycleLabel => Session is null ? "Stopped" : "Running";
    /// <summary>Whether the selected runtime simulator has configured events available for manual triggering.</summary>
    public bool HasSelectedSimulatorEvents => SelectedSimulator is not null && SimulatorEvents.Count > 0;
    /// <summary>Whether the selected runtime simulator has no events.</summary>
    public bool HasNoSelectedSimulatorEvents => !HasSelectedSimulatorEvents;
    /// <summary>Most recent payload-free activity records for the selected runtime simulator.</summary>
    public IReadOnlyList<StudioTraceSnapshot> LiveRecentEvents => SelectedSimulator is null || Session is null
        ? [] : Session.Trace.Where(record => StringComparer.Ordinal.Equals(record.SimulatorId, SelectedSimulator.Id)).TakeLast(8).Reverse().ToArray();
    /// <summary>Whether the selected simulator has runtime activity rows to display.</summary>
    public bool HasLiveRecentEvents => LiveRecentEvents.Count > 0;
    /// <summary>Whether the selected simulator has no runtime activity rows.</summary>
    public bool HasNoLiveRecentEvents => !HasLiveRecentEvents;
    private IReadOnlyList<StudioTraceSnapshot> _pausedTraffic = [];

    /// <summary>Exports the currently visible, payload-free trace rows.</summary>
    [RelayCommand]
    private async Task ExportTrafficAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<StudioTraceSnapshot> rows = VisibleTraffic;
        if (rows.Count == 0) { Status = "There are no visible trace records to export."; return; }
        string format = TrafficExportFormat switch { "CSV" => "csv", "Plain text" => "text", _ => "json" };
        string? path = _dialogs is null ? null : await _dialogs.SaveTraceExportAsync(Document?.Root, format, cancellationToken).ConfigureAwait(true);
        if (path is null) return;
        await ExportTrafficFileAsync(path, format, cancellationToken).ConfigureAwait(true);
    }

    /// <summary>Exports the current filtered payload-free records to a selected destination.</summary>
    public async Task ExportTrafficFileAsync(string path, string? requestedFormat = null, CancellationToken cancellationToken = default)
    {
        IReadOnlyList<StudioTraceSnapshot> rows = VisibleTraffic;
        if (rows.Count == 0) { Status = "There are no visible trace records to export."; return; }
        string format = requestedFormat ?? (TrafficExportFormat switch { "CSV" => "csv", "Plain text" => "text", _ => "json" });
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
            Status = exception is OperationCanceledException ? "Trace export canceled." : $"Trace export failed: {exception.Message}";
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
    private async Task ClearSimulatorTraceHistory(CancellationToken cancellationToken)
    {
        if (Session is null) { Status = "Start a simulation before clearing simulator trace history."; return; }
        if (ConfirmDestructiveActions)
        {
            if (_dialogs is null) return;
            bool confirmed;
            try { confirmed = await _dialogs.ConfirmClearSimulatorTraceHistoryAsync(cancellationToken).ConfigureAwait(true); }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { Status = "Trace history clearing was canceled."; return; }
            if (!confirmed) return;
        }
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
        OnPropertyChanged(nameof(DashboardTrafficRows));
        OnPropertyChanged(nameof(VisibleTrafficCount));
        OnPropertyChanged(nameof(HasVisibleTraffic));
        OnPropertyChanged(nameof(TrafficDroppedRecords));
        OnPropertyChanged(nameof(TrafficDirectionSummary));
        OnPropertyChanged(nameof(TraceSessionLabel));
        OnPropertyChanged(nameof(TrafficPauseLabel));
    }

    private void NotifyTrafficFilterOptionsChanged()
    {
        OnPropertyChanged(nameof(TrafficSessionOptions));
        OnPropertyChanged(nameof(TrafficSimulatorOptions));
        OnPropertyChanged(nameof(TrafficMessageTypeOptions));
    }

    /// <summary>Loads a workspace selected in the file picker.</summary>
    [RelayCommand]
    private async Task OpenAsync(CancellationToken cancellationToken)
    {
        string? path = await _dialogs.OpenWorkspaceAsync(Document?.Root, cancellationToken).ConfigureAwait(true);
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
            ProtocolPacketLength, "uint8", 1, "bigEndian");
        field.Changed += ProtocolField_Changed;
        ProtocolFields.Add(field);
        SelectedProtocolField = field;
        CommitProtocolFields();
    }

    /// <summary>Adds a named packet layout with the current selected layout's fields.</summary>
    [RelayCommand]
    private void AddPacketLayout()
    {
        if (SelectedProfile is null || !StringComparer.Ordinal.Equals(ProtocolAdapterId, "protocol.packet")) return;
        try
        {
            CommitProtocolFields();
            JsonObject root = JsonNode.Parse(ProfileJson) as JsonObject ?? throw new InvalidDataException("The profile must be a JSON object.");
            JsonObject protocol = root["protocol"] as JsonObject ?? throw new InvalidDataException("The profile has no protocol object.");
            JsonObject settings = protocol["settings"] as JsonObject ?? throw new InvalidDataException("The profile has no packet settings.");
            JsonArray layouts = settings["layouts"] as JsonArray ?? new JsonArray();
            string name = $"layout{layouts.Count + 1}";
            while (layouts.OfType<JsonObject>().Any(item => StringComparer.Ordinal.Equals(item["name"]?.GetValue<string>(), name))) name += "x";
            StudioPacketLayoutViewModel? source = SelectedPacketLayout;
            JsonArray sourceFields = source is null
                ? (settings["fields"] as JsonArray)?.DeepClone() as JsonArray ?? new JsonArray()
                : JsonNode.Parse(source.FieldsJsonValue) as JsonArray ?? new JsonArray();
            JsonObject? discriminatorFieldDefinition = sourceFields.OfType<JsonObject>().FirstOrDefault(item => StringComparer.OrdinalIgnoreCase.Equals(item["name"]?.GetValue<string>(), "command"))
                ?? sourceFields.OfType<JsonObject>().FirstOrDefault();
            string discriminatorField = source?.DiscriminatorFieldValue ?? discriminatorFieldDefinition?["name"]?.GetValue<string>() ?? "command";
            int discriminatorNumber = layouts.OfType<JsonObject>()
                .Select(item => item["discriminator"]?["value"])
                .Where(static value => value is JsonValue)
                .Select(static value => value is JsonValue json && json.TryGetValue<int>(out int parsed) ? parsed : -1)
                .DefaultIfEmpty(-1).Max() + 1;
            JsonNode initialDiscriminator = JsonValue.Create(discriminatorNumber)!;
            if (source is not null && JsonNode.Parse(source.DiscriminatorValueJsonValue) is JsonValue sourceDiscriminator
                && sourceDiscriminator.TryGetValue<string>(out string? sourceDiscriminatorText))
            {
                initialDiscriminator = JsonValue.Create($"{sourceDiscriminatorText}-copy{layouts.Count + 1}")!;
            }
            else if (source is null && layouts.Count == 0)
            {
                if (discriminatorFieldDefinition?["source"]?.GetValue<string>() == "constant" && discriminatorFieldDefinition["constantValue"] is JsonNode constant)
                    initialDiscriminator = constant.DeepClone();
                else if (JsonNode.Parse(ProtocolSampleJson) is JsonObject sample && sample[discriminatorField] is JsonNode sampleDiscriminator)
                    initialDiscriminator = sampleDiscriminator.DeepClone();
            }
            if (source is not null && discriminatorFieldDefinition?["source"]?.GetValue<string>() == "constant")
                discriminatorFieldDefinition["constantValue"] = initialDiscriminator.DeepClone();
            JsonObject layout = new()
            {
                ["name"] = name,
                ["direction"] = "request",
                ["discriminator"] = new JsonObject { ["field"] = discriminatorField, ["value"] = initialDiscriminator },
                ["fields"] = sourceFields.Count > 0 ? sourceFields : new JsonArray(new JsonObject { ["name"] = "command", ["offset"] = 0, ["type"] = "uint8" })
            };
            if (source?.PacketLengthValue > 0) layout["packetLength"] = source.PacketLengthValue;
            if (source is not null && !string.IsNullOrWhiteSpace(source.ChecksumJsonValue))
                layout["checksum"] = JsonNode.Parse(source.ChecksumJsonValue)?.DeepClone();
            if (layouts.Count == 0)
            {
                if (settings["checksum"] is JsonNode legacyChecksum) layout["checksum"] = legacyChecksum.DeepClone();
                if (settings["packetLength"] is JsonNode legacyPacketLength) layout["packetLength"] = legacyPacketLength.DeepClone();
            }
            layouts.Add(layout);
            settings.Remove("fields");
            settings.Remove("checksum");
            settings["layouts"] = layouts;
            protocol["settings"] = settings;
            UpdateProfileJson(root);
            LoadProtocolFields();
            SelectedPacketLayout = PacketLayouts.LastOrDefault();
            OnPropertyChanged(nameof(IsSinglePacketLayoutMode));
            ProtocolDesignerStatus = $"Added named packet layout '{name}'.";
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException or InvalidDataException or ArgumentException)
        {
            ProtocolDesignerStatus = $"Packet layout was not added: {exception.Message}";
        }
    }

    /// <summary>Removes the selected named packet layout while retaining at least one layout.</summary>
    [RelayCommand]
    private void DeletePacketLayout()
    {
        if (SelectedPacketLayout is null || PacketLayouts.Count <= 1) { ProtocolDesignerStatus = "A named packet protocol must retain at least one layout."; return; }
        string removedName = SelectedPacketLayout.NameValue;
        JsonObject root = JsonNode.Parse(ProfileJson) as JsonObject ?? throw new InvalidDataException("The profile must be a JSON object.");
        JsonObject settings = (JsonObject)root["protocol"]!["settings"]!;
        JsonArray layouts = (JsonArray)settings["layouts"]!;
        JsonObject? removed = layouts.OfType<JsonObject>().FirstOrDefault(item => StringComparer.Ordinal.Equals(item["name"]?.GetValue<string>(), removedName));
        if (removed is not null) layouts.Remove(removed);
        UpdateProfileJson(root);
        LoadProtocolFields();
        OnPropertyChanged(nameof(IsSinglePacketLayoutMode));
        ProtocolDesignerStatus = $"Removed named packet layout '{removedName}'.";
    }

    /// <summary>Removes the selected packet field.</summary>
    [RelayCommand]
    private void DeleteProtocolField()
    {
        if (SelectedProtocolField is null) return;
        if (ProtocolFields.Count <= 1)
        {
            ProtocolDesignerStatus = "A configurable packet layout must retain at least one field.";
            return;
        }
        StudioProtocolFieldViewModel removed = SelectedProtocolField;
        removed.Changed -= ProtocolField_Changed;
        ProtocolFields.Remove(removed);
        SelectedProtocolField = ProtocolFields.FirstOrDefault();
        CommitProtocolFields();
    }

    /// <summary>Adds a delegated frame definition to the composite framer.</summary>
    [RelayCommand]
    private void AddCompositeFrameDefinition()
    {
        StudioCompositeFrameDefinitionViewModel definition = new($"frame{CompositeFrameDefinitions.Count + 1}");
        definition.Changed += CompositeFrameDefinition_Changed;
        CompositeFrameDefinitions.Add(definition);
        SelectedCompositeFrameDefinition = definition;
        ApplyCompositeFraming();
    }

    /// <summary>Adds a standalone control-byte definition to the composite framer.</summary>
    [RelayCommand]
    private void AddCompositeControlDefinition()
    {
        StudioCompositeFrameDefinitionViewModel definition = new($"control{CompositeFrameDefinitions.Count + 1}", "control", bytesHex: "06");
        definition.Changed += CompositeFrameDefinition_Changed;
        CompositeFrameDefinitions.Add(definition);
        SelectedCompositeFrameDefinition = definition;
        ApplyCompositeFraming();
    }

    /// <summary>Removes the selected composite definition.</summary>
    [RelayCommand]
    private void DeleteCompositeFrameDefinition()
    {
        if (SelectedCompositeFrameDefinition is null) return;
        StudioCompositeFrameDefinitionViewModel removed = SelectedCompositeFrameDefinition;
        removed.Changed -= CompositeFrameDefinition_Changed;
        CompositeFrameDefinitions.Remove(removed);
        SelectedCompositeFrameDefinition = CompositeFrameDefinitions.FirstOrDefault();
        ApplyCompositeFraming();
    }

    private void CompositeFrameDefinition_Changed(object? sender, EventArgs e)
    {
        if (!_syncingProtocolFields) ApplyCompositeFraming();
    }

    /// <summary>Synchronizes graphical composite settings to canonical profile JSON.</summary>
    [RelayCommand]
    private void ApplyCompositeFraming()
    {
        if (SelectedProfile is null || !IsCompositeFramingSelected)
        {
            ProtocolDesignerStatus = "Select a profile using framing.composite before editing composite definitions.";
            return;
        }
        try
        {
            if (CompositeMaximumFrameSize is < 1 or > 67_108_864 || CompositeFrameDefinitions.Count is < 1 or > 64)
                throw new InvalidDataException("Composite framing requires 1–64 definitions and a maximum size between 1 and 67,108,864 bytes.");
            if (CompositeFrameDefinitions.Select(item => item.NameValue).Distinct(StringComparer.Ordinal).Count() != CompositeFrameDefinitions.Count
                || CompositeFrameDefinitions.Any(item => string.IsNullOrWhiteSpace(item.NameValue) || item.NameValue.Length > 128 || item.PriorityValue is < 0 or > 1_000_000))
                throw new InvalidDataException("Composite definition names must be unique and non-empty; priorities must be between 0 and 1,000,000.");
            if (!CompositeFrameDefinitions.Any(item => item.TypeValue == "frame" && item.NameValue == CompositeOutboundFrame))
                throw new InvalidDataException("Outbound frame must name one delegated frame definition.");

            JsonArray frames = [];
            foreach (StudioCompositeFrameDefinitionViewModel definition in CompositeFrameDefinitions)
            {
                JsonObject item = new() { ["name"] = definition.NameValue, ["type"] = definition.TypeValue, ["priority"] = definition.PriorityValue };
                if (definition.IsControl)
                {
                    item["bytes"] = NormalizeCompositeHex(definition.BytesHexValue, allowEmpty: false);
                }
                else
                {
                    if (string.IsNullOrWhiteSpace(definition.AdapterIdValue) || definition.MaximumFrameSizeValue is < 1 or > 67_108_864
                        || definition.MaximumFrameSizeValue > CompositeMaximumFrameSize)
                        throw new InvalidDataException($"Delegated frame '{definition.NameValue}' has an invalid adapter or size.");
                    JsonObject childSettings;
                    if (definition.IsLengthPrefixAdapter)
                    {
                        if (!StudioCompositeFrameDefinitionViewModel.LengthFieldWidths.Contains(definition.LengthFieldWidthValue)
                            || !StudioCompositeFrameDefinitionViewModel.ByteOrders.Contains(definition.LengthByteOrderValue, StringComparer.Ordinal)
                            || definition.ChildMaximumFrameSizeValue is < 1 or > 67_108_864)
                            throw new InvalidDataException($"Length-prefix settings for delegated frame '{definition.NameValue}' are outside supported bounds.");
                        childSettings = new JsonObject
                        {
                            ["lengthFieldWidth"] = definition.LengthFieldWidthValue,
                            ["byteOrder"] = definition.LengthByteOrderValue,
                            ["lengthIncludesPrefix"] = definition.LengthIncludesPrefixValue,
                            ["maximumFrameSize"] = definition.ChildMaximumFrameSizeValue
                        };
                    }
                    else if (definition.IsEscapedDelimiterAdapter)
                    {
                        string start = NormalizeCompositeHex(definition.DelimiterStartByteValue, allowEmpty: false);
                        string end = NormalizeCompositeHex(definition.DelimiterEndByteValue, allowEmpty: false);
                        string escape = NormalizeCompositeHex(definition.DelimiterEscapeByteValue, allowEmpty: false);
                        if (start.Length != 2 || end.Length != 2 || escape.Length != 2
                            || new[] { start, end, escape }.Distinct(StringComparer.Ordinal).Count() != 3
                            || definition.DelimiterEscapeXorValue is < 0 or > 255 || definition.ChildMaximumFrameSizeValue is < 3 or > 67_108_864)
                            throw new InvalidDataException($"Escaped-delimiter settings for delegated frame '{definition.NameValue}' are invalid.");
                        childSettings = new JsonObject
                        {
                            ["startByte"] = start,
                            ["endByte"] = end,
                            ["escapeByte"] = escape,
                            ["escapeXor"] = definition.DelimiterEscapeXorValue,
                            ["maximumFrameSize"] = definition.ChildMaximumFrameSizeValue
                        };
                    }
                    else if (definition.IsFixedLengthAdapter)
                    {
                        if (definition.FixedFrameLengthValue is < 1 or > 67_108_864
                            || definition.FixedFrameLengthValue > definition.MaximumFrameSizeValue)
                            throw new InvalidDataException($"Fixed frame length for delegated frame '{definition.NameValue}' must be within its configured frame bound.");
                        childSettings = new JsonObject { ["frameLength"] = definition.FixedFrameLengthValue };
                    }
                    else if (definition.IsDelimiterAdapter)
                    {
                        string start = NormalizeCompositeHex(definition.DelimiterStartByteValue, allowEmpty: false);
                        string end = NormalizeCompositeHex(definition.DelimiterEndByteValue, allowEmpty: false);
                        if (start.Length < 2 || end.Length < 2 || definition.MaximumFrameSizeValue < start.Length / 2 + end.Length / 2
                            || definition.MaximumFrameSizeValue > 67_108_864)
                            throw new InvalidDataException($"Delimiter settings for delegated frame '{definition.NameValue}' require non-empty markers within the frame bound.");
                        childSettings = new JsonObject { ["startBytes"] = start, ["endBytes"] = end, ["maximumFrameSize"] = definition.MaximumFrameSizeValue };
                    }
                    else
                    {
                        JsonNode? parsedSettings = JsonNode.Parse(definition.SettingsJsonValue);
                        if (parsedSettings is not JsonObject childObject)
                            throw new InvalidDataException($"Settings for delegated frame '{definition.NameValue}' must be a JSON object.");
                        childSettings = (JsonObject)childObject.DeepClone();
                    }
                    item["adapter"] = definition.AdapterIdValue;
                    item["settings"] = childSettings;
                    item["maximumFrameSize"] = definition.MaximumFrameSizeValue;
                    if (definition.StartMarkerHexValue.Length > 0) item["startMarker"] = NormalizeCompositeHex(definition.StartMarkerHexValue, allowEmpty: true);
                    if (definition.EndMarkerHexValue.Length > 0) item["endMarker"] = NormalizeCompositeHex(definition.EndMarkerHexValue, allowEmpty: true);
                }
                frames.Add(item);
            }
            JsonObject root = JsonNode.Parse(ProfileJson) as JsonObject ?? throw new InvalidDataException("The profile must be a JSON object.");
            JsonObject framing = root["framing"] as JsonObject ?? new JsonObject();
            framing["plugin"] = "framing.composite";
            framing["settings"] = new JsonObject
            {
                ["maximumFrameSize"] = CompositeMaximumFrameSize,
                ["outboundFrame"] = CompositeOutboundFrame,
                ["frames"] = frames
            };
            root["framing"] = framing;
            _syncingProtocolFields = true;
            try
            {
                ProfileJson = root.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
                WorkspaceProfileDocument updated = SelectedProfile with { Json = ProfileJson };
                int profileIndex = Profiles.IndexOf(SelectedProfile);
                if (profileIndex >= 0) Profiles[profileIndex] = updated;
                SelectedProfile = updated;
                ProtocolDesignerStatus = $"{CompositeFrameDefinitions.Count} composite frame/control definition(s) synchronized to profile JSON.";
            }
            finally { _syncingProtocolFields = false; }
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException or InvalidDataException or ArgumentException or FormatException)
        {
            ProtocolDesignerStatus = $"Composite framing settings were not applied: {exception.Message}";
        }
    }

    private static string NormalizeCompositeHex(string value, bool allowEmpty)
    {
        string compact = string.Concat(value.Where(static character => !char.IsWhiteSpace(character)));
        if (compact.Length == 0 && allowEmpty) return string.Empty;
        if (compact.Length == 0 || compact.Length % 2 != 0)
            throw new InvalidDataException("Composite marker and control bytes must contain complete hexadecimal byte pairs.");
        return Convert.ToHexString(Convert.FromHexString(compact));
    }

    partial void OnCompositeOutboundFrameChanged(string value)
    {
        if (!_syncingProtocolFields) ApplyCompositeFraming();
    }

    partial void OnCompositeMaximumFrameSizeChanged(int value)
    {
        if (!_syncingProtocolFields) ApplyCompositeFraming();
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
            string payloadJson = ProtocolSampleJson;
            if (SelectedPacketLayout is { } layout)
            {
                JsonObject payload = JsonNode.Parse(payloadJson) as JsonObject ?? throw new InvalidDataException("Packet preview payload must be a JSON object.");
                payload["$layout"] = layout.NameValue;
                payload[layout.DiscriminatorFieldValue] = JsonNode.Parse(layout.DiscriminatorValueJsonValue)?.DeepClone();
                payloadJson = payload.ToJsonString();
            }
            StudioProtocolPreview preview = _protocolPreview.Encode(ProfileJson, payloadJson);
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

    /// <summary>Applies validated checksum settings to the canonical packet protocol configuration.</summary>
    [RelayCommand]
    private void ApplyProtocolChecksum()
    {
        if (SelectedProfile is null || !StringComparer.Ordinal.Equals(ProtocolAdapterId, "protocol.packet"))
        {
            ProtocolDesignerStatus = "Select a profile using the configurable packet codec before editing checksum settings.";
            return;
        }

        try
        {
            if (!ProtocolChecksumAlgorithms.Contains(ProtocolChecksumAlgorithm, StringComparer.Ordinal))
                throw new InvalidDataException("Select a checksum algorithm from the registered packet settings schema.");
            JsonObject root = JsonNode.Parse(ProfileJson) as JsonObject ?? throw new InvalidDataException("The profile must be a JSON object.");
            JsonObject protocol = root["protocol"] as JsonObject ?? throw new InvalidDataException("The profile has no protocol object.");
            JsonObject settings = protocol["settings"] as JsonObject ?? new JsonObject();
            JsonObject checksumSettings = _activePacketLayoutName is null
                ? settings
                : settings["layouts"]?.AsArray().OfType<JsonObject>().FirstOrDefault(item => StringComparer.Ordinal.Equals(item["name"]?.GetValue<string>(), _activePacketLayoutName))
                    ?? throw new InvalidDataException("The selected named layout is missing from canonical profile JSON.");
            if (ProtocolChecksumAlgorithm == "None")
            {
                ValidateProtocolLayout("None", 0, ProtocolChecksumWidth);
                checksumSettings.Remove("checksum");
                if (checksumSettings.ContainsKey("packetLength")) checksumSettings["packetLength"] = ProtocolPacketLength;
            }
            else
            {
                if (ProtocolChecksumOffset is < 0 or > 1048575)
                    throw new InvalidDataException("Checksum offset must be between 0 and 1,048,575.");
                if (!ProtocolByteOrders.Contains(ProtocolChecksumByteOrder, StringComparer.Ordinal))
                    throw new InvalidDataException("Checksum byte order must be bigEndian or littleEndian.");
                JsonObject checksum = new()
                {
                    ["algorithm"] = ProtocolChecksumAlgorithm,
                    ["offset"] = ProtocolChecksumOffset,
                    ["byteOrder"] = ProtocolChecksumByteOrder
                };
                if (ProtocolChecksumOffsetMode == "endRelative") checksum["offsetMode"] = "endRelative";
                else if (ProtocolChecksumOffsetMode != "absolute") throw new InvalidDataException("Checksum offset mode must be absolute or endRelative.");
                if (ProtocolChecksumAlgorithm == "crc")
                {
                    if (ProtocolChecksumWidth is not (8 or 16 or 32))
                        throw new InvalidDataException("Custom CRC width must be 8, 16, or 32 bits.");
                    uint mask = ProtocolChecksumWidth == 32 ? uint.MaxValue : (1u << ProtocolChecksumWidth) - 1;
                    if (ProtocolChecksumPolynomial == 0 || (ProtocolChecksumPolynomial & ~mask) != 0 ||
                        (ProtocolChecksumInitialValue & ~mask) != 0 || (ProtocolChecksumXorOut & ~mask) != 0)
                        throw new InvalidDataException("Custom CRC polynomial must be nonzero and all CRC values must fit the selected width.");
                    checksum["width"] = ProtocolChecksumWidth;
                    checksum["polynomial"] = ProtocolChecksumPolynomial;
                    checksum["initialValue"] = ProtocolChecksumInitialValue;
                    checksum["reflectInput"] = ProtocolChecksumReflectInput;
                    checksum["reflectOutput"] = ProtocolChecksumReflectOutput;
                    checksum["xorOut"] = ProtocolChecksumXorOut;
                }
                if (ProtocolChecksumCoverageStart is < 0 or > 1048575)
                    throw new InvalidDataException("Checksum coverage start must be between 0 and 1,048,575.");
                checksum["coverageStart"] = ProtocolChecksumCoverageStart;
                if (!ProtocolChecksumCoverageToEnd)
                {
                    if (ProtocolChecksumCoverageLength is < 1 or > 1048576)
                        throw new InvalidDataException("Checksum coverage length must be between 1 and 1,048,576 bytes.");
                    checksum["coverageLength"] = ProtocolChecksumCoverageLength;
                }
                ValidateProtocolLayout(ProtocolChecksumAlgorithm, ProtocolChecksumOffset, ProtocolChecksumWidth);
                int packetLength = ProtocolPacketLength;
                if (ProtocolChecksumCoverageStart >= packetLength ||
                    (!ProtocolChecksumCoverageToEnd && (long)ProtocolChecksumCoverageStart + ProtocolChecksumCoverageLength > packetLength))
                    throw new InvalidDataException("Checksum coverage must stay within the encoded packet layout.");
                checksumSettings["checksum"] = checksum;
                if (ProtocolChecksumOffsetMode == "endRelative") checksumSettings["packetLength"] = packetLength;
            }

            if (SelectedPacketLayout is { } selectedLayout)
                selectedLayout.ChecksumJsonValue = checksumSettings["checksum"]?.ToJsonString() ?? string.Empty;

            protocol["settings"] = settings;
            _syncingProtocolFields = true;
            ProfileJson = root.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
            WorkspaceProfileDocument updatedProfile = SelectedProfile with { Json = ProfileJson };
            int index = Profiles.IndexOf(SelectedProfile);
            if (index >= 0) Profiles[index] = updatedProfile;
            SelectedProfile = updatedProfile;
            ProtocolDesignerStatus = ProtocolChecksumAlgorithm == "None"
                ? "Checksum removed from the canonical packet settings."
                : $"{ProtocolChecksumAlgorithm} checksum settings synchronized to the canonical profile JSON.";
        }
        catch (Exception exception) when (exception is JsonException or InvalidDataException or InvalidOperationException or ArgumentException)
        {
            ProtocolDesignerStatus = $"Checksum settings were not applied: {exception.Message}";
        }
        finally { _syncingProtocolFields = false; }
    }

    /// <summary>Applies the delimiter framing settings supported by the selected registered adapter.</summary>
    [RelayCommand]
    private void ApplyDelimiterFraming()
    {
        if (SelectedProfile is null || !IsDelimiterFramingSelected)
        {
            ProtocolDesignerStatus = "Select a profile using the delimiter framing adapter before editing its markers.";
            return;
        }

        try
        {
            string startBytes = NormalizeMarker(FramingStartBytes, "Start marker");
            string endBytes = NormalizeMarker(FramingEndBytes, "End marker");
            if (FramingMaximumFrameSize is < 1 or > 67_108_864)
                throw new InvalidDataException("Maximum frame size must be between 1 and 67,108,864 bytes.");
            JsonObject root = JsonNode.Parse(ProfileJson) as JsonObject ?? throw new InvalidDataException("The profile must be a JSON object.");
            JsonObject framing = root["framing"] as JsonObject ?? throw new InvalidDataException("The profile has no framing object.");
            JsonObject settings = framing["settings"] as JsonObject ?? new JsonObject();
            settings["startBytes"] = startBytes;
            settings["endBytes"] = endBytes;
            settings["maximumFrameSize"] = FramingMaximumFrameSize;
            framing["settings"] = settings;
            _syncingProtocolFields = true;
            ProfileJson = root.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
            WorkspaceProfileDocument updatedProfile = SelectedProfile with { Json = ProfileJson };
            int index = Profiles.IndexOf(SelectedProfile);
            if (index >= 0) Profiles[index] = updatedProfile;
            SelectedProfile = updatedProfile;
            ProtocolDesignerStatus = "Delimiter markers and maximum frame size synchronized to canonical profile JSON.";
        }
        catch (Exception exception) when (exception is JsonException or InvalidDataException or InvalidOperationException or ArgumentException or FormatException)
        {
            ProtocolDesignerStatus = $"Delimiter framing settings were not applied: {exception.Message}";
        }
        finally { _syncingProtocolFields = false; }
    }

    /// <summary>Applies the length-prefix settings supported by the registered adapter.</summary>
    [RelayCommand]
    private void ApplyLengthPrefixFraming()
    {
        if (SelectedProfile is null || !IsLengthPrefixFramingSelected)
        {
            ProtocolDesignerStatus = "Select a profile using the length-prefix framing adapter before editing its settings.";
            return;
        }

        try
        {
            if (FramingLengthFieldOffset is < 0 or > 67_108_863)
                throw new InvalidDataException("Length field offset must be between 0 and 67,108,863 bytes.");
            if (!FramingLengthFieldWidths.Contains(FramingLengthFieldWidth))
                throw new InvalidDataException("Length field width must be 1, 2, or 4 bytes.");
            if (FramingLengthByteOrder is not ("bigEndian" or "littleEndian"))
                throw new InvalidDataException("Byte order must be bigEndian or littleEndian.");
            if (FramingLengthMaximumFrameSize is < 1 or > 67_108_864)
                throw new InvalidDataException("Maximum frame size must be between 1 and 67,108,864 bytes.");
            JsonObject root = JsonNode.Parse(ProfileJson) as JsonObject ?? throw new InvalidDataException("The profile must be a JSON object.");
            JsonObject framing = root["framing"] as JsonObject ?? throw new InvalidDataException("The profile has no framing object.");
            JsonObject settings = framing["settings"] as JsonObject ?? new JsonObject();
            settings["lengthFieldOffset"] = FramingLengthFieldOffset;
            settings["lengthFieldWidth"] = FramingLengthFieldWidth;
            settings["byteOrder"] = FramingLengthByteOrder;
            settings["lengthIncludesPrefix"] = FramingLengthIncludesPrefix;
            settings["maximumFrameSize"] = FramingLengthMaximumFrameSize;
            framing["settings"] = settings;
            _syncingProtocolFields = true;
            ProfileJson = root.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
            WorkspaceProfileDocument updatedProfile = SelectedProfile with { Json = ProfileJson };
            int index = Profiles.IndexOf(SelectedProfile);
            if (index >= 0) Profiles[index] = updatedProfile;
            SelectedProfile = updatedProfile;
            ProtocolDesignerStatus = "Length-prefix settings synchronized to canonical profile JSON.";
        }
        catch (Exception exception) when (exception is JsonException or InvalidDataException or InvalidOperationException or ArgumentException)
        {
            ProtocolDesignerStatus = $"Length-prefix settings were not applied: {exception.Message}";
        }
        finally { _syncingProtocolFields = false; }
    }

    /// <summary>Applies the time-gap settings supported by the registered adapter.</summary>
    [RelayCommand]
    private void ApplyTimeGapFraming()
    {
        if (SelectedProfile is null || !IsTimeGapFramingSelected)
        {
            ProtocolDesignerStatus = "Select a profile using the time-gap framing adapter before editing its settings.";
            return;
        }

        try
        {
            if (FramingGapMilliseconds is < 1 or > 60_000)
                throw new InvalidDataException("Inter-byte gap must be between 1 and 60,000 milliseconds.");
            if (FramingTimeGapMaximumFrameSize is < 1 or > 67_108_864)
                throw new InvalidDataException("Maximum frame size must be between 1 and 67,108,864 bytes.");
            JsonObject root = JsonNode.Parse(ProfileJson) as JsonObject ?? throw new InvalidDataException("The profile must be a JSON object.");
            JsonObject framing = root["framing"] as JsonObject ?? throw new InvalidDataException("The profile has no framing object.");
            JsonObject settings = framing["settings"] as JsonObject ?? new JsonObject();
            settings["gapMilliseconds"] = FramingGapMilliseconds;
            settings["maximumFrameSize"] = FramingTimeGapMaximumFrameSize;
            framing["settings"] = settings;
            _syncingProtocolFields = true;
            ProfileJson = root.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
            WorkspaceProfileDocument updatedProfile = SelectedProfile with { Json = ProfileJson };
            int index = Profiles.IndexOf(SelectedProfile);
            if (index >= 0) Profiles[index] = updatedProfile;
            SelectedProfile = updatedProfile;
            ProtocolDesignerStatus = "Time-gap settings synchronized to canonical profile JSON.";
        }
        catch (Exception exception) when (exception is JsonException or InvalidDataException or InvalidOperationException or ArgumentException)
        {
            ProtocolDesignerStatus = $"Time-gap settings were not applied: {exception.Message}";
        }
        finally { _syncingProtocolFields = false; }
    }

    /// <summary>Applies the fixed frame length supported by the registered adapter.</summary>
    [RelayCommand]
    private void ApplyFixedLengthFraming()
    {
        if (SelectedProfile is null || !IsFixedLengthFramingSelected)
        {
            ProtocolDesignerStatus = "Select a profile using fixed-length framing before editing its frame length.";
            return;
        }

        try
        {
            if (FramingFixedLength is < 1 or > 67_108_864)
                throw new InvalidDataException("Frame length must be between 1 and 67,108,864 bytes.");
            JsonObject root = JsonNode.Parse(ProfileJson) as JsonObject ?? throw new InvalidDataException("The profile must be a JSON object.");
            JsonObject framing = root["framing"] as JsonObject ?? throw new InvalidDataException("The profile has no framing object.");
            JsonObject settings = framing["settings"] as JsonObject ?? new JsonObject();
            settings["frameLength"] = FramingFixedLength;
            framing["settings"] = settings;
            _syncingProtocolFields = true;
            ProfileJson = root.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
            WorkspaceProfileDocument updatedProfile = SelectedProfile with { Json = ProfileJson };
            int index = Profiles.IndexOf(SelectedProfile);
            if (index >= 0) Profiles[index] = updatedProfile;
            SelectedProfile = updatedProfile;
            ProtocolDesignerStatus = "Fixed frame length synchronized to canonical profile JSON.";
        }
        catch (Exception exception) when (exception is JsonException or InvalidDataException or InvalidOperationException or ArgumentException)
        {
            ProtocolDesignerStatus = $"Fixed-length framing settings were not applied: {exception.Message}";
        }
        finally { _syncingProtocolFields = false; }
    }

    /// <summary>Applies settings for the registered escaped-delimiter framing adapter.</summary>
    [RelayCommand]
    private void ApplyEscapedDelimiterFraming()
    {
        if (SelectedProfile is null || !IsEscapedDelimiterFramingSelected)
        {
            ProtocolDesignerStatus = "Select a profile using escaped-delimiter framing before editing its markers.";
            return;
        }

        try
        {
            string startByte = NormalizeSingleByte(FramingEscapedStartByte, "Start byte");
            string endByte = NormalizeSingleByte(FramingEscapedEndByte, "End byte");
            string escapeByte = NormalizeSingleByte(FramingEscapeByte, "Escape byte");
            if (startByte == endByte || startByte == escapeByte || endByte == escapeByte)
                throw new InvalidDataException("Start, end, and escape bytes must differ.");
            if (FramingEscapeXor is < 0 or > 255)
                throw new InvalidDataException("Escape XOR must be between 0 and 255.");
            if (FramingEscapedMaximumFrameSize is < 3 or > 67_108_864)
                throw new InvalidDataException("Maximum frame size must be between 3 and 67,108,864 bytes.");
            JsonObject root = JsonNode.Parse(ProfileJson) as JsonObject ?? throw new InvalidDataException("The profile must be a JSON object.");
            JsonObject framing = root["framing"] as JsonObject ?? throw new InvalidDataException("The profile has no framing object.");
            JsonObject settings = framing["settings"] as JsonObject ?? new JsonObject();
            settings["startByte"] = startByte;
            settings["endByte"] = endByte;
            settings["escapeByte"] = escapeByte;
            settings["escapeXor"] = FramingEscapeXor;
            settings["maximumFrameSize"] = FramingEscapedMaximumFrameSize;
            framing["settings"] = settings;
            _syncingProtocolFields = true;
            ProfileJson = root.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
            WorkspaceProfileDocument updatedProfile = SelectedProfile with { Json = ProfileJson };
            int index = Profiles.IndexOf(SelectedProfile);
            if (index >= 0) Profiles[index] = updatedProfile;
            SelectedProfile = updatedProfile;
            ProtocolDesignerStatus = "Escaped-delimiter settings synchronized to canonical profile JSON.";
        }
        catch (Exception exception) when (exception is JsonException or InvalidDataException or InvalidOperationException or ArgumentException or FormatException)
        {
            ProtocolDesignerStatus = $"Escaped-delimiter settings were not applied: {exception.Message}";
        }
        finally { _syncingProtocolFields = false; }
    }

    private static string NormalizeSingleByte(string value, string displayName)
    {
        string normalized = NormalizeMarker(value, displayName);
        if (normalized.Length != 2)
            throw new InvalidDataException($"{displayName} must be exactly one hexadecimal byte.");
        return normalized;
    }

    private static string NormalizeMarker(string value, string displayName)
    {
        string compact = string.Concat(value.Where(static character => !char.IsWhiteSpace(character)));
        if (compact.Length == 0 || compact.Length % 2 != 0)
            throw new InvalidDataException($"{displayName} must contain one or more complete hexadecimal bytes.");
        return Convert.ToHexString(Convert.FromHexString(compact));
    }

    private void ProtocolField_Changed(object? sender, EventArgs e)
    {
        RefreshProtocolFieldReferenceOptions();
        OnPropertyChanged(nameof(ProtocolPacketLength));
        RefreshProtocolSegments();
        CommitProtocolFields();
    }

    private void UpdateProfileJson(JsonObject root)
    {
        if (SelectedProfile is null) return;
        _syncingProtocolFields = true;
        try
        {
            ProfileJson = root.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
            WorkspaceProfileDocument updated = SelectedProfile with { Json = ProfileJson };
            int index = Profiles.IndexOf(SelectedProfile);
            if (index >= 0) Profiles[index] = updated;
            SelectedProfile = updated;
        }
        finally { _syncingProtocolFields = false; }
    }

    private void ProtocolFields_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.NewItems is not null)
            foreach (StudioProtocolFieldViewModel item in e.NewItems) item.Changed += ProtocolField_Changed;
        if (e.OldItems is not null)
            foreach (StudioProtocolFieldViewModel item in e.OldItems) item.Changed -= ProtocolField_Changed;
        RefreshProtocolFieldPositions();
        RefreshProtocolFieldReferenceOptions();
        OnPropertyChanged(nameof(ProtocolPacketLength));
        RefreshProtocolSegments();
    }

    partial void OnSelectedProtocolFieldChanged(StudioProtocolFieldViewModel? value)
    {
        RefreshProtocolFieldReferenceOptions();
    }

    private void RefreshProtocolFieldReferenceOptions()
    {
        string[] fieldNames = ProtocolFields.Select(static packetField => packetField.NameValue).ToArray();
        if (!AvailableProtocolFieldNames.SequenceEqual(fieldNames, StringComparer.Ordinal))
        {
            AvailableProtocolFieldNames.Clear();
            foreach (string name in fieldNames) AvailableProtocolFieldNames.Add(name);
        }
    }

    private void RefreshProtocolFieldPositions()
    {
        for (int index = 0; index < ProtocolFields.Count; index++)
            ProtocolFields[index].IsFinalPacketField = index == ProtocolFields.Count - 1;
    }

    private void LoadProtocolFields()
    {
        _syncingProtocolFields = true;
        try
        {
            if (string.IsNullOrWhiteSpace(ProfileJson))
            {
                ProtocolFields.Clear();
                PacketLayouts.Clear();
                SelectedPacketLayout = null;
                _activePacketLayoutName = null;
                _activePacketLayout = null;
                OnPropertyChanged(nameof(IsNamedPacketLayoutMode));
                OnPropertyChanged(nameof(IsSinglePacketLayoutMode));
                _configuredProtocolPacketLength = 0;
                ProtocolAdapterId = string.Empty;
                FramingAdapterId = string.Empty;
                CompositeFrameDefinitions.Clear();
                LoadDelimiterFraming(null);
                LoadProtocolChecksum(null);
                ProtocolDesignerStatus = "This profile has no configurable packet field layout.";
                return;
            }
            JsonObject root = JsonNode.Parse(ProfileJson) as JsonObject ?? throw new InvalidDataException("The profile must be a JSON object.");
            JsonObject? protocol = root["protocol"] as JsonObject;
            JsonObject? protocolSettings = protocol?["settings"] as JsonObject;
            JsonArray? fields = protocolSettings?["fields"] as JsonArray;
            foreach (StudioPacketLayoutViewModel layout in PacketLayouts) layout.Changed -= PacketLayout_Changed;
            PacketLayouts.Clear();
            if (protocolSettings?["layouts"] is JsonArray layoutArray)
            {
                foreach (JsonObject item in layoutArray.OfType<JsonObject>())
                {
                    if (item["name"] is null || item["discriminator"] is not JsonObject discriminator || item["fields"] is not JsonArray layoutFields) continue;
                    StudioPacketLayoutViewModel layout = new(item["name"]!.GetValue<string>(), item["direction"]?.GetValue<string>() ?? "both",
                        discriminator["field"]?.GetValue<string>() ?? string.Empty, discriminator["value"]?.ToJsonString() ?? "0",
                        layoutFields.ToJsonString(), item["checksum"]?.ToJsonString() ?? string.Empty, item["packetLength"]?.GetValue<int>() ?? 0);
                    layout.Changed += PacketLayout_Changed;
                    PacketLayouts.Add(layout);
                }
                SelectedPacketLayout = PacketLayouts.FirstOrDefault();
                _activePacketLayoutName = SelectedPacketLayout?.NameValue;
                _activePacketLayout = SelectedPacketLayout;
                fields = SelectedPacketLayout is null ? null : JsonNode.Parse(SelectedPacketLayout.FieldsJsonValue) as JsonArray;
            }
            else
            {
                SelectedPacketLayout = null;
                _activePacketLayoutName = null;
                _activePacketLayout = null;
            }
            OnPropertyChanged(nameof(IsNamedPacketLayoutMode));
            OnPropertyChanged(nameof(IsSinglePacketLayoutMode));
            _configuredProtocolPacketLength = protocolSettings?["packetLength"]?.GetValue<int>() ?? 0;
            List<StudioProtocolFieldViewModel> loaded = [];
            foreach (JsonNode? node in fields ?? [])
            {
                if (node is not JsonObject field || field["name"] is null || field["type"] is null) continue;
                JsonNode? configuredConstant = field["constantValue"];
                var vm = new StudioProtocolFieldViewModel(field["name"]!.GetValue<string>(), field["offset"]?.GetValue<int>() ?? 0,
                    field["type"]!.GetValue<string>(), field["length"]?.GetValue<int>() ?? 1,
                    field["byteOrder"]?.GetValue<string>() ?? "bigEndian",
                    field["source"]?.GetValue<string>() ?? "payload",
                    configuredConstant is JsonValue constant && constant.TryGetValue<string>(out string? constantText)
                        ? constantText ?? string.Empty
                        : configuredConstant?.ToJsonString() ?? "0",
                    field["lengthOf"]?.GetValue<string>() ?? string.Empty,
                    field["offsetMode"]?.GetValue<string>() ?? "absolute",
                    field["relativeTo"]?.GetValue<string>() ?? string.Empty,
                    field["lengthMode"]?.GetValue<string>() ?? "fixed",
                    field["when"]?["field"]?.GetValue<string>() ?? string.Empty,
                    field["when"]?["equals"]?.ToJsonString() ?? "0");
                loaded.Add(vm);
            }
            ProtocolFields.Clear();
            ProtocolAdapterId = protocol?["plugin"]?.GetValue<string>() ?? string.Empty;
            FramingAdapterId = (root["framing"] as JsonObject)?["plugin"]?.GetValue<string>() ?? "framing.passthrough";
            JsonNode? framingSettings = (root["framing"] as JsonObject)?["settings"];
            LoadDelimiterFraming(framingSettings);
            LoadLengthPrefixFraming(framingSettings);
            LoadTimeGapFraming(framingSettings);
            LoadFixedLengthFraming(framingSettings);
            LoadEscapedDelimiterFraming(framingSettings);
            LoadCompositeFraming(framingSettings);
            JsonNode? checksumNode = SelectedPacketLayout is { ChecksumJsonValue.Length: > 0 } selectedLayout
                ? JsonNode.Parse(selectedLayout.ChecksumJsonValue)
                : protocolSettings?["checksum"];
            LoadProtocolChecksum(checksumNode);
            foreach (StudioProtocolFieldViewModel vm in loaded) ProtocolFields.Add(vm);
            RefreshProtocolFieldPositions();
            SelectedProtocolField = ProtocolFields.FirstOrDefault();
            OnPropertyChanged(nameof(ProtocolPacketLength));
            ProtocolDesignerStatus = fields is null ? "This profile has no configurable packet field layout." :
                ProtocolFields.Count == 0 ? "Configurable packet protocol has no fields." : $"{ProtocolFields.Count} packet field(s) loaded.";
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException or InvalidDataException)
        {
            ProtocolDesignerStatus = $"Graphical fields were not refreshed: {exception.Message}";
        }
        finally { _syncingProtocolFields = false; }
    }

    partial void OnSelectedPacketLayoutChanged(StudioPacketLayoutViewModel? value)
    {
        if (_syncingProtocolFields || value is null || StringComparer.Ordinal.Equals(value.NameValue, _activePacketLayoutName)) return;
        CommitProtocolFields();
        _activePacketLayoutName = value.NameValue;
        _activePacketLayout = value;
        _configuredProtocolPacketLength = value.PacketLengthValue;
        _syncingProtocolFields = true;
        try
        {
            JsonArray fields = JsonNode.Parse(value.FieldsJsonValue) as JsonArray ?? throw new InvalidDataException("Layout fields must be an array.");
            ProtocolFields.Clear();
            foreach (JsonObject field in fields.OfType<JsonObject>())
            {
                if (field["name"] is null || field["type"] is null) continue;
                JsonNode? constant = field["constantValue"];
                ProtocolFields.Add(new StudioProtocolFieldViewModel(field["name"]!.GetValue<string>(), field["offset"]?.GetValue<int>() ?? 0,
                    field["type"]!.GetValue<string>(), field["length"]?.GetValue<int>() ?? 1,
                    field["byteOrder"]?.GetValue<string>() ?? "bigEndian", field["source"]?.GetValue<string>() ?? "payload",
                    constant is JsonValue scalar && scalar.TryGetValue<string>(out string? text) ? text ?? string.Empty : constant?.ToJsonString() ?? "0",
                    field["lengthOf"]?.GetValue<string>() ?? string.Empty, field["offsetMode"]?.GetValue<string>() ?? "absolute",
                    field["relativeTo"]?.GetValue<string>() ?? string.Empty, field["lengthMode"]?.GetValue<string>() ?? "fixed",
                    field["when"]?["field"]?.GetValue<string>() ?? string.Empty, field["when"]?["equals"]?.ToJsonString() ?? "0"));
            }
            RefreshProtocolFieldPositions();
            SelectedProtocolField = ProtocolFields.FirstOrDefault();
            LoadProtocolChecksum(string.IsNullOrWhiteSpace(value.ChecksumJsonValue) ? null : JsonNode.Parse(value.ChecksumJsonValue));
            OnPropertyChanged(nameof(ProtocolPacketLength));
            RefreshProtocolSegments();
            ProtocolDesignerStatus = $"Layout '{value.NameValue}' loaded with {ProtocolFields.Count} field(s).";
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException or InvalidDataException)
        {
            ProtocolDesignerStatus = $"Layout fields could not be loaded: {exception.Message}";
        }
        finally { _syncingProtocolFields = false; }
    }

    private void PacketLayout_Changed(object? sender, EventArgs e)
    {
        if (!_syncingProtocolFields) CommitProtocolFields();
    }

    private void LoadProtocolChecksum(JsonNode? checksumNode)
    {
        JsonObject? checksum = checksumNode as JsonObject;
        ProtocolChecksumAlgorithm = checksum?["algorithm"]?.GetValue<string>() ?? "None";
        ProtocolChecksumOffset = checksum?["offset"]?.GetValue<int>() ?? 0;
        ProtocolChecksumOffsetMode = checksum?["offsetMode"]?.GetValue<string>() ?? "absolute";
        ProtocolChecksumByteOrder = checksum?["byteOrder"]?.GetValue<string>() ?? "littleEndian";
        ProtocolChecksumWidth = checksum?["width"]?.GetValue<int>() ?? 16;
        ProtocolChecksumPolynomial = checksum?["polynomial"]?.GetValue<uint>() ?? 0xA001;
        ProtocolChecksumInitialValue = checksum?["initialValue"]?.GetValue<uint>() ?? 0xFFFF;
        ProtocolChecksumReflectInput = checksum?["reflectInput"]?.GetValue<bool>() ?? true;
        ProtocolChecksumReflectOutput = checksum?["reflectOutput"]?.GetValue<bool>() ?? true;
        ProtocolChecksumXorOut = checksum?["xorOut"]?.GetValue<uint>() ?? 0;
        ProtocolChecksumCoverageStart = checksum?["coverageStart"]?.GetValue<int>() ?? 0;
        ProtocolChecksumCoverageToEnd = checksum?["coverageLength"] is null;
        ProtocolChecksumCoverageLength = checksum?["coverageLength"]?.GetValue<int>() ?? 1;
        OnPropertyChanged(nameof(HasProtocolChecksum));
        OnPropertyChanged(nameof(ProtocolPacketLength));
        RefreshProtocolSegments();
    }

    private void RefreshProtocolSegments()
    {
        Dictionary<string, int> resolvedOffsets = ResolveProtocolFieldOffsets(EstimateProtocolPacketLength());
        IEnumerable<StudioProtocolSegmentViewModel> fieldSegments = ProtocolFields.Select(field =>
            new StudioProtocolSegmentViewModel(field.NameValue, field.TypeValue, resolvedOffsets.GetValueOrDefault(field.NameValue, field.OffsetValue), field.EncodedLength, field.SourceSummary, false));
        int resolvedChecksumOffset = ProtocolChecksumOffsetMode == "endRelative"
            ? ProtocolPacketLength - ProtocolChecksumOffset - GetProtocolChecksumWidth(ProtocolChecksumAlgorithm, ProtocolChecksumWidth)
            : ProtocolChecksumOffset;
        IEnumerable<StudioProtocolSegmentViewModel> checksumSegments = HasProtocolChecksum
            ? [new StudioProtocolSegmentViewModel("Checksum", ProtocolChecksumAlgorithm, resolvedChecksumOffset,
                GetProtocolChecksumWidth(ProtocolChecksumAlgorithm, ProtocolChecksumWidth), $"{ProtocolChecksumAlgorithm} checksum", true)]
            : [];
        StudioProtocolSegmentViewModel[] segments = fieldSegments.Concat(checksumSegments)
            .OrderBy(static segment => segment.OffsetValue)
            .ThenBy(static segment => segment.IsChecksum ? 1 : 0)
            .ToArray();
        ProtocolSegments.Clear();
        foreach (StudioProtocolSegmentViewModel segment in segments) ProtocolSegments.Add(segment);
    }

    private void LoadDelimiterFraming(JsonNode? settingsNode)
    {
        JsonObject? settings = settingsNode as JsonObject;
        FramingStartBytes = settings?["startBytes"]?.GetValue<string>() ?? "02";
        FramingEndBytes = settings?["endBytes"]?.GetValue<string>() ?? "03";
        FramingMaximumFrameSize = settings?["maximumFrameSize"]?.GetValue<int>() ?? 1024;
        OnPropertyChanged(nameof(IsDelimiterFramingSelected));
    }

    private void LoadLengthPrefixFraming(JsonNode? settingsNode)
    {
        JsonObject? settings = settingsNode as JsonObject;
        FramingLengthFieldOffset = settings?["lengthFieldOffset"]?.GetValue<int>() ?? 0;
        FramingLengthFieldWidth = settings?["lengthFieldWidth"]?.GetValue<int>() ?? 2;
        FramingLengthByteOrder = settings?["byteOrder"]?.GetValue<string>() ?? "bigEndian";
        FramingLengthIncludesPrefix = settings?["lengthIncludesPrefix"]?.GetValue<bool>() ?? false;
        FramingLengthMaximumFrameSize = settings?["maximumFrameSize"]?.GetValue<int>() ?? 1024 * 1024;
        OnPropertyChanged(nameof(IsLengthPrefixFramingSelected));
    }

    private void LoadTimeGapFraming(JsonNode? settingsNode)
    {
        JsonObject? settings = settingsNode as JsonObject;
        FramingGapMilliseconds = settings?["gapMilliseconds"]?.GetValue<int>() ?? 20;
        FramingTimeGapMaximumFrameSize = settings?["maximumFrameSize"]?.GetValue<int>() ?? 1024 * 1024;
        OnPropertyChanged(nameof(IsTimeGapFramingSelected));
    }

    private void LoadFixedLengthFraming(JsonNode? settingsNode)
    {
        JsonObject? settings = settingsNode as JsonObject;
        FramingFixedLength = settings?["frameLength"]?.GetValue<int>() ?? 8;
        OnPropertyChanged(nameof(IsFixedLengthFramingSelected));
    }

    private void LoadEscapedDelimiterFraming(JsonNode? settingsNode)
    {
        JsonObject? settings = settingsNode as JsonObject;
        FramingEscapedStartByte = settings?["startByte"]?.GetValue<string>() ?? "02";
        FramingEscapedEndByte = settings?["endByte"]?.GetValue<string>() ?? "03";
        FramingEscapeByte = settings?["escapeByte"]?.GetValue<string>() ?? "10";
        FramingEscapeXor = settings?["escapeXor"]?.GetValue<int>() ?? 32;
        FramingEscapedMaximumFrameSize = settings?["maximumFrameSize"]?.GetValue<int>() ?? 1024;
        OnPropertyChanged(nameof(IsEscapedDelimiterFramingSelected));
        OnPropertyChanged(nameof(IsCompositeFramingSelected));
    }

    private void LoadCompositeFraming(JsonNode? settingsNode)
    {
        JsonObject? settings = settingsNode as JsonObject;
        CompositeMaximumFrameSize = settings?["maximumFrameSize"]?.GetValue<int>() ?? 1024 * 1024;
        CompositeOutboundFrame = settings?["outboundFrame"]?.GetValue<string>() ?? string.Empty;
        foreach (StudioCompositeFrameDefinitionViewModel existing in CompositeFrameDefinitions)
            existing.Changed -= CompositeFrameDefinition_Changed;
        CompositeFrameDefinitions.Clear();
        if (settings?["frames"] is JsonArray frames)
        {
            foreach (JsonNode? node in frames)
            {
                if (node is not JsonObject item) continue;
                StudioCompositeFrameDefinitionViewModel definition = new(
                    item["name"]?.GetValue<string>() ?? string.Empty,
                    item["type"]?.GetValue<string>() ?? "frame",
                    item["priority"]?.GetValue<int>() ?? 0,
                    item["bytes"]?.GetValue<string>() ?? string.Empty,
                    item["adapter"]?.GetValue<string>() ?? "framing.length-prefix",
                    item["settings"]?.ToJsonString() ?? "{}",
                    item["startMarker"]?.GetValue<string>() ?? string.Empty,
                    item["endMarker"]?.GetValue<string>() ?? string.Empty,
                    item["maximumFrameSize"]?.GetValue<int>() ?? CompositeMaximumFrameSize);
                definition.Changed += CompositeFrameDefinition_Changed;
                CompositeFrameDefinitions.Add(definition);
            }
        }
        SelectedCompositeFrameDefinition = CompositeFrameDefinitions.FirstOrDefault();
    }

    private void CommitProtocolFields()
    {
        if (_syncingProtocolFields || SelectedProfile is null || !StringComparer.Ordinal.Equals(ProtocolAdapterId, "protocol.packet")) return;
        try
        {
            JsonObject root = JsonNode.Parse(ProfileJson) as JsonObject ?? throw new InvalidDataException("The profile must be a JSON object.");
            JsonObject protocol = root["protocol"] as JsonObject ?? throw new InvalidDataException("The profile has no protocol object.");
            JsonObject settings = protocol["settings"] as JsonObject ?? new JsonObject();
            bool namedLayoutMode = _activePacketLayoutName is not null;
            JsonArray? configuredLayouts = settings["layouts"] as JsonArray;
            JsonObject? activeLayout = namedLayoutMode
                ? configuredLayouts?.OfType<JsonObject>().FirstOrDefault(item => StringComparer.Ordinal.Equals(item["name"]?.GetValue<string>(), _activePacketLayoutName))
                : null;
            if (namedLayoutMode && activeLayout is null) throw new InvalidDataException("The selected named layout is missing from canonical profile JSON.");
            JsonArray? previousFields = namedLayoutMode ? activeLayout!["fields"] as JsonArray : settings["fields"] as JsonArray;
            Dictionary<string, JsonObject> previousByName = previousFields?.OfType<JsonObject>()
                .Where(static item => item["name"] is JsonValue)
                .GroupBy(static item => item["name"]!.GetValue<string>(), StringComparer.Ordinal)
                .ToDictionary(static group => group.Key, static group => group.First(), StringComparer.Ordinal) ?? [];
            ValidateProtocolLayout(ProtocolChecksumAlgorithm, ProtocolChecksumOffset, ProtocolChecksumWidth);
            JsonArray fields = [];
            for (int fieldIndex = 0; fieldIndex < ProtocolFields.Count; fieldIndex++)
            {
                StudioProtocolFieldViewModel field = ProtocolFields[fieldIndex];
                JsonObject item = previousByName.TryGetValue(field.NameValue, out JsonObject? matchingField)
                    ? (JsonObject)matchingField.DeepClone()
                    : fieldIndex < (previousFields?.Count ?? 0) && previousFields![fieldIndex] is JsonObject priorAtIndex
                        ? (JsonObject)priorAtIndex.DeepClone()
                        : new JsonObject();
                item["name"] = field.NameValue;
                if (field.OffsetModeValue == "sequential") item.Remove("offset");
                else item["offset"] = field.OffsetValue;
                if (field.OffsetModeValue == "absolute")
                {
                    item.Remove("offsetMode");
                    item.Remove("relativeTo");
                }
                else
                {
                    item["offsetMode"] = field.OffsetModeValue;
                    if (field.OffsetModeValue == "relative") item["relativeTo"] = field.RelativeToValue;
                    else item.Remove("relativeTo");
                }
                item["type"] = field.TypeValue;
                if (field.TypeValue is "hex" or "bytes" or "ascii") item["length"] = field.LengthValue;
                else item.Remove("length");
                if (field.SupportsPayloadLength && field.LengthModeValue == "payload") item["lengthMode"] = "payload";
                else item.Remove("lengthMode");
                if (field.TypeValue is "uint16" or "int16" or "uint32" or "int32") item["byteOrder"] = field.ByteOrderValue;
                else item.Remove("byteOrder");
                if (field.SourceValue == "payload")
                {
                    item.Remove("source");
                    item.Remove("constantValue");
                    item.Remove("lengthOf");
                }
                else if (field.SourceValue == "constant")
                {
                    item["source"] = "constant";
                    item["constantValue"] = CreateProtocolConstantValue(field);
                    item.Remove("lengthOf");
                }
                else
                {
                    item["source"] = "length";
                    item["lengthOf"] = field.LengthOfValue;
                    item.Remove("constantValue");
                }
                if (field.IsConditional)
                {
                    if (!field.SupportsCondition)
                        throw new InvalidDataException("Conditional presence requires the final fixed payload field.");
                    JsonNode? conditionValue = JsonNode.Parse(field.ConditionEqualsText);
                    if (conditionValue is null or JsonObject or JsonArray)
                        throw new InvalidDataException("Conditional field value must be a JSON scalar.");
                    item["when"] = new JsonObject { ["field"] = field.ConditionFieldValue, ["equals"] = conditionValue?.DeepClone() };
                }
                else
                {
                    item.Remove("when");
                }
                fields.Add(item);
            }
            if (namedLayoutMode)
            {
                StudioPacketLayoutViewModel layout = _activePacketLayout ?? throw new InvalidDataException("The active packet layout is unavailable.");
                if (string.IsNullOrWhiteSpace(layout.NameValue) || layout.NameValue.Length > 128
                    || PacketLayouts.Count(item => StringComparer.Ordinal.Equals(item.NameValue, layout.NameValue)) != 1
                    || !StudioPacketLayoutViewModel.Directions.Contains(layout.DirectionValue, StringComparer.Ordinal))
                    throw new InvalidDataException("Layout names must be unique and non-empty; direction must be request, response, or both.");
                JsonNode? discriminatorValue = JsonNode.Parse(layout.DiscriminatorValueJsonValue);
                using JsonDocument discriminatorDocument = JsonDocument.Parse(discriminatorValue?.ToJsonString() ?? "null");
                JsonValueKind discriminatorKind = discriminatorDocument.RootElement.ValueKind;
                JsonNode validDiscriminatorValue = discriminatorValue ?? throw new InvalidDataException("Layout discriminator must be a JSON scalar.");
                if (discriminatorKind is not (JsonValueKind.Number or JsonValueKind.String) || string.IsNullOrWhiteSpace(layout.DiscriminatorFieldValue)
                    || !ProtocolFields.Any(field => StringComparer.Ordinal.Equals(field.NameValue, layout.DiscriminatorFieldValue)))
                    throw new InvalidDataException("Layout discriminator must be a JSON scalar referencing a field in this layout.");
                activeLayout!["name"] = layout.NameValue;
                activeLayout["direction"] = layout.DirectionValue;
                activeLayout["discriminator"] = new JsonObject { ["field"] = layout.DiscriminatorFieldValue, ["value"] = validDiscriminatorValue.DeepClone() };
                activeLayout["fields"] = fields;
                layout.FieldsJsonValue = fields.ToJsonString();
                if (settings.ContainsKey("packetLength") || ProtocolFields.Any(static packetField => packetField.LengthModeValue == "payload" || packetField.OffsetModeValue == "endRelative") || ProtocolChecksumOffsetMode == "endRelative")
                {
                    activeLayout["packetLength"] = ProtocolPacketLength;
                    layout.PacketLengthValue = ProtocolPacketLength;
                    _configuredProtocolPacketLength = ProtocolPacketLength;
                }
                _activePacketLayoutName = layout.NameValue;
            }
            else
            {
                settings["fields"] = fields;
                if (settings.ContainsKey("packetLength") || ProtocolFields.Any(static packetField => packetField.LengthModeValue == "payload" || packetField.OffsetModeValue == "endRelative") || ProtocolChecksumOffsetMode == "endRelative")
                    settings["packetLength"] = ProtocolPacketLength;
            }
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
            ProtocolDesignerStatus = namedLayoutMode
                ? $"Layout '{SelectedPacketLayout?.NameValue}' and its {ProtocolFields.Count} field(s) synchronized to the canonical profile JSON."
                : $"{ProtocolFields.Count} field(s) synchronized to the canonical profile JSON.";
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException or InvalidDataException or ArgumentException)
        {
            ProtocolDesignerStatus = $"Fields not saved to JSON: {exception.Message}";
        }
        finally { _syncingProtocolFields = false; }
    }

    private void ValidateProtocolLayout(string checksumAlgorithm, int checksumOffset, int customChecksumWidth)
    {
        if (ProtocolFields.Count == 0)
            throw new InvalidDataException("A packet layout must contain at least one field.");
        HashSet<string> names = new(StringComparer.Ordinal);
        List<(int Start, int End, string Name)> ranges = [];
        Dictionary<string, int> resolvedOffsets = ResolveProtocolFieldOffsets(EstimateProtocolPacketLength());
        foreach (StudioProtocolFieldViewModel field in ProtocolFields)
        {
            if (string.IsNullOrWhiteSpace(field.NameValue) || !names.Add(field.NameValue))
                throw new InvalidDataException("Packet field names must be non-empty and unique.");
            int resolvedOffset = resolvedOffsets.GetValueOrDefault(field.NameValue, -1);
            if (!StudioProtocolFieldViewModel.Types.Contains(field.TypeValue, StringComparer.Ordinal) || resolvedOffset is < 0 or > 1_048_575)
                throw new InvalidDataException($"Packet field '{field.NameValue}' has an unsupported type or offset.");
            if (!StudioProtocolFieldViewModel.Sources.Contains(field.SourceValue, StringComparer.Ordinal))
                throw new InvalidDataException($"Packet field '{field.NameValue}' has an unsupported value source.");
            long fieldEnd = (long)resolvedOffset + field.EncodedLength;
            if (field.EncodedLength < 1 || fieldEnd > 1_048_576)
                throw new InvalidDataException($"Packet field '{field.NameValue}' must end within the 1 MiB packet limit.");
            ranges.Add((resolvedOffset, (int)fieldEnd, field.NameValue));
            if (field.SourceValue == "constant") _ = CreateProtocolConstantValue(field);
            if (field.SourceValue == "length")
            {
                if (field.TypeValue is not ("uint8" or "uint16" or "uint32") || string.IsNullOrWhiteSpace(field.LengthOfValue))
                    throw new InvalidDataException($"Length field '{field.NameValue}' requires an unsigned integer type and a target field.");
                StudioProtocolFieldViewModel target = ProtocolFields.FirstOrDefault(candidate => StringComparer.Ordinal.Equals(candidate.NameValue, field.LengthOfValue))
                    ?? throw new InvalidDataException($"Length field '{field.NameValue}' references an unknown target.");
                int maximum = field.TypeValue switch { "uint8" => byte.MaxValue, "uint16" => ushort.MaxValue, _ => int.MaxValue };
                if (ReferenceEquals(target, field) || target.EncodedLength > maximum)
                    throw new InvalidDataException($"Length field '{field.NameValue}' cannot represent the selected target field.");
            }
            if (field.IsConditional)
            {
                int fieldIndex = ProtocolFields.IndexOf(field);
                int conditionIndex = ProtocolFields.ToList().FindIndex(candidate => StringComparer.Ordinal.Equals(candidate.NameValue, field.ConditionFieldValue));
                if (!field.SupportsCondition || conditionIndex < 0 || conditionIndex >= fieldIndex || ProtocolFields[conditionIndex].SourceValue != "payload")
                    throw new InvalidDataException($"Conditional field '{field.NameValue}' must reference an earlier payload field.");
                JsonNode? conditionValue = JsonNode.Parse(field.ConditionEqualsText);
                if (conditionValue is null or JsonObject or JsonArray)
                    throw new InvalidDataException($"Conditional field '{field.NameValue}' requires a JSON scalar comparison value.");
            }
        }

        if (!StringComparer.Ordinal.Equals(checksumAlgorithm, "None"))
        {
            int width = GetProtocolChecksumWidth(checksumAlgorithm, customChecksumWidth);
            if (width < 1 || checksumOffset is < 0 or > 1_048_575 || (long)checksumOffset + width > 1_048_576)
                throw new InvalidDataException("Checksum settings have an unsupported algorithm or exceed the 1 MiB packet limit.");
            int resolvedChecksumOffset = ProtocolChecksumOffsetMode == "endRelative"
                ? ProtocolPacketLength - checksumOffset - width : checksumOffset;
            if (resolvedChecksumOffset < 0 || (long)resolvedChecksumOffset + width > 1_048_576)
                throw new InvalidDataException("Checksum position is outside the packet length.");
            ranges.Add((resolvedChecksumOffset, resolvedChecksumOffset + width, "checksum"));
        }

        (int Start, int End, string Name)[] ordered = ranges.OrderBy(static range => range.Start).ToArray();
        for (int index = 1; index < ordered.Length; index++)
            if (ordered[index].Start < ordered[index - 1].End)
                throw new InvalidDataException($"Packet fields '{ordered[index - 1].Name}' and '{ordered[index].Name}' overlap.");
    }

    private int EstimateProtocolPacketLength()
    {
        Dictionary<string, int> baseOffsets = ResolveProtocolFieldOffsets(_configuredProtocolPacketLength, includeEndRelative: false);
        long baseEnd = ProtocolFields
            .Where(static field => field.OffsetModeValue != "endRelative")
            .Select(field => (long)baseOffsets.GetValueOrDefault(field.NameValue, -1) + field.EncodedLength)
            .DefaultIfEmpty(0)
            .Max();
        long estimate = Math.Max(_configuredProtocolPacketLength, baseEnd);
        foreach (StudioProtocolFieldViewModel field in ProtocolFields.Where(static field => field.OffsetModeValue == "endRelative"))
            estimate = Math.Max(estimate, baseEnd + field.OffsetValue + field.EncodedLength);
        if (HasProtocolChecksum && ProtocolChecksumOffsetMode == "endRelative")
            estimate = Math.Max(estimate, baseEnd + ProtocolChecksumOffset + GetProtocolChecksumWidth(ProtocolChecksumAlgorithm, ProtocolChecksumWidth));
        return (int)Math.Clamp(estimate, 0, 1_048_576);
    }

    private Dictionary<string, int> ResolveProtocolFieldOffsets(int declaredPacketLength, bool includeEndRelative = true)
    {
        Dictionary<string, int> offsets = new(StringComparer.Ordinal);
        int sequentialEnd = 0;
        foreach (StudioProtocolFieldViewModel field in ProtocolFields)
        {
            int offset = field.OffsetModeValue switch
            {
                "absolute" => field.OffsetValue,
                "sequential" => sequentialEnd,
                "relative" when offsets.TryGetValue(field.RelativeToValue, out int anchor) => checked(anchor + ProtocolFields.First(candidate => StringComparer.Ordinal.Equals(candidate.NameValue, field.RelativeToValue)).EncodedLength + field.OffsetValue),
                "relative" => -1,
                "endRelative" when includeEndRelative && declaredPacketLength > 0 => checked(declaredPacketLength - field.OffsetValue - field.EncodedLength),
                "endRelative" => -1,
                _ => -1
            };
            offsets[field.NameValue] = offset;
            if (offset >= 0) sequentialEnd = Math.Max(sequentialEnd, checked(offset + field.EncodedLength));
        }
        return offsets;
    }

    private static JsonNode CreateProtocolConstantValue(StudioProtocolFieldViewModel field)
    {
        try
        {
            if (field.TypeValue is "ascii" or "hex" or "bytes")
            {
                int encodedLength = field.TypeValue switch
                {
                    "ascii" => Encoding.GetEncoding(20127, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback).GetByteCount(field.ConstantValueText),
                    "hex" => Convert.FromHexString(field.ConstantValueText).Length,
                    _ => Convert.FromBase64String(field.ConstantValueText).Length
                };
                if (encodedLength != field.EncodedLength)
                    throw new InvalidDataException($"Constant field '{field.NameValue}' must encode exactly {field.EncodedLength} bytes.");
                return JsonValue.Create(field.ConstantValueText)!;
            }

            using JsonDocument constant = JsonDocument.Parse(field.ConstantValueText);
            if (constant.RootElement.ValueKind != JsonValueKind.Number || !constant.RootElement.TryGetDecimal(out decimal number))
                throw new InvalidDataException($"Constant field '{field.NameValue}' requires an integer value for type '{field.TypeValue}'.");
            (decimal Minimum, decimal Maximum) bounds = field.TypeValue switch
            {
                "uint8" => (byte.MinValue, byte.MaxValue),
                "int8" => (sbyte.MinValue, sbyte.MaxValue),
                "uint16" => (ushort.MinValue, ushort.MaxValue),
                "int16" => (short.MinValue, short.MaxValue),
                "uint32" => (uint.MinValue, uint.MaxValue),
                "int32" => (int.MinValue, int.MaxValue),
                _ => throw new InvalidDataException($"Constant field '{field.NameValue}' has an unsupported type.")
            };
            if (decimal.Truncate(number) != number || number < bounds.Minimum || number > bounds.Maximum)
                throw new InvalidDataException($"Constant field '{field.NameValue}' is outside the range for '{field.TypeValue}'.");
            return JsonNode.Parse(decimal.Truncate(number).ToString("0", CultureInfo.InvariantCulture))!;
        }
        catch (Exception exception) when (exception is FormatException or JsonException or EncoderFallbackException)
        {
            throw new InvalidDataException($"Constant field '{field.NameValue}' has an invalid value for '{field.TypeValue}'.", exception);
        }
    }

    private static int GetProtocolChecksumWidth(string algorithm, int customWidth) => algorithm switch
    {
        "sum8" or "xor8" => 1,
        "crc16-modbus" => 2,
        "crc32-iso" => 4,
        "crc" when customWidth is 8 or 16 or 32 => customWidth / 8,
        _ => 0
    };

    /// <summary>Creates a new workspace document at a selected path.</summary>
    [RelayCommand]
    private async Task NewAsync(CancellationToken cancellationToken)
    {
        string? path = await _dialogs.SaveWorkspaceAsync(Document?.Root, cancellationToken).ConfigureAwait(true);
        if (path is null) return;
        Document = _store.Create(path);
        WorkspaceJson = Document.Json;
        Profiles.Clear();
        Diagnostics.Clear();
        SelectedProfile = null;
        Status = "New workspace created. Add simulator profile references in the JSON editor.";
    }

    /// <summary>Adds a graphical starter simulator profile to the open workspace without writing until Save.</summary>
    [RelayCommand]
    private async Task AddSimulatorAsync(CancellationToken cancellationToken)
    {
        if (Document is null) { Status = "Open or create a workspace before adding a simulator."; return; }
        if (Session is not null) { Status = "Stop the active simulation before changing workspace simulators."; return; }

        StudioNewSimulatorRequest? request = await _dialogs.CreateSimulatorProfileAsync(cancellationToken).ConfigureAwait(true);
        if (request is null) return;
        string name = request.Name.Trim();
        string transport = request.Transport;
        if (name.Length is 0 or > 100 || transport is not ("HTTP" or "Serial"))
        {
            Status = "Enter a simulator name up to 100 characters and select HTTP or Serial.";
            return;
        }

        try
        {
            JsonObject workspace = JsonNode.Parse(WorkspaceJson) as JsonObject
                ?? throw new InvalidDataException("Workspace JSON must have an object root.");
            JsonArray simulators = workspace["simulators"] as JsonArray
                ?? throw new InvalidDataException("Workspace JSON must declare a simulators array.");
            string stem = CreateSimulatorSlug(name);
            string id = stem;
            int suffix = 2;
            HashSet<string> existingIds = Profiles.Select(GetProfileId).ToHashSet(StringComparer.Ordinal);
            while (existingIds.Contains(id)) id = $"{stem}-{suffix++}";

            string reference = id + ".json";
            if (Profiles.Any(profile => StringComparer.OrdinalIgnoreCase.Equals(profile.Reference, reference)))
                throw new InvalidDataException($"A profile reference named '{reference}' already exists.");

            JsonObject profileJson = CreateSimulatorProfile(id, name, transport);
            JsonObject simulatorReference = new() { ["profile"] = reference, ["enabled"] = true };
            simulators.Add(simulatorReference);
            WorkspaceProfileDocument profile = new(reference, Path.Combine(Document.Root, reference), profileJson.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
            Profiles.Add(profile);
            WorkspaceJson = workspace.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
            SelectedProfile = profile;
            ProfileJson = profile.Json;
            Status = $"Added {transport} simulator '{name}'. Save the workspace to write its profile.";
        }
        catch (Exception exception) when (exception is JsonException or InvalidDataException or ArgumentException)
        {
            Status = exception.Message;
        }
    }

    /// <summary>Stages an external simulator profile as a workspace-owned copy and adds its workspace reference.</summary>
    [RelayCommand(CanExecute = nameof(CanImportSimulatorProfile))]
    private async Task ImportSimulatorProfileAsync(CancellationToken cancellationToken)
    {
        if (Document is null) { Status = "Open or create a workspace before importing a simulator profile."; return; }
        if (Session is not null) { Status = "Stop the active simulation before importing a simulator profile."; return; }
        string? sourcePath = await _dialogs.OpenSimulatorProfileAsync(Document.Root, cancellationToken).ConfigureAwait(true);
        if (sourcePath is null) return;

        try
        {
            string json = await _store.ReadSimulatorProfileForImportAsync(sourcePath, cancellationToken).ConfigureAwait(true);
            using JsonDocument profileDocument = JsonDocument.Parse(json);
            string profileId = profileDocument.RootElement.GetProperty("id").GetString()!;
            if (Profiles.Any(profile => StringComparer.Ordinal.Equals(GetProfileId(profile), profileId)))
                throw new InvalidDataException($"A simulator with ID '{profileId}' is already in this workspace. Change the imported profile ID before importing it.");

            JsonObject workspace = JsonNode.Parse(WorkspaceJson) as JsonObject
                ?? throw new InvalidDataException("Workspace JSON must have an object root.");
            JsonArray simulators = workspace["simulators"] as JsonArray
                ?? throw new InvalidDataException("Workspace JSON must declare a simulators array.");

            string stem = CreateSimulatorSlug(Path.GetFileNameWithoutExtension(sourcePath));
            if (stem.Length == 0) stem = CreateSimulatorSlug(profileId);
            HashSet<string> references = Profiles.Select(profile => profile.Reference).ToHashSet(StringComparer.OrdinalIgnoreCase);
            string reference = stem + ".json";
            int suffix = 2;
            while (references.Contains(reference) || File.Exists(Path.Combine(Document.Root, reference)))
                reference = $"{stem}-{suffix++}.json";

            WorkspaceProfileDocument imported = new(reference, Path.Combine(Document.Root, reference), json);
            simulators.Add(new JsonObject { ["profile"] = reference, ["enabled"] = true });
            Profiles.Add(imported);
            WorkspaceJson = workspace.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
            SelectedProfile = imported;
            ProfileJson = imported.Json;
            Status = $"Imported '{Path.GetFileName(sourcePath)}' as '{reference}'. Save the workspace to copy the profile into its folder.";
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException or JsonException or ArgumentException)
        {
            Status = $"Simulator profile import failed: {exception.Message}";
        }
    }

    private static JsonObject CreateSimulatorProfile(string id, string name, string transport) => new()
    {
        ["$schema"] = "../schemas/simulator-profile.schema.json",
        ["schemaVersion"] = "1.0",
        ["enabled"] = true,
        ["id"] = id,
        ["name"] = name,
        ["transport"] = transport == "HTTP"
            ? new JsonObject { ["plugin"] = "transport.http", ["settings"] = new JsonObject { ["host"] = "127.0.0.1", ["port"] = 0 } }
            : new JsonObject
            {
                ["plugin"] = "transport.serial",
                ["settings"] = new JsonObject { ["portMode"] = "virtual", ["baudRate"] = 9600, ["dataBits"] = 8, ["parity"] = "None", ["stopBits"] = "One", ["handshake"] = "None" },
                ["virtualPort"] = new JsonObject { ["plugin"] = "auto", ["requiredCapabilities"] = new JsonObject { ["dynamicAllocation"] = true }, ["settings"] = new JsonObject { ["clientPort"] = "auto", ["simulatorPort"] = "auto", ["deleteOnDispose"] = true } }
            },
        ["protocol"] = new JsonObject { ["plugin"] = transport == "HTTP" ? "protocol.http" : "protocol.binary" },
        ["behavior"] = new JsonObject { ["plugin"] = "behavior.generic", ["initialState"] = "Ready", ["states"] = new JsonArray("Ready"), ["variables"] = new JsonObject() },
        ["rules"] = new JsonArray()
    };

    private static string CreateSimulatorSlug(string name)
    {
        StringBuilder slug = new();
        foreach (char character in name.ToLowerInvariant())
        {
            if (char.IsAsciiLetterOrDigit(character)) slug.Append(character);
            else if (slug.Length > 0 && slug[^1] != '-') slug.Append('-');
        }
        string value = slug.ToString().Trim('-');
        return value.Length == 0 ? "simulator" : value;
    }

    /// <summary>Stages a copy of the selected profile and a workspace reference without writing until Save.</summary>
    [RelayCommand(CanExecute = nameof(CanCloneProfile))]
    private void CloneSelectedProfile()
    {
        if (!CanCloneProfile || Document is null || SelectedProfile is null) return;
        try
        {
            string sourceReference = SelectedProfile.Reference;
            JsonObject profileJson = JsonNode.Parse(ProfileJson) as JsonObject
                ?? throw new InvalidDataException("The selected simulator profile must be a JSON object.");
            string sourceId = profileJson["id"]?.GetValue<string>()
                ?? throw new InvalidDataException("The selected simulator profile needs an ID before it can be cloned.");
            string idStem = sourceId + "-copy";
            string cloneId = idStem;
            int idSuffix = 2;
            HashSet<string> existingIds = Profiles.Select(GetProfileId).ToHashSet(StringComparer.Ordinal);
            while (existingIds.Contains(cloneId)) cloneId = $"{idStem}-{idSuffix++}";
            profileJson["id"] = cloneId;
            if (profileJson["name"] is JsonValue nameValue && nameValue.TryGetValue(out string? sourceName) && !string.IsNullOrWhiteSpace(sourceName))
                profileJson["name"] = $"{sourceName} copy";

            string referenceStem = Path.GetFileNameWithoutExtension(SelectedProfile.Reference) + "-copy";
            HashSet<string> existingReferences = Profiles.Select(profile => profile.Reference).ToHashSet(StringComparer.OrdinalIgnoreCase);
            string reference = referenceStem + ".json";
            int referenceSuffix = 2;
            while (existingReferences.Contains(reference) || File.Exists(Path.Combine(Document.Root, reference)))
                reference = $"{referenceStem}-{referenceSuffix++}.json";

            JsonObject workspace = JsonNode.Parse(WorkspaceJson) as JsonObject
                ?? throw new InvalidDataException("Workspace JSON must have an object root.");
            JsonArray simulators = workspace["simulators"] as JsonArray
                ?? throw new InvalidDataException("Workspace JSON must declare a simulators array.");
            JsonObject simulatorReference = simulators.OfType<JsonObject>()
                .FirstOrDefault(item => StringComparer.Ordinal.Equals(item["profile"]?.GetValue<string>(), sourceReference)) is { } sourceReferenceNode
                ? (JsonObject)sourceReferenceNode.DeepClone() : new JsonObject { ["enabled"] = true };
            simulatorReference["profile"] = reference;
            simulatorReference["enabled"] ??= true;
            simulators.Add(simulatorReference);

            WorkspaceProfileDocument clone = new(reference, Path.Combine(Document.Root, reference),
                profileJson.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
            Profiles.Add(clone);
            WorkspaceJson = workspace.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
            SelectedProfile = clone;
            ProfileJson = clone.Json;
            Status = $"Cloned '{sourceReference}' as '{reference}'. Save the workspace to write the copy.";
        }
        catch (Exception exception) when (exception is JsonException or InvalidDataException or ArgumentException or InvalidOperationException)
        { Status = $"Profile clone failed: {exception.Message}"; }
    }

    /// <summary>Saves workspace and all edited profile documents atomically per file.</summary>
    [RelayCommand]
    private async Task SaveAsync(CancellationToken cancellationToken)
    {
        _lastSaveSucceeded = false;
        OnPropertyChanged(nameof(LastSaveSucceeded));
        if (Document is null) { Status = "Open or create a workspace before saving."; return; }
        bool keepWorkspaceJsonEditorSelected = IsWorkspaceJsonEditorSelected;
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
                _savingProfileSnapshot = true;
                try { SelectedProfile = updated; }
                finally { _savingProfileSnapshot = false; }
            }
            Document = Document with { Profiles = [.. Profiles] };
            await _store.SaveAsync(Document, cancellationToken).ConfigureAwait(true);
            if (keepWorkspaceJsonEditorSelected) IsWorkspaceJsonEditorSelected = true;
            _lastSaveSucceeded = true;
            OnPropertyChanged(nameof(LastSaveSucceeded));
            Status = $"Saved {Path.GetFileName(Document.FullPath)}.";
        }
        catch (Exception exception) when (exception is JsonException or IOException or InvalidDataException or UnauthorizedAccessException)
        {
            Status = exception.Message;
        }
    }

    /// <summary>Validates the portable structure and serial settings of an isolated Serial editor draft.</summary>
    public IReadOnlyList<string> ValidateSerialEditorDraft(JsonElement draft)
    {
        List<string> diagnostics = [];
        if (draft.ValueKind != JsonValueKind.Object)
            return ["A simulator profile must have a JSON object root."];

        if (!draft.TryGetProperty("transport", out JsonElement transport) || transport.ValueKind != JsonValueKind.Object)
            return ["The profile must declare a transport object."];
        if (!transport.TryGetProperty("plugin", out JsonElement plugin) || plugin.ValueKind != JsonValueKind.String ||
            !StringComparer.Ordinal.Equals(plugin.GetString(), "transport.serial"))
            return ["The selected profile must use transport.serial."];
        if (!transport.TryGetProperty("settings", out JsonElement settings) || settings.ValueKind != JsonValueKind.Object)
            return ["Serial transport settings must be a JSON object."];

        if (!settings.TryGetProperty("portMode", out JsonElement modeValue) || modeValue.ValueKind != JsonValueKind.String ||
            !SerialPortModes.Contains(modeValue.GetString(), StringComparer.Ordinal))
            diagnostics.Add("Port mode must be physical or virtual.");
        else if (StringComparer.Ordinal.Equals(modeValue.GetString(), "physical") &&
                 (!settings.TryGetProperty("portName", out JsonElement portName) || portName.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(portName.GetString())))
            diagnostics.Add("Physical mode requires a non-empty port name.");

        if (!settings.TryGetProperty("baudRate", out JsonElement baud) || !baud.TryGetInt32(out int baudRate) || baudRate is < 1 or > 12000000)
            diagnostics.Add("Baud rate must be between 1 and 12,000,000.");
        if (!settings.TryGetProperty("dataBits", out JsonElement bits) || !bits.TryGetInt32(out int dataBits) || dataBits is < 5 or > 8)
            diagnostics.Add("Data bits must be between 5 and 8.");
        ValidateSerialOption(settings, "parity", SerialParities, diagnostics);
        ValidateSerialOption(settings, "stopBits", SerialStopBits, diagnostics);
        ValidateSerialOption(settings, "handshake", SerialHandshakes, diagnostics);
        ValidateOptionalSerialInt(settings, "readTimeoutMs", 0, 600000, diagnostics);
        ValidateOptionalSerialInt(settings, "writeTimeoutMs", 0, 600000, diagnostics);
        ValidateOptionalSerialInt(settings, "readBufferSize", 1, 65536, diagnostics);
        ValidateOptionalSerialInt(settings, "maximumWriteBytes", 1, 67108864, diagnostics);
        ValidateOptionalSerialInt(settings, "queueCapacity", 1, 8192, diagnostics);
        ValidateOptionalSerialBoolean(settings, "dtrEnable", diagnostics);
        ValidateOptionalSerialBoolean(settings, "rtsEnable", diagnostics);
        if (settings.TryGetProperty("rtsEnable", out JsonElement rts) && rts.ValueKind is JsonValueKind.True or JsonValueKind.False &&
            settings.TryGetProperty("handshake", out JsonElement handshake) && handshake.ValueKind == JsonValueKind.String &&
            handshake.GetString() is "RequestToSend" or "RequestToSendXOnXOff")
            diagnostics.Add("rtsEnable cannot be set when handshake controls RTS.");
        return diagnostics;
    }

    private static void ValidateSerialOption(JsonElement settings, string name, IReadOnlyList<string> supported, ICollection<string> diagnostics)
    {
        if (!settings.TryGetProperty(name, out JsonElement value) || value.ValueKind != JsonValueKind.String ||
            !supported.Contains(value.GetString(), StringComparer.Ordinal))
            diagnostics.Add($"Serial {name} must be one of: {string.Join(", ", supported)}.");
    }

    private static void ValidateOptionalSerialInt(JsonElement settings, string name, int minimum, int maximum, ICollection<string> diagnostics)
    {
        if (settings.TryGetProperty(name, out JsonElement value) &&
            (value.ValueKind != JsonValueKind.Number || !value.TryGetInt32(out int result) || result < minimum || result > maximum))
            diagnostics.Add($"Serial {name} must be an integer between {minimum} and {maximum}.");
    }

    private static void ValidateOptionalSerialBoolean(JsonElement settings, string name, ICollection<string> diagnostics)
    {
        if (settings.TryGetProperty(name, out JsonElement value) && value.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            diagnostics.Add($"Serial {name} must be a boolean.");
    }

    /// <summary>Runs schema and semantic validation before any runtime endpoint is allocated.</summary>
    [RelayCommand]
    private async Task ValidateAsync(CancellationToken cancellationToken)
    {
        if (Document is null) { Status = "Open a workspace before validation."; ValidationStatus = "Open a workspace before validation."; return; }
        await SaveAsync(cancellationToken).ConfigureAwait(true);
        if (!_lastSaveSucceeded) { ValidationStatus = "Validation did not run because the workspace could not be saved."; return; }
        try
        {
            WorkspaceValidationResult result = await _validator.ValidateAsync(Document.FullPath, cancellationToken).ConfigureAwait(true);
            Diagnostics.Clear();
            foreach (Diagnostic diagnostic in result.Diagnostics) Diagnostics.Add(diagnostic);
            _validationHasRun = true;
            ValidationStatus = result.IsValid
                ? "Validation passed. No errors were found."
                : $"Validation completed with {Diagnostics.Count} diagnostic(s).";
            Status = result.IsValid ? "Workspace is valid. No runtime resources were allocated." : $"Workspace has {Diagnostics.Count} validation diagnostic(s).";
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or JsonException or UnauthorizedAccessException)
        {
            _validationHasRun = false;
            ValidationStatus = $"Validation failed: {exception.Message}";
            Status = exception.Message;
        }
    }

    /// <summary>Saves current edits, selects the requested profile and validates it through workspace loading.</summary>
    [RelayCommand]
    private async Task ValidateProfileAsync(WorkspaceProfileDocument? profile, CancellationToken cancellationToken)
    {
        if (profile is null || Document is null) return;
        await SaveAsync(cancellationToken).ConfigureAwait(true);
        if (!_lastSaveSucceeded) return;
        SelectedProfile = Profiles.FirstOrDefault(item => StringComparer.Ordinal.Equals(item.Reference, profile.Reference));
        if (SelectedProfile is null) return;
        await ValidateAsync(cancellationToken).ConfigureAwait(true);
        Status = Diagnostics.Any(diagnostic => diagnostic.Severity == SimuKit.Abstractions.Diagnostics.DiagnosticSeverity.Error)
            ? $"Workspace validation for '{SelectedProfile.Reference}' found {Diagnostics.Count} diagnostic(s)."
            : $"'{SelectedProfile.Reference}' is valid as part of the workspace.";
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
            SelectedSimulator = Session.Simulators.FirstOrDefault();
            Status = $"Session {Session.SessionId:D} is ready with {Session.Simulators.Length} simulator(s).";
            _runtimeRefresh = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            _ = RefreshRuntimeAsync(_runtimeRefresh.Token);
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException or SimuKitConfigurationException or OperationCanceledException)
        {
            Status = exception.Message;
        }
    }

    /// <summary>Starts only the selected configured simulator, creating a one-simulator-active session when needed.</summary>
    [RelayCommand(CanExecute = nameof(CanStartSelectedSimulator))]
    private async Task StartSelectedSimulatorAsync(CancellationToken cancellationToken)
    {
        StudioDashboardSimulatorViewModel? selected = SelectedDashboardSimulator;
        if (selected is not { IsEnabled: true, IsRunning: false }) return;
        IsSimulatorLifecycleBusy = true;
        try
        {
            if (Session is null)
            {
                if (Document is null) { Status = "Open a workspace before starting a simulator."; return; }
                await ValidateAsync(cancellationToken).ConfigureAwait(true);
                if (!_lastSaveSucceeded || Diagnostics.Any(diagnostic => diagnostic.Severity == SimuKit.Abstractions.Diagnostics.DiagnosticSeverity.Error)) return;
                Session = await _simulation.StartSimulatorSessionAsync(Document.FullPath, selected.Id, cancellationToken).ConfigureAwait(true);
                _runtimeRefresh = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                _ = RefreshRuntimeAsync(_runtimeRefresh.Token);
            }
            else
            {
                await _simulation.StartSimulatorAsync(selected.Id, cancellationToken).ConfigureAwait(true);
                Session = _simulation.GetSnapshot();
            }
            SelectedSimulator = Session?.Simulators.FirstOrDefault(simulator => StringComparer.Ordinal.Equals(simulator.Id, selected.Id));
            RefreshDashboardSimulators();
            Status = $"Simulator '{selected.Name}' started.";
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException or SimuKitConfigurationException or OperationCanceledException)
        {
            Status = exception.Message;
        }
        finally { IsSimulatorLifecycleBusy = false; }
    }

    /// <summary>Stops only the selected simulator and keeps the rest of the session running.</summary>
    [RelayCommand(CanExecute = nameof(CanStopSelectedSimulator))]
    private async Task StopSelectedSimulatorAsync(CancellationToken cancellationToken)
    {
        StudioDashboardSimulatorViewModel? selected = SelectedDashboardSimulator;
        if (selected is not { IsRunning: true }) return;
        IsSimulatorLifecycleBusy = true;
        try
        {
            await _simulation.StopSimulatorAsync(selected.Id, cancellationToken).ConfigureAwait(true);
            Session = _simulation.GetSnapshot();
            SelectedSimulator = Session?.Simulators.FirstOrDefault(simulator => StringComparer.Ordinal.Equals(simulator.Id, selected.Id));
            RefreshDashboardSimulators();
            Status = $"Simulator '{selected.Name}' stopped and its endpoint released.";
        }
        catch (Exception exception) when (exception is InvalidOperationException or OperationCanceledException)
        {
            Status = exception.Message;
        }
        finally { IsSimulatorLifecycleBusy = false; }
    }

    /// <summary>Starts or stops the simulator represented by an inventory row.</summary>
    [RelayCommand(CanExecute = nameof(CanToggleSimulator))]
    private async Task ToggleSimulatorAsync(StudioDashboardSimulatorViewModel? simulator, CancellationToken cancellationToken)
    {
        if (simulator is null) return;
        SelectedDashboardSimulator = DashboardSimulators.FirstOrDefault(row => StringComparer.Ordinal.Equals(row.Id, simulator.Id));
        if (simulator.IsRunning)
            await StopSelectedSimulatorAsync(cancellationToken).ConfigureAwait(true);
        else
            await StartSelectedSimulatorAsync(cancellationToken).ConfigureAwait(true);
    }

    /// <summary>Stops and disposes the current simulation session.</summary>
    [RelayCommand]
    private async Task StopAsync(CancellationToken cancellationToken)
    {
        _runtimeRefresh?.Cancel();
        await _simulation.StopAsync(cancellationToken).ConfigureAwait(true);
        Session = null;
        SelectedSimulator = null;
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
        if (SelectedSimulator is null) return;
        string? eventId = SelectedEventId ?? SelectedSimulator.Events.FirstOrDefault();
        if (eventId is null) return;
        try
        {
            string simulatorId = SelectedSimulator.Id;
            if (!TryComposeLiveEventParameters(out string parameters, out string? error))
            { Status = error!; return; }
            EventParametersJson = parameters;
            await _simulation.TriggerEventAsync(simulatorId, eventId, EventParametersJson, cancellationToken).ConfigureAwait(true);
            Session = _simulation.GetSnapshot();
            SelectedSimulator = Session?.Simulators.FirstOrDefault(simulator => simulator.Id == simulatorId);
            Status = $"Triggered event '{eventId}' on '{simulatorId}'.";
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
        if (SelectedSimulator is null) return;
        try
        {
            string simulatorId = SelectedSimulator.Id;
            await _simulation.SetVariableAsync(simulatorId, VariableName, VariableValueJson, cancellationToken).ConfigureAwait(true);
            Session = _simulation.GetSnapshot();
            SelectedSimulator = Session?.Simulators.FirstOrDefault(simulator => simulator.Id == simulatorId);
            Status = $"Updated variable '{VariableName}'.";
        }
        catch (Exception exception) when (exception is JsonException or ArgumentException or InvalidOperationException or KeyNotFoundException)
        {
            Status = exception.Message;
        }
    }

    /// <summary>Resets a simulator in the active session and refreshes its displayed state.</summary>
    [RelayCommand]
    private async Task ResetSimulatorAsync(string? simulatorId, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(simulatorId) || Session is null) return;
        try
        {
            await _simulation.ResetSimulatorAsync(simulatorId, cancellationToken).ConfigureAwait(true);
            Session = _simulation.GetSnapshot();
            SelectedSimulator = Session?.Simulators.FirstOrDefault(simulator => simulator.Id == simulatorId);
            Status = $"Reset simulator '{simulatorId}'.";
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or KeyNotFoundException)
        {
            Status = exception.Message;
        }
    }

    /// <summary>Toggles a declared fault on the selected runtime simulator.</summary>
    [RelayCommand]
    private async Task ToggleFaultAsync(StudioFaultSnapshot? fault, CancellationToken cancellationToken)
    {
        if (SelectedSimulator is null || fault is null) return;
        await SetRuntimeFaultAsync(fault.Id, !fault.Enabled, cancellationToken).ConfigureAwait(true);
    }

    /// <summary>Activates a declared fault in the current runtime without changing the saved profile.</summary>
    [RelayCommand]
    private async Task ActivateRuntimeFaultAsync(StudioFaultDefinitionViewModel? fault, CancellationToken cancellationToken)
    {
        if (SelectedSimulator is null || fault is null) return;
        await SetRuntimeFaultAsync(fault.Id, true, cancellationToken).ConfigureAwait(true);
    }

    /// <summary>Clears a declared fault from the current runtime while preserving its saved definition.</summary>
    [RelayCommand]
    private async Task ClearRuntimeFaultAsync(StudioFaultDefinitionViewModel? fault, CancellationToken cancellationToken)
    {
        if (SelectedSimulator is null || fault is null) return;
        await SetRuntimeFaultAsync(fault.Id, false, cancellationToken).ConfigureAwait(true);
    }

    /// <summary>Clears every active runtime fault on the selected simulator without altering profile definitions.</summary>
    [RelayCommand]
    private async Task ClearSelectedSimulatorFaultsAsync(CancellationToken cancellationToken)
    {
        if (SelectedSimulator is null) return;
        string[] activeFaultIds = SelectedSimulator.Faults.Where(fault => fault.Enabled).Select(fault => fault.Id).ToArray();
        foreach (string faultId in activeFaultIds)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!await SetRuntimeFaultAsync(faultId, false, cancellationToken).ConfigureAwait(true)) return;
        }
        if (activeFaultIds.Length == 0) Status = "No active runtime faults on the selected simulator.";
    }

    private async Task<bool> SetRuntimeFaultAsync(string faultId, bool enabled, CancellationToken cancellationToken)
    {
        try
        {
            string simulatorId = SelectedSimulator!.Id;
            await _simulation.SetFaultAsync(simulatorId, faultId, enabled, cancellationToken).ConfigureAwait(true);
            Session = _simulation.GetSnapshot();
            SelectedSimulator = Session?.Simulators.FirstOrDefault(simulator => simulator.Id == simulatorId);
            Status = enabled
                ? $"Runtime fault '{faultId}' was activated. The saved profile definition was not changed."
                : $"Runtime fault '{faultId}' was cleared. Its saved profile definition was retained.";
            return true;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        { Status = $"Runtime fault change for '{faultId}' was canceled."; return false; }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or KeyNotFoundException)
        {
            Status = exception.Message;
            return false;
        }
    }

    /// <summary>Reads a selected workspace and its contained profile JSON documents.</summary>
    public async Task LoadAsync(string path, CancellationToken cancellationToken = default)
    {
        await StopIfRunningAsync().ConfigureAwait(true);
        try
        {
            Document = await _store.LoadAsync(path, cancellationToken).ConfigureAwait(true);
            _validationHasRun = false;
            ValidationStatus = "Workspace has not been validated.";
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
            : throw new InvalidDataException("A simulator profile must remain a JSON object.");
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
        IEnumerable<StudioReportSimulator> simulators = DashboardSimulators.Select(simulator => new StudioReportSimulator(simulator.Id, simulator.Name, simulator.Transport));
        return _reportService.CreateRuntimeReport(session, simulators, DateTimeOffset.UtcNow);
    }

    /// <summary>Imports a bounded JSON or JUnit XML report as non-executable data.</summary>
    [RelayCommand]
    private async Task ImportTestReportAsync(CancellationToken cancellationToken)
    {
        string? path = _dialogs is null ? null : await _dialogs.OpenTestReportAsync(Document?.Root, cancellationToken).ConfigureAwait(true);
        if (path is null) return;
        await ImportTestReportFileAsync(path, cancellationToken).ConfigureAwait(true);
    }

    /// <summary>Imports a selected bounded report file as inert report data.</summary>
    public async Task ImportTestReportFileAsync(string path, CancellationToken cancellationToken = default)
    {
        try
        {
            StudioTestReport report = await _reportService.ImportFileAsync(path, cancellationToken).ConfigureAwait(true);
            TestReports.Add(report);
            SelectedTestReport = report;
            Status = $"Imported report as data ({report.Source}); {report.Cases.Length} test case(s). No tests were executed.";
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException or System.Xml.XmlException or OperationCanceledException)
        {
            Status = exception is OperationCanceledException ? "Report import canceled." : $"Report import failed: {exception.Message}";
        }
    }

    /// <summary>Exports the selected report or current sanitized runtime summary.</summary>
    [RelayCommand]
    private async Task ExportTestReportAsync(CancellationToken cancellationToken)
    {
        string format = ReportExportFormat switch { "HTML" => "html", "JUnit XML" => "junit", _ => "json" };
        string? path = _dialogs is null ? null : await _dialogs.SaveTestReportAsync(Document?.Root, format, cancellationToken).ConfigureAwait(true);
        if (path is null) return;
        await ExportTestReportFileAsync(path, format, cancellationToken).ConfigureAwait(true);
    }

    /// <summary>Exports the selected or current sanitized report to a caller-selected path.</summary>
    public async Task ExportTestReportFileAsync(string path, string? requestedFormat = null, CancellationToken cancellationToken = default)
    {
        StudioTestReport? report = SelectedTestReport ?? CreateCurrentRuntimeReport();
        if (report is null) { Status = "Select an imported report or start a local session before exporting."; return; }
        string format = requestedFormat ?? (ReportExportFormat switch { "HTML" => "html", "JUnit XML" => "junit", _ => "json" });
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
            Status = exception is OperationCanceledException ? "Report export canceled." : $"Report export failed: {exception.Message}";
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

    /// <summary>Formats the currently selected workspace or profile JSON document.</summary>
    [RelayCommand]
    private void FormatActiveJson()
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(ActiveJsonEditorText);
            string formatted = JsonSerializer.Serialize(document.RootElement, new JsonSerializerOptions { WriteIndented = true });
            if (IsWorkspaceJsonEditorSelected) WorkspaceJson = formatted;
            else ProfileJson = formatted;
            Status = $"Formatted {ActiveJsonFileName}.";
        }
        catch (JsonException exception) { Status = $"JSON was not formatted: {exception.Message}"; }
    }

    /// <summary>Selects the workspace document in the advanced JSON editor.</summary>
    [RelayCommand]
    private void EditWorkspaceJson()
    {
        if (Document is null) return;
        IsWorkspaceJsonEditorSelected = true;
        OnPropertyChanged(nameof(ActiveJsonEditorText));
        OnPropertyChanged(nameof(ActiveJsonFileName));
    }

    /// <summary>Stages removal of a simulator reference while preserving its profile file on disk.</summary>
    [RelayCommand]
    private void RemoveSimulatorFromWorkspace(WorkspaceProfileDocument? profile)
    {
        if (Document is null || profile is null || !Profiles.Contains(profile)) return;
        if (Session is not null)
        {
            Status = "Stop the active simulation before removing a simulator from the workspace.";
            return;
        }

        try
        {
            JsonObject workspace = JsonNode.Parse(WorkspaceJson) as JsonObject
                ?? throw new InvalidDataException("Workspace JSON must have an object root.");
            JsonArray simulators = workspace["simulators"] as JsonArray
                ?? throw new InvalidDataException("Workspace JSON must declare a simulators array.");
            int referenceIndex = -1;
            for (int index = 0; index < simulators.Count; index++)
            {
                if (simulators[index] is JsonObject item &&
                    StringComparer.Ordinal.Equals(item["profile"]?.GetValue<string>(), profile.Reference))
                {
                    referenceIndex = index;
                    break;
                }
            }
            if (referenceIndex < 0)
                throw new InvalidDataException($"Workspace reference '{profile.Reference}' was not found.");

            simulators.RemoveAt(referenceIndex);
            WorkspaceJson = workspace.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
            Profiles.Remove(profile);
            if (ReferenceEquals(SelectedProfile, profile)) SelectedProfile = Profiles.FirstOrDefault();
            Status = $"Removed '{profile.Reference}' from the workspace draft. Its profile file is retained; save the workspace to persist the reference removal.";
        }
        catch (Exception exception) when (exception is JsonException or InvalidDataException or InvalidOperationException)
        {
            Status = $"Simulator removal failed: {exception.Message}";
        }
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
    private void ApplySerialSettings() => TryApplySerialSettingsToDraft();

    /// <summary>Applies graphical serial fields to the current profile draft, returning whether they were valid.</summary>
    public bool TryApplySerialSettingsToDraft() => CommitSerialSettings();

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
            { SerialDiagnosticsStatus = "Select a serial simulator profile first."; return; }
            JsonElement settings = transport.GetProperty("settings");
            string mode = settings.TryGetProperty("portMode", out JsonElement modeElement) ? modeElement.GetString() ?? "physical" : "physical";
            if (!StringComparer.Ordinal.Equals(mode, "physical"))
            { SerialDiagnosticsStatus = "The selected profile uses a virtual endpoint. Select physical mode and a port to run this OS endpoint test."; return; }
            string? portName = SelectedSerialPort;
            if (string.IsNullOrWhiteSpace(portName) && settings.TryGetProperty("portName", out JsonElement configuredPort)) portName = configuredPort.GetString();
            if (string.IsNullOrWhiteSpace(portName))
            { SerialDiagnosticsStatus = "Choose or enter a physical port name before testing."; return; }
            if (!await _dialogs.ConfirmSerialEndpointAccessAsync(portName, cancellationToken).ConfigureAwait(true))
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

    /// <summary>Sends a real sample request to the selected HTTP simulator in the active simulation.</summary>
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
            StudioSimulatorSnapshot? target = Session.Simulators.FirstOrDefault(simulator => simulator.Id == HttpTestSimulatorId && simulator.Endpoint.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
                ?? Session.Simulators.FirstOrDefault(simulator => simulator.Id == profileId && simulator.Endpoint.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
                ?? Session.Simulators.FirstOrDefault(simulator => simulator.Endpoint.StartsWith("http://", StringComparison.OrdinalIgnoreCase));
            if (target is null)
            {
                HttpRequestStatus = "No active HTTP simulator is available in this simulation. No offline evaluation was performed.";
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

    /// <summary>Evaluates the current HTTP request against registered rules without contacting a transport.</summary>
    [RelayCommand]
    private async Task PreviewHttpRequestAsync(CancellationToken cancellationToken)
    {
        if (SelectedProfile is null || !IsHttpProfile)
        {
            RulePreviewStatus = "Select an HTTP profile before evaluating a route preview.";
            return;
        }
        try
        {
            if (!HttpRequestPath.StartsWith("/", StringComparison.Ordinal) || HttpRequestPath.StartsWith("//", StringComparison.Ordinal) ||
                HttpRequestPath.Any(char.IsControl))
                throw new InvalidDataException("Request preview path must be a relative HTTP path beginning with one slash.");
            if (!Uri.TryCreate("http://127.0.0.1" + HttpRequestPath, UriKind.Absolute, out Uri? requestUri) ||
                !StringComparer.OrdinalIgnoreCase.Equals(requestUri.Authority, "127.0.0.1"))
                throw new InvalidDataException("Request preview path is invalid.");

            using JsonDocument headers = JsonDocument.Parse(HttpRequestHeadersJson);
            if (headers.RootElement.ValueKind != JsonValueKind.Object)
                throw new InvalidDataException("Request headers must be a JSON object.");
            string contentType = "application/json";
            foreach (JsonProperty header in headers.RootElement.EnumerateObject())
            {
                if (!StringComparer.OrdinalIgnoreCase.Equals(header.Name, "content-type")) continue;
                contentType = header.Value.ValueKind == JsonValueKind.String ? header.Value.GetString() ?? string.Empty
                    : header.Value.ValueKind == JsonValueKind.Array ? header.Value.EnumerateArray().FirstOrDefault(value => value.ValueKind == JsonValueKind.String).GetString() ?? string.Empty
                    : throw new InvalidDataException("Content-Type preview header must be a string or string array.");
                break;
            }

            Dictionary<string, List<string>> query = new(StringComparer.Ordinal);
            string queryText = requestUri.Query.TrimStart('?');
            if (queryText.Length > 0)
            {
                foreach (string pair in queryText.Split('&', StringSplitOptions.RemoveEmptyEntries))
                {
                    string[] parts = pair.Split('=', 2);
                    string name = Uri.UnescapeDataString(parts[0].Replace('+', ' '));
                    string value = parts.Length == 1 ? string.Empty : Uri.UnescapeDataString(parts[1].Replace('+', ' '));
                    if (string.IsNullOrWhiteSpace(name)) throw new InvalidDataException("Query parameter names cannot be empty.");
                    if (!query.TryGetValue(name, out List<string>? values)) query[name] = values = [];
                    values.Add(value);
                }
            }

            using (JsonDocument payload = JsonDocument.Parse(string.IsNullOrWhiteSpace(HttpRequestBody) ? "{}" : HttpRequestBody))
                RulePreviewPayloadJson = payload.RootElement.GetRawText();
            RulePreviewMethod = HttpRequestMethod;
            RulePreviewPath = requestUri.AbsolutePath;
            RulePreviewHeadersJson = HttpRequestHeadersJson;
            RulePreviewQueryJson = JsonSerializer.Serialize(query);
            RulePreviewContentType = contentType;
            RulePreviewRawFrameHex = string.Empty;
            RulePreviewState = string.Empty;
            await RunRulePreviewAsync(cancellationToken).ConfigureAwait(true);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            RulePreviewStatus = "HTTP route preview canceled. No transport traffic was sent.";
        }
        catch (Exception exception) when (exception is InvalidDataException or JsonException or InvalidOperationException or ArgumentException or UriFormatException)
        {
            RulePreviewStatus = $"HTTP route preview failed: {exception.Message} No transport traffic was sent.";
        }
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

    /// <summary>Adds a request header condition to the selected HTTP route.</summary>
    [RelayCommand] private void AddHttpRequestHeader() { if (SelectedRule is not null) SelectedRule.RequestHeaders.Add(new("", "")); }
    /// <summary>Removes one request header condition.</summary>
    [RelayCommand] private void RemoveHttpRequestHeader(StudioHttpMatchValueViewModel? item) { if (item is not null) SelectedRule?.RequestHeaders.Remove(item); }
    /// <summary>Adds a query parameter condition to the selected HTTP route.</summary>
    [RelayCommand] private void AddHttpRequestQuery() { if (SelectedRule is not null) SelectedRule.RequestQuery.Add(new("", "")); }
    /// <summary>Removes one query parameter condition.</summary>
    [RelayCommand] private void RemoveHttpRequestQuery(StudioHttpMatchValueViewModel? item) { if (item is not null) SelectedRule?.RequestQuery.Remove(item); }
    /// <summary>Adds a JSONPath body condition to the selected HTTP route.</summary>
    [RelayCommand] private void AddHttpBodyCondition() { if (SelectedRule is not null) SelectedRule.BodyConditions.Add(new("$.", "equals", "null")); }
    /// <summary>Removes one JSONPath body condition.</summary>
    [RelayCommand] private void RemoveHttpBodyCondition(StudioHttpBodyConditionViewModel? item) { if (item is not null) SelectedRule?.BodyConditions.Remove(item); }
    /// <summary>Adds a response header to the selected HTTP route.</summary>
    [RelayCommand] private void AddHttpResponseHeader() { if (SelectedRule is not null) SelectedRule.ResponseHeaders.Add(new("", "")); }
    /// <summary>Removes one response header.</summary>
    [RelayCommand] private void RemoveHttpResponseHeader(StudioHttpResponseHeaderViewModel? item) { if (item is not null) SelectedRule?.ResponseHeaders.Remove(item); }

    /// <summary>Duplicates the selected rule with a unique identifier.</summary>
    [RelayCommand]
    private void DuplicateRule()
    {
        if (SelectedRule is null) return;
        string id = $"{SelectedRule.Id}-copy";
        int suffix = 2;
        while (Rules.Any(rule => StringComparer.Ordinal.Equals(rule.Id, id))) id = $"{SelectedRule.Id}-copy-{suffix++}";
        StudioRuleViewModel clone = new(id, SelectedRule.Priority, SelectedRule.MatcherType, SelectedRule.MatcherValue, SelectedRule.ResponseJson, SelectedRule.Id, SelectedRule.Original, SelectedRule.TransitionTo);
        SelectedRule.CopyHttpFieldsTo(clone);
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
    [RelayCommand] private void RemoveRuleCondition(StudioRuleConditionViewModel? condition) { if (SelectedRule is { } rule) { if (condition is not null) rule.Conditions.Remove(condition); else if (rule.Conditions.Count > 0) rule.Conditions.RemoveAt(rule.Conditions.Count - 1); CommitRules(); } }
    /// <summary>Adds a setVariable action to the selected rule.</summary>
    [RelayCommand] private void AddRuleAction() { if (SelectedRule is null) return; SelectedRule.Actions.Add(new("setVariable", string.Empty, "null", string.Empty, string.Empty)); CommitRules(); }
    /// <summary>Removes the selected rule's last action.</summary>
    [RelayCommand] private void RemoveRuleAction(StudioRuleActionViewModel? action) { if (SelectedRule is { } rule) { if (action is not null) rule.Actions.Remove(action); else if (rule.Actions.Count > 0) rule.Actions.RemoveAt(rule.Actions.Count - 1); CommitRules(); } }

    /// <summary>Evaluates the current profile's rules in an isolated registered behavior adapter.</summary>
    [RelayCommand]
    private async Task RunRulePreviewAsync(CancellationToken cancellationToken)
    {
        if (SelectedProfile is null)
        {
            RulePreviewStatus = "Open a workspace and select a profile before running a preview.";
            return;
        }
        if (_rulePreview is null)
        {
            RulePreviewStatus = "The registered behavior preview service is unavailable.";
            return;
        }
        try
        {
            StudioRulePreview result = await _rulePreview.EvaluateAsync(ProfileJson, RulePreviewMethod, RulePreviewPath,
                RulePreviewPayloadJson, RulePreviewRawFrameHex, RulePreviewState, RulePreviewHeadersJson, RulePreviewQueryJson,
                RulePreviewContentType, cancellationToken).ConfigureAwait(true);
            RulePreviewStatus = result.Status +
                (result.TransitionTo is null ? string.Empty : $" Next state: {result.TransitionTo}.") +
                (result.ResponseHex.Length == 0 ? string.Empty : $" Response HEX: {result.ResponseHex}.") +
                (result.ResponseText.Length == 0 ? string.Empty : $" ASCII: {result.ResponseText}.");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            RulePreviewStatus = "Rule preview canceled.";
        }
        catch (Exception exception) when (exception is InvalidDataException or JsonException or InvalidOperationException or ArgumentException)
        {
            RulePreviewStatus = $"Rule preview failed: {exception.Message}";
        }
    }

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
        if (SelectedDashboardFaultDefinition is null || !FaultDefinitions.Contains(SelectedDashboardFaultDefinition))
            SelectedDashboardFaultDefinition = FaultDefinitions.FirstOrDefault();
        if (e.Action != NotifyCollectionChangedAction.Move) CommitFaultDefinitions();
    }

    private void FaultDefinition_PropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        OnPropertyChanged(nameof(CanActivateSelectedDashboardFault));
        OnPropertyChanged(nameof(CanClearSelectedDashboardFault));
        CommitFaultDefinitions();
    }

    private void LoadFaultDefinitions()
    {
        if (_syncingFaults) return;
        _syncingFaults = true;
        try
        {
            if (string.IsNullOrWhiteSpace(ProfileJson))
            {
                foreach (StudioFaultDefinitionViewModel item in FaultDefinitions) item.PropertyChanged -= FaultDefinition_PropertyChanged;
                FaultDefinitions.Clear();
                return;
            }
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
        OnPropertyChanged(nameof(HasSelectedRule));
        if (oldValue is not null)
        {
            oldValue.Conditions.CollectionChanged -= RuleParts_CollectionChanged;
            oldValue.Actions.CollectionChanged -= RuleParts_CollectionChanged;
            foreach (StudioRuleConditionViewModel part in oldValue.Conditions) part.PropertyChanged -= RulePart_PropertyChanged;
            foreach (StudioRuleActionViewModel part in oldValue.Actions) part.PropertyChanged -= RulePart_PropertyChanged;
            DetachHttpRuleParts(oldValue);
        }
        if (newValue is not null)
        {
            newValue.Conditions.CollectionChanged += RuleParts_CollectionChanged;
            newValue.Actions.CollectionChanged += RuleParts_CollectionChanged;
            foreach (StudioRuleConditionViewModel part in newValue.Conditions) part.PropertyChanged += RulePart_PropertyChanged;
            foreach (StudioRuleActionViewModel part in newValue.Actions) part.PropertyChanged += RulePart_PropertyChanged;
            AttachHttpRuleParts(newValue);
        }
    }

    private void AttachHttpRuleParts(StudioRuleViewModel rule)
    {
        rule.RequestHeaders.CollectionChanged += HttpRuleParts_CollectionChanged;
        rule.RequestQuery.CollectionChanged += HttpRuleParts_CollectionChanged;
        rule.BodyConditions.CollectionChanged += HttpRuleParts_CollectionChanged;
        rule.ResponseHeaders.CollectionChanged += HttpRuleParts_CollectionChanged;
        foreach (System.ComponentModel.INotifyPropertyChanged item in HttpRuleItems(rule)) item.PropertyChanged += HttpRulePart_PropertyChanged;
    }

    private void DetachHttpRuleParts(StudioRuleViewModel rule)
    {
        rule.RequestHeaders.CollectionChanged -= HttpRuleParts_CollectionChanged;
        rule.RequestQuery.CollectionChanged -= HttpRuleParts_CollectionChanged;
        rule.BodyConditions.CollectionChanged -= HttpRuleParts_CollectionChanged;
        rule.ResponseHeaders.CollectionChanged -= HttpRuleParts_CollectionChanged;
        foreach (System.ComponentModel.INotifyPropertyChanged item in HttpRuleItems(rule)) item.PropertyChanged -= HttpRulePart_PropertyChanged;
    }

    private static IEnumerable<System.ComponentModel.INotifyPropertyChanged> HttpRuleItems(StudioRuleViewModel rule) =>
        rule.RequestHeaders.Cast<System.ComponentModel.INotifyPropertyChanged>()
            .Concat(rule.RequestQuery)
            .Concat(rule.BodyConditions)
            .Concat(rule.ResponseHeaders);

    private void HttpRuleParts_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.OldItems is not null) foreach (System.ComponentModel.INotifyPropertyChanged item in e.OldItems) item.PropertyChanged -= HttpRulePart_PropertyChanged;
        if (e.NewItems is not null) foreach (System.ComponentModel.INotifyPropertyChanged item in e.NewItems) item.PropertyChanged += HttpRulePart_PropertyChanged;
        CommitRules();
    }

    private void HttpRulePart_PropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e) => CommitRules();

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
        (double x, double y) = GetBehaviorStatePosition(BehaviorStates.Count);
        StudioBehaviorStateViewModel state = new(name, x, y, BehaviorStates.Count == 0);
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
            SimulatorEvents.Any(ev => ev.RequiredState == state.Name || ev.Actions.Any(action => action.Type == "setState" && action.ValueJson.Trim('"') == state.Name));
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
    private void DeleteBehaviorVariable(StudioBehaviorVariableViewModel? variable = null)
    {
        variable ??= SelectedBehaviorVariable;
        if (variable is null || !BehaviorVariables.Contains(variable)) return;
        if (Rules.Any(rule => rule.Conditions.Any(condition => condition.Kind == "variable" && condition.Name == variable.Name) || rule.Actions.Any(action => action.Variable == variable.Name)) ||
            SimulatorEvents.Any(ev => ev.Actions.Any(action => action.Variable == variable.Name)))
        { BehaviorDesignerStatus = "Remove this variable's rule and event references before deleting it."; return; }
        variable.PropertyChanged -= BehaviorPart_PropertyChanged; BehaviorVariables.Remove(variable);
        if (ReferenceEquals(SelectedBehaviorVariable, variable)) SelectedBehaviorVariable = null;
        CommitBehaviorDesigner();
    }

    /// <summary>Adds a new manually triggerable behavior event.</summary>
    [RelayCommand]
    private void AddSimulatorEvent()
    {
        string id = $"event{SimulatorEvents.Count + 1}"; int suffix = 2;
        while (SimulatorEvents.Any(item => StringComparer.Ordinal.Equals(item.Id, id))) id = $"event{SimulatorEvents.Count + suffix++}";
        StudioSimulatorEventViewModel ev = new(id, id, string.Empty, "{}", new JsonObject());
        AttachSimulatorEvent(ev); SimulatorEvents.Add(ev); SelectedSimulatorEvent = ev; CommitBehaviorDesigner();
    }

    /// <summary>Deletes the selected event declaration.</summary>
    [RelayCommand]
    private void DeleteSimulatorEvent()
    {
        if (SelectedSimulatorEvent is not { } ev) return;
        DetachSimulatorEvent(ev); SimulatorEvents.Remove(ev); SelectedSimulatorEvent = SimulatorEvents.FirstOrDefault(); CommitBehaviorDesigner();
    }

    /// <summary>Clears the selected event's required-state constraint so it can run in any state.</summary>
    [RelayCommand(CanExecute = nameof(CanClearSimulatorEventRequiredState))]
    private void ClearSimulatorEventRequiredState()
    {
        if (SelectedSimulatorEvent is { } ev) ev.RequiredState = string.Empty;
    }

    private bool CanClearSimulatorEventRequiredState() =>
        SelectedSimulatorEvent is { } ev && !string.IsNullOrWhiteSpace(ev.RequiredState);

    /// <summary>Adds a variable assignment action to the selected event.</summary>
    [RelayCommand]
    private void AddSimulatorEventAction()
    {
        if (SelectedSimulatorEvent is null) return;
        SelectedSimulatorEvent.Actions.Add(new StudioRuleActionViewModel("setVariable", string.Empty, "null", string.Empty, string.Empty, new JsonObject()));
    }

    /// <summary>Adds a graphical event parameter definition.</summary>
    [RelayCommand]
    private void AddSimulatorEventParameter()
    {
        if (SelectedSimulatorEvent is not { } ev) return;
        string name = $"parameter{ev.Parameters.Count + 1}";
        int suffix = 2;
        while (ev.Parameters.Any(parameter => StringComparer.Ordinal.Equals(parameter.Name, name))) name = $"parameter{ev.Parameters.Count + suffix++}";
        ev.Parameters.Add(new StudioEventParameterViewModel(name, "string", "[]", new JsonObject()));
    }

    /// <summary>Removes a selected graphical event parameter.</summary>
    [RelayCommand]
    private void RemoveSimulatorEventParameter(StudioEventParameterViewModel? parameter)
    {
        if (SelectedSimulatorEvent is not { } ev) return;
        if (parameter is not null) ev.Parameters.Remove(parameter);
        else if (ev.Parameters.Count > 0) ev.Parameters.RemoveAt(ev.Parameters.Count - 1);
    }

    /// <summary>Removes a selected event action, or the final action for legacy callers without a parameter.</summary>
    [RelayCommand]
    private void RemoveSimulatorEventAction(StudioRuleActionViewModel? action)
    {
        if (SelectedSimulatorEvent is not { } ev) return;
        if (action is not null) ev.Actions.Remove(action);
        else if (ev.Actions.Count > 0) ev.Actions.RemoveAt(ev.Actions.Count - 1);
    }

    /// <summary>Moves a selected event action one position earlier in execution order.</summary>
    [RelayCommand(CanExecute = nameof(CanMoveSimulatorEventActionUp))]
    private void MoveSimulatorEventActionUp(StudioRuleActionViewModel? action) => MoveSimulatorEventAction(action, -1);

    /// <summary>Moves a selected event action one position later in execution order.</summary>
    [RelayCommand(CanExecute = nameof(CanMoveSimulatorEventActionDown))]
    private void MoveSimulatorEventActionDown(StudioRuleActionViewModel? action) => MoveSimulatorEventAction(action, 1);

    private bool CanMoveSimulatorEventActionUp(StudioRuleActionViewModel? action) =>
        action is not null && SelectedSimulatorEvent is { } ev && ev.Actions.IndexOf(action) > 0;

    private bool CanMoveSimulatorEventActionDown(StudioRuleActionViewModel? action) =>
        action is not null && SelectedSimulatorEvent is { } ev && ev.Actions.IndexOf(action) is int index && index >= 0 && index < ev.Actions.Count - 1;

    private void MoveSimulatorEventAction(StudioRuleActionViewModel? action, int delta)
    {
        if (SelectedSimulatorEvent is not { } ev || action is null) return;
        int index = ev.Actions.IndexOf(action);
        int target = index + delta;
        if (index < 0 || target < 0 || target >= ev.Actions.Count) return;
        ev.Actions.Move(index, target);
    }

    /// <summary>Creates a manual event transition from the selected state to another declared state.</summary>
    [RelayCommand]
    private void AddStateTransition()
    {
        StudioBehaviorStateViewModel? source = SelectedBehaviorState ?? BehaviorStates.FirstOrDefault(state => state.IsInitial);
        StudioBehaviorStateViewModel? target = BehaviorStates.FirstOrDefault(state => !ReferenceEquals(state, source));
        if (source is null || target is null) { BehaviorDesignerStatus = "Add at least two states before creating a transition."; return; }
        string id = $"{source.Name}-{target.Name}"; int suffix = 2; string candidate = id;
        while (SimulatorEvents.Any(ev => StringComparer.Ordinal.Equals(ev.Id, candidate))) candidate = $"{id}-{suffix++}";
        JsonObject action = new() { ["type"] = "setState", ["value"] = target.Name };
        StudioSimulatorEventViewModel ev = new(candidate, candidate, source.Name, "{}", new JsonObject());
        ev.Actions.Add(new StudioRuleActionViewModel("setState", string.Empty, JsonSerializer.Serialize(target.Name), string.Empty, string.Empty, action));
        AttachSimulatorEvent(ev); SimulatorEvents.Add(ev); SelectedSimulatorEvent = ev; RebuildStateTransitions(); CommitBehaviorDesigner();
    }

    /// <summary>Removes the source state change represented by an edge while retaining its rule or event.</summary>
    [RelayCommand]
    private void DeleteStateTransition(StudioBehaviorTransitionViewModel? transition)
    {
        if (transition is null || !StateTransitions.Contains(transition)) return;
        if (transition.Rule is { } rule && Rules.Contains(rule) && rule.TransitionTo == transition.Target.Name)
        {
            rule.TransitionTo = string.Empty;
            BehaviorDesignerStatus = $"Removed the state transition from rule '{rule.Id}'; the rule remains configured.";
            return;
        }
        if (transition.SimulatorEvent is { } simulatorEvent && transition.Action is { } action && SimulatorEvents.Contains(simulatorEvent) && simulatorEvent.Actions.Contains(action))
        {
            simulatorEvent.Actions.Remove(action);
            BehaviorDesignerStatus = $"Removed the state transition action from event '{simulatorEvent.Id}'; the event remains configured.";
            return;
        }
        BehaviorDesignerStatus = "This transition is no longer present in its source configuration.";
    }

    /// <summary>Checks state membership, initial-state choice, event references, and event JSON fields.</summary>
    [RelayCommand]
    private void ValidateBehaviorDesigner()
    {
        if (BehaviorStates.Count == 0 || BehaviorStates.Select(state => state.Name).Distinct(StringComparer.Ordinal).Count() != BehaviorStates.Count)
        { BehaviorDesignerStatus = "State names must be unique and at least one state is required."; return; }
        if (!BehaviorStates.Any(state => state.Name == InitialBehaviorState)) { BehaviorDesignerStatus = "Initial state must name a declared state."; return; }
        if (SimulatorEvents.Select(ev => ev.Id).Distinct(StringComparer.Ordinal).Count() != SimulatorEvents.Count) { BehaviorDesignerStatus = "Event identifiers must be unique."; return; }
        foreach (StudioSimulatorEventViewModel ev in SimulatorEvents)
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
            BehaviorRandomSeed = (behavior["randomSeed"]?.GetValue<ulong>() ?? 0xD1B54A32D192ED03UL).ToString(CultureInfo.InvariantCulture);
            string initial = behavior["initialState"]?.GetValue<string>() ?? string.Empty;
            string[] stateNames = (behavior["states"] as JsonArray ?? new JsonArray()).Select(node => node?.GetValue<string>() ?? string.Empty).ToArray();
            foreach (StudioBehaviorStateViewModel state in BehaviorStates) state.PropertyChanged -= BehaviorState_PropertyChanged;
            BehaviorStates.Clear();
            for (int index = 0; index < stateNames.Length; index++)
            {
                (double x, double y) = GetBehaviorStatePosition(index);
                StudioBehaviorStateViewModel state = new(stateNames[index], x, y, stateNames[index] == initial);
                state.PropertyChanged += BehaviorState_PropertyChanged; BehaviorStates.Add(state);
            }
            InitialBehaviorState = initial; RulePreviewState = initial; SelectedBehaviorState = BehaviorStates.FirstOrDefault();

            foreach (StudioBehaviorVariableViewModel variable in BehaviorVariables) variable.PropertyChanged -= BehaviorPart_PropertyChanged;
            BehaviorVariables.Clear();
            foreach (KeyValuePair<string, JsonNode?> pair in (behavior["variables"] as JsonObject ?? new JsonObject()))
            {
                string value = pair.Value?.ToJsonString(new JsonSerializerOptions { WriteIndented = true }) ?? "null";
                StudioBehaviorVariableViewModel variable = new(pair.Key, GetJsonValueType(value), value, pair.Value);
                variable.PropertyChanged += BehaviorPart_PropertyChanged; BehaviorVariables.Add(variable);
            }
            SelectedBehaviorVariable = BehaviorVariables.FirstOrDefault();

            foreach (StudioSimulatorEventViewModel ev in SimulatorEvents) DetachSimulatorEvent(ev);
            SimulatorEvents.Clear();
            foreach (JsonObject item in (root["events"] as JsonArray ?? new JsonArray()).OfType<JsonObject>())
            {
                StudioSimulatorEventViewModel ev = new(item["id"]?.GetValue<string>() ?? string.Empty, item["displayName"]?.GetValue<string>() ?? item["id"]?.GetValue<string>() ?? string.Empty,
                    item["requiredState"]?.GetValue<string>() ?? string.Empty, item["parameters"]?.ToJsonString(new JsonSerializerOptions { WriteIndented = true }) ?? "{}", item);
                foreach (JsonObject action in (item["actions"] as JsonArray ?? new JsonArray()).OfType<JsonObject>())
                    ev.Actions.Add(new(action["type"]?.GetValue<string>() ?? "setVariable", action["variable"]?.GetValue<string>() ?? string.Empty,
                        (action["type"]?.GetValue<string>() == "callback" ? action["body"] : action["type"]?.GetValue<string>() == "scheduleEvent" ? action["parameters"] : action["value"])?.ToJsonString() ?? "null", (action["type"]?.GetValue<string>() == "scheduleEvent" ? action["event"] : action["target"])?.GetValue<string>() ?? string.Empty,
                        action["expression"]?.GetValue<string>() ?? string.Empty, action));
                AttachSimulatorEvent(ev); SimulatorEvents.Add(ev);
            }
            SelectedSimulatorEvent = SimulatorEvents.FirstOrDefault(); RebuildStateTransitions();
            BehaviorDesignerStatus = $"Loaded {BehaviorStates.Count} state(s), {BehaviorVariables.Count} variable(s), and {SimulatorEvents.Count} event(s).";
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException or InvalidDataException)
        { BehaviorDesignerStatus = $"Model was not refreshed; the last valid editor state is retained. {exception.Message}"; }
        finally
        {
            _syncingBehaviorDesigner = false;
            RefreshBehaviorNameOptions();
        }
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
            if (!ulong.TryParse(BehaviorRandomSeed, NumberStyles.None, CultureInfo.InvariantCulture, out ulong randomSeed))
                throw new InvalidDataException("Behavior random seed must be an unsigned integer from 0 to 18446744073709551615.");
            behavior["randomSeed"] = randomSeed;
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
            foreach (StudioSimulatorEventViewModel ev in SimulatorEvents)
            {
                ev.CommitParametersFromGraphical();
                if (string.IsNullOrWhiteSpace(ev.Id) || events.OfType<JsonObject>().Any(item => item["id"]?.GetValue<string>() == ev.Id)) throw new InvalidDataException("Event identifiers must be non-empty and unique.");
                JsonObject item = (JsonObject)ev.Original.DeepClone(); item["id"] = ev.Id;
                if (!string.IsNullOrWhiteSpace(ev.DisplayName)) item["displayName"] = ev.DisplayName; else item.Remove("displayName");
                if (!string.IsNullOrWhiteSpace(ev.RequiredState))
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
                    if (!string.IsNullOrEmpty(action.Variable)) actionNode["variable"] = action.Variable; else actionNode.Remove("variable");
                    if (!string.IsNullOrEmpty(action.Target)) actionNode["target"] = action.Target; else actionNode.Remove("target");
                    if (!string.IsNullOrEmpty(action.Expression)) actionNode["expression"] = action.Expression; else actionNode.Remove("expression");
                    if (action.Type is "setVariable" or "setState" or "increment" or "send") actionNode["value"] = JsonNode.Parse(action.ValueJson);
                    if (action.Type == "callback") actionNode["body"] = JsonNode.Parse(action.ValueJson);
                    if (action.Type == "scheduleEvent") { actionNode["event"] = action.Target; actionNode["parameters"] = JsonNode.Parse(action.ValueJson); actionNode["delayMs"] = action.DelayMs; actionNode.Remove("target"); }
                    else if (action.Original["type"]?.GetValue<string>() == "scheduleEvent") { actionNode.Remove("event"); actionNode.Remove("parameters"); actionNode.Remove("delayMs"); }
                    if (action.Type == "send") actionNode["encoding"] = action.Encoding;
                    else if (action.Original["type"]?.GetValue<string>() == "send") actionNode.Remove("encoding");
                    actions.Add(actionNode);
                }
                item["actions"] = actions; events.Add(item);
            }
            root["events"] = events;

            _syncingBehaviorDesigner = true;
            ProfileJson = root.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
            foreach (StudioBehaviorStateViewModel state in BehaviorStates) state.AcceptCurrentName();
            foreach (StudioSimulatorEventViewModel ev in SimulatorEvents)
            {
                if (!string.IsNullOrWhiteSpace(ev.RequiredState)) ev.RequiredState = renamedStates.GetValueOrDefault(ev.RequiredState, ev.RequiredState);
                foreach (StudioRuleActionViewModel action in ev.Actions.Where(action => action.Type == "setState"))
                {
                    string? currentTarget = JsonNode.Parse(action.ValueJson)?.GetValue<string>();
                    if (currentTarget is not null && renamedStates.TryGetValue(currentTarget, out string? renamedTarget)) action.ValueJson = JsonSerializer.Serialize(renamedTarget);
                }
            }
            WorkspaceProfileDocument updated = SelectedProfile with { Json = ProfileJson };
            int index = Profiles.IndexOf(SelectedProfile); if (index >= 0) Profiles[index] = updated;
            SelectedProfile = updated; RebuildStateTransitions();
            BehaviorDesignerStatus = $"Synchronized {BehaviorStates.Count} state(s), {BehaviorVariables.Count} variable(s), and {SimulatorEvents.Count} event(s) to profile JSON.";
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException or InvalidDataException or ArgumentException)
        { BehaviorDesignerStatus = $"Model changes are not saved to profile JSON: {exception.Message}"; }
        finally { _syncingBehaviorDesigner = false; }
    }

    private void BehaviorDesigner_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        OnPropertyChanged(nameof(BehaviorStates)); OnPropertyChanged(nameof(BehaviorVariables)); OnPropertyChanged(nameof(SimulatorEvents));
        if (!_syncingBehaviorDesigner && (ReferenceEquals(sender, BehaviorStates) || ReferenceEquals(sender, BehaviorVariables))) RefreshBehaviorNameOptions();
        OnPropertyChanged(nameof(AvailableLiveEventIds));
        OnPropertyChanged(nameof(HasSelectedSimulatorEvents)); OnPropertyChanged(nameof(HasNoSelectedSimulatorEvents));
        if (ReferenceEquals(sender, SimulatorEvents) && SelectedSimulator is not null && SelectedEventId is null && SimulatorEvents.Count > 0)
            SelectedEventId = SimulatorEvents[0].Id;
        CommitBehaviorDesigner();
    }

    partial void OnSelectedBehaviorStateChanged(StudioBehaviorStateViewModel? oldValue, StudioBehaviorStateViewModel? newValue)
    {
        if (oldValue is not null) oldValue.IsSelected = false;
        if (newValue is not null) newValue.IsSelected = true;
    }

    private void BehaviorState_PropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(StudioBehaviorStateViewModel.Name)) RefreshBehaviorNameOptions();
        if (sender is StudioBehaviorStateViewModel state && e.PropertyName == nameof(state.Name) && state.OriginalName == InitialBehaviorState) InitialBehaviorState = state.Name;
        if (sender is StudioBehaviorStateViewModel changed && e.PropertyName == nameof(changed.IsInitial) && changed.IsInitial && !_syncingBehaviorDesigner) InitialBehaviorState = changed.Name;
        RebuildStateTransitions();
        if (!_syncingBehaviorDesigner && e.PropertyName is nameof(StudioBehaviorStateViewModel.Name) or nameof(StudioBehaviorStateViewModel.IsInitial)) CommitBehaviorDesigner();
    }

    partial void OnBehaviorRandomSeedChanged(string value)
    {
        if (!_syncingBehaviorDesigner) CommitBehaviorDesigner();
    }

    private void BehaviorPart_PropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (sender is StudioBehaviorVariableViewModel && e.PropertyName == nameof(StudioBehaviorVariableViewModel.Name)) RefreshBehaviorNameOptions();
        CommitBehaviorDesigner();
    }

    private void RefreshBehaviorNameOptions()
    {
        string[] stateNames = BehaviorStates.Select(state => state.Name).ToArray();
        if (!_behaviorStateNames.SequenceEqual(stateNames, StringComparer.Ordinal))
        {
            _behaviorStateNames = stateNames;
            OnPropertyChanged(nameof(BehaviorStateNames));
            string[] transitionOptions = [string.Empty, .. stateNames];
            if (!_ruleTransitionStateOptions.SequenceEqual(transitionOptions, StringComparer.Ordinal))
            {
                _ruleTransitionStateOptions = transitionOptions;
                OnPropertyChanged(nameof(RuleTransitionStateOptions));
            }
        }
        string[] variableNames = BehaviorVariables.Select(variable => variable.Name).ToArray();
        if (!_behaviorVariableNames.SequenceEqual(variableNames, StringComparer.Ordinal))
        {
            _behaviorVariableNames = variableNames;
            OnPropertyChanged(nameof(BehaviorVariableNames));
        }
    }
    private void SimulatorEvent_PropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (sender is StudioSimulatorEventViewModel { IsSynchronizingParameters: true }) return;
        if (e.PropertyName == nameof(StudioSimulatorEventViewModel.RequiredState)) ClearSimulatorEventRequiredStateCommand.NotifyCanExecuteChanged();
        CommitBehaviorDesigner();
    }
    private void SimulatorEventActions_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.OldItems is not null) foreach (StudioRuleActionViewModel item in e.OldItems) item.PropertyChanged -= SimulatorEvent_PropertyChanged;
        if (e.NewItems is not null) foreach (StudioRuleActionViewModel item in e.NewItems) item.PropertyChanged += SimulatorEvent_PropertyChanged;
        MoveSimulatorEventActionUpCommand.NotifyCanExecuteChanged();
        MoveSimulatorEventActionDownCommand.NotifyCanExecuteChanged();
        CommitBehaviorDesigner();
    }

    partial void OnSelectedSimulatorEventChanged(StudioSimulatorEventViewModel? oldValue, StudioSimulatorEventViewModel? newValue)
    {
        ClearSimulatorEventRequiredStateCommand.NotifyCanExecuteChanged();
        MoveSimulatorEventActionUpCommand.NotifyCanExecuteChanged();
        MoveSimulatorEventActionDownCommand.NotifyCanExecuteChanged();
    }

    private void AttachSimulatorEvent(StudioSimulatorEventViewModel ev)
    {
        ev.PropertyChanged += SimulatorEvent_PropertyChanged; ev.Actions.CollectionChanged += SimulatorEventActions_CollectionChanged;
        ev.Parameters.CollectionChanged += SimulatorEventParameters_CollectionChanged;
        foreach (StudioRuleActionViewModel action in ev.Actions) action.PropertyChanged += SimulatorEvent_PropertyChanged;
        foreach (StudioEventParameterViewModel parameter in ev.Parameters) parameter.PropertyChanged += SimulatorEventParameter_PropertyChanged;
    }
    private void DetachSimulatorEvent(StudioSimulatorEventViewModel ev)
    {
        ev.PropertyChanged -= SimulatorEvent_PropertyChanged; ev.Actions.CollectionChanged -= SimulatorEventActions_CollectionChanged;
        ev.Parameters.CollectionChanged -= SimulatorEventParameters_CollectionChanged;
        foreach (StudioRuleActionViewModel action in ev.Actions) action.PropertyChanged -= SimulatorEvent_PropertyChanged;
        foreach (StudioEventParameterViewModel parameter in ev.Parameters) parameter.PropertyChanged -= SimulatorEventParameter_PropertyChanged;
    }

    private void SimulatorEventParameters_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (sender is not ObservableCollection<StudioEventParameterViewModel> parameters) return;
        StudioSimulatorEventViewModel? owner = SimulatorEvents.FirstOrDefault(ev => ReferenceEquals(ev.Parameters, parameters));
        if (owner is null) return;
        if (e.OldItems is not null) foreach (StudioEventParameterViewModel item in e.OldItems) item.PropertyChanged -= SimulatorEventParameter_PropertyChanged;
        if (e.NewItems is not null) foreach (StudioEventParameterViewModel item in e.NewItems) item.PropertyChanged += SimulatorEventParameter_PropertyChanged;
        if (owner.IsSynchronizingParameters) return;
        CommitBehaviorDesigner();
    }

    private void SimulatorEventParameter_PropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e) => CommitBehaviorDesigner();

    private void RebuildStateTransitions()
    {
        StateTransitions.Clear();
        Dictionary<string, StudioBehaviorStateViewModel> states = BehaviorStates.ToDictionary(state => state.Name, StringComparer.Ordinal);
        Dictionary<(StudioBehaviorStateViewModel Source, StudioBehaviorStateViewModel Target), int> lanes = [];
        HashSet<(string Trigger, StudioBehaviorStateViewModel Target)> labeledTransitions = [];
        Dictionary<StudioBehaviorStateViewModel, int> labelLanes = [];
        void AddTransition(string trigger, StudioBehaviorStateViewModel source, StudioBehaviorStateViewModel target, StudioRuleViewModel? rule = null, StudioSimulatorEventViewModel? simulatorEvent = null, StudioRuleActionViewModel? action = null)
        {
            (StudioBehaviorStateViewModel Source, StudioBehaviorStateViewModel Target) key = (source, target);
            int lane = lanes.GetValueOrDefault(key);
            lanes[key] = lane + 1;
            bool showLabel = labeledTransitions.Add((trigger, target));
            int labelLane = labelLanes.GetValueOrDefault(target);
            labelLanes[target] = labelLane + 1;
            StateTransitions.Add(new(trigger, source, target, lane, showLabel, labelLane, rule, simulatorEvent, action));
        }
        foreach (StudioRuleViewModel rule in Rules)
        {
            string? from = rule.Conditions.FirstOrDefault(condition => condition.Kind == "state")?.Name;
            if (from is not null && states.TryGetValue(from, out StudioBehaviorStateViewModel? source) && states.TryGetValue(rule.TransitionTo, out StudioBehaviorStateViewModel? target))
                AddTransition(rule.Id, source, target, rule: rule);
            else if (from is null && states.TryGetValue(rule.TransitionTo, out StudioBehaviorStateViewModel? unguardedTarget))
                foreach (StudioBehaviorStateViewModel anyState in BehaviorStates)
                    AddTransition($"{rule.Id} · any state", anyState, unguardedTarget, rule: rule);
        }
        foreach (StudioSimulatorEventViewModel ev in SimulatorEvents)
        {
            foreach (StudioRuleActionViewModel action in ev.Actions.Where(action => action.Type == "setState"))
            {
                string targetName = JsonNode.Parse(action.ValueJson)?.GetValue<string>() ?? string.Empty;
                if (!states.TryGetValue(targetName, out StudioBehaviorStateViewModel? target)) continue;
                if (states.TryGetValue(ev.RequiredState, out StudioBehaviorStateViewModel? source)) AddTransition(ev.Id, source, target, simulatorEvent: ev, action: action);
                else foreach (StudioBehaviorStateViewModel anyState in BehaviorStates) AddTransition($"{ev.Id} · any state", anyState, target, simulatorEvent: ev, action: action);
            }
        }
    }

    private static (double X, double Y) GetBehaviorStatePosition(int index) => index switch
    {
        0 => (42, 86),
        1 => (272, 30),
        2 => (272, 138),
        3 => (502, 30),
        4 => (502, 138),
        5 => (42, 30),
        6 => (42, 138),
        _ => (42 + ((index - 7) % 3) * 230, 30 + (((index - 7) / 3) % 2) * 108)
    };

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

    partial void OnHasDefaultResponseChanged(bool value) => CommitRules();
    partial void OnDefaultResponseFormatChanged(string value)
    {
        OnPropertyChanged(nameof(IsDefaultResponseJson));
        OnPropertyChanged(nameof(IsDefaultResponseBinary));
        CommitRules();
    }
    partial void OnDefaultResponseStatusCodeChanged(int value) => CommitRules();
    partial void OnDefaultResponseContentTypeChanged(string value) => CommitRules();
    partial void OnDefaultResponseBodyChanged(string value)
    {
        OnPropertyChanged(nameof(IsDefaultResponseBodyValid));
        OnPropertyChanged(nameof(HasInvalidDefaultResponseBody));
        CommitRules();
    }
    partial void OnDefaultResponseBodyIsJsonChanged(bool value)
    {
        OnPropertyChanged(nameof(IsDefaultResponseBodyValid));
        OnPropertyChanged(nameof(HasInvalidDefaultResponseBody));
        CommitRules();
    }
    partial void OnDefaultResponseEncodingChanged(string value) => CommitRules();
    partial void OnDefaultResponseValueChanged(string value) => CommitRules();
    partial void OnDefaultResponseDelayMsChanged(int value) => CommitRules();
    partial void OnDefaultResponseApplyFramingChanged(bool value) => CommitRules();

    private static bool IsJsonValue(string value)
    {
        try { using JsonDocument _ = JsonDocument.Parse(value); return true; }
        catch (JsonException) { return false; }
    }

    private void LoadDefaultResponse(JsonObject? response)
    {
        HasDefaultResponse = response is not null;
        if (response is null)
        {
            DefaultResponseFormat = "json";
            DefaultResponseStatusCode = 200;
            DefaultResponseContentType = "application/json";
            DefaultResponseBody = "{}";
            DefaultResponseBodyIsJson = true;
            DefaultResponseEncoding = "ascii";
            DefaultResponseValue = string.Empty;
            DefaultResponseDelayMs = 0;
            DefaultResponseApplyFraming = true;
            return;
        }

        if (response["encoding"] is JsonValue encoding)
        {
            DefaultResponseFormat = "binary";
            DefaultResponseEncoding = encoding.GetValue<string>();
            DefaultResponseValue = response["value"]?.GetValue<string>() ?? string.Empty;
            DefaultResponseApplyFraming = response["applyFraming"]?.GetValue<bool>() ?? true;
        }
        else
        {
            DefaultResponseFormat = "json";
            DefaultResponseStatusCode = response["statusCode"]?.GetValue<int>() ?? 200;
            DefaultResponseContentType = response["contentType"]?.GetValue<string>() ?? "application/json";
            JsonNode? body = response["body"];
            if (body is JsonValue bodyValue && bodyValue.TryGetValue(out string? bodyText))
            {
                DefaultResponseBodyIsJson = false;
                DefaultResponseBody = bodyText ?? string.Empty;
            }
            else
            {
                DefaultResponseBodyIsJson = true;
                DefaultResponseBody = body?.ToJsonString(new JsonSerializerOptions { WriteIndented = true }) ?? "{}";
            }
        }
        DefaultResponseDelayMs = response["delayMs"]?.GetValue<int>() ?? 0;
    }

    private void LoadRules()
    {
        if (_syncingRules) return;
        _syncingRules = true;
        try
        {
            JsonObject root = JsonNode.Parse(ProfileJson) as JsonObject ?? throw new InvalidDataException("The profile must be a JSON object.");
            LoadDefaultResponse(root["defaultResponse"] as JsonObject);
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
                    node["transitionTo"]?.GetValue<string>() ?? string.Empty,
                    node["enabled"]?.GetValue<bool>() ?? true);
                foreach (JsonObject condition in (node["conditions"] as JsonArray ?? new JsonArray()).OfType<JsonObject>())
                {
                    string kind = condition["state"] is null ? "variable" : "state";
                    model.Conditions.Add(new(kind, condition[kind]?.GetValue<string>() ?? string.Empty,
                        condition["operator"]?.GetValue<string>() ?? "equals", condition["value"]?.ToJsonString() ?? "null", condition));
                }
                foreach (JsonObject action in (node["actions"] as JsonArray ?? new JsonArray()).OfType<JsonObject>())
                    model.Actions.Add(new(action["type"]?.GetValue<string>() ?? "setVariable", action["variable"]?.GetValue<string>() ?? string.Empty,
                        (action["type"]?.GetValue<string>() == "callback" ? action["body"] : action["type"]?.GetValue<string>() == "scheduleEvent" ? action["parameters"] : action["value"])?.ToJsonString() ?? "null", (action["type"]?.GetValue<string>() == "scheduleEvent" ? action["event"] : action["target"])?.GetValue<string>() ?? string.Empty,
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
            if (HasDefaultResponse)
            {
                JsonObject response = root["defaultResponse"] as JsonObject is { } existingDefaultResponse
                    ? (JsonObject)existingDefaultResponse.DeepClone() : new JsonObject();
                if (DefaultResponseFormat == "binary")
                {
                    response.Remove("statusCode"); response.Remove("contentType"); response.Remove("body"); response.Remove("headers");
                    response["encoding"] = DefaultResponseEncoding;
                    response["value"] = DefaultResponseValue;
                    response["delayMs"] = DefaultResponseDelayMs;
                    response["applyFraming"] = DefaultResponseApplyFraming;
                }
                else if (DefaultResponseFormat == "json")
                {
                    if (DefaultResponseStatusCode is < 100 or > 599) throw new InvalidDataException("Default response status code must be between 100 and 599.");
                    if (!IsDefaultResponseBodyValid) throw new InvalidDataException("Default response body must be valid JSON when JSON body mode is enabled.");
                    response.Remove("encoding"); response.Remove("value"); response.Remove("applyFraming");
                    response["statusCode"] = DefaultResponseStatusCode;
                    response["contentType"] = DefaultResponseContentType;
                    response["body"] = DefaultResponseBodyIsJson ? JsonNode.Parse(DefaultResponseBody) : JsonValue.Create(DefaultResponseBody);
                    response["delayMs"] = DefaultResponseDelayMs;
                }
                else throw new InvalidDataException("Select JSON or binary for the default response format.");
                root["defaultResponse"] = response;
            }
            else root.Remove("defaultResponse");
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
                node["id"] = rule.Id; node["priority"] = rule.Priority; node["enabled"] = rule.IsEnabled;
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
                if (rule.MatcherType == "http") rule.ApplyHttpMatch(match);
                node["match"] = match;
                if (rule.ResponseFormat == "json" && !rule.IsResponseBodyValid)
                    throw new InvalidDataException($"Route '{rule.Id}' response body must be valid JSON when JSON body mode is enabled.");
                JsonNode? response = JsonNode.Parse(rule.ResponseJson);
                JsonObject responseObject = response as JsonObject ?? throw new InvalidDataException("Response configuration must be a JSON object.");
                if (rule.MatcherType == "http" && rule.ResponseFormat == "json") rule.ApplyHttpResponseHeaders(responseObject);
                node["response"] = responseObject;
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
                    if (!string.IsNullOrEmpty(action.Variable)) item["variable"] = action.Variable; else item.Remove("variable");
                    if (!string.IsNullOrEmpty(action.Target)) item["target"] = action.Target; else item.Remove("target");
                    if (!string.IsNullOrEmpty(action.Expression)) item["expression"] = action.Expression; else item.Remove("expression");
                    if (action.Type is "setVariable" or "increment" or "setState" or "send") item["value"] = JsonNode.Parse(action.ValueJson);
                    if (action.Type == "send") item["encoding"] = action.Encoding;
                    else if (action.Original["type"]?.GetValue<string>() == "send") item.Remove("encoding");
                    if (action.Type == "callback") item["body"] = JsonNode.Parse(action.ValueJson);
                    if (action.Type == "scheduleEvent") { item["event"] = action.Target; item["parameters"] = JsonNode.Parse(action.ValueJson); item["delayMs"] = action.DelayMs; item.Remove("target"); }
                    else if (action.Original["type"]?.GetValue<string>() == "scheduleEvent") { item.Remove("event"); item.Remove("parameters"); item.Remove("delayMs"); }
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
        if (profile.RootElement.ValueKind != JsonValueKind.Object) throw new InvalidDataException("A simulator profile must be a JSON object.");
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
                        // The snapshot captured above may have been superseded by a command before
                        // this dispatcher callback runs. Read again on the UI thread so a queued
                        // poll cannot roll back a newer command result (for example fault state).
                        StudioSessionSnapshot? latestSnapshot = _simulation.GetSnapshot();
                        if (latestSnapshot is null) return;
                        if (TrafficPaused && Session is not null) _pausedTraffic = VisibleTraffic;
                        Session = latestSnapshot;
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
        if (!_savingProfileSnapshot) IsWorkspaceJsonEditorSelected = false;
        OnPropertyChanged(nameof(CanCloneProfile));
        CloneSelectedProfileCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(HasSelectedProfile));
        OnPropertyChanged(nameof(SelectedProfileName));
        OnPropertyChanged(nameof(SelectedProfileSchemaVersion));
        OnPropertyChanged(nameof(SelectedProfileType));
        OnPropertyChanged(nameof(SelectedProfileEnabledLabel));
        AddFaultDefinitionCommand.NotifyCanExecuteChanged();
        _selectingProfile = true;
        try { ProfileJson = value?.Json ?? string.Empty; }
        finally { _selectingProfile = false; }
        SyncHttpTargetToSelectedProfile();
        if (value is null) return;
        string profileId = GetProfileId(value);
        SelectedDashboardSimulator = DashboardSimulators.FirstOrDefault(simulator => StringComparer.Ordinal.Equals(simulator.Id, profileId));
    }

    partial void OnDocumentChanged(WorkspaceDocument? value)
    {
        OnPropertyChanged(nameof(ActiveJsonFileName));
        OnPropertyChanged(nameof(WorkspaceFileName));
        OnPropertyChanged(nameof(HasWorkspace));
        OnPropertyChanged(nameof(CanCloneProfile));
        CloneSelectedProfileCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(CanImportSimulatorProfile));
        ImportSimulatorProfileCommand.NotifyCanExecuteChanged();
    }

    partial void OnWorkspaceJsonChanged(string value)
    {
        OnPropertyChanged(nameof(WorkspaceDisplayName));
        if (IsWorkspaceJsonEditorSelected) OnPropertyChanged(nameof(ActiveJsonEditorText));
        MarkValidationStale();
    }

    partial void OnIsWorkspaceJsonEditorSelectedChanged(bool value)
    {
        OnPropertyChanged(nameof(ActiveJsonEditorText));
        OnPropertyChanged(nameof(ActiveJsonFileName));
    }

    private void Diagnostics_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) =>
        OnPropertyChanged(nameof(HasNoDiagnostics));

    partial void OnProfileJsonChanged(string value)
    {
        if (!_selectingProfile) MarkValidationStale();
        if (!IsWorkspaceJsonEditorSelected) OnPropertyChanged(nameof(ActiveJsonEditorText));
        LoadSelectedProfileMetadata(value);
        OnPropertyChanged(nameof(SelectedProfileName));
        OnPropertyChanged(nameof(SelectedProfileSchemaVersion));
        OnPropertyChanged(nameof(SelectedProfileType));
        OnPropertyChanged(nameof(SelectedProfileEnabledLabel));
        OnPropertyChanged(nameof(ActiveJsonFileName));
        OnPropertyChanged(nameof(IsSerialProfile));
        OnPropertyChanged(nameof(IsNotSerialProfile));
        OnPropertyChanged(nameof(IsHttpProfile));
        OnPropertyChanged(nameof(IsNotHttpProfile));
        if (!_syncingProtocolFields) LoadProtocolFields();
        if (!_syncingRules) LoadRules();
        if (!_syncingBehaviorDesigner) LoadBehaviorDesigner();
        if (!_syncingSerialSelection) LoadSerialPortSelection();
        if (!_syncingHttpSettings) LoadHttpEndpointSettings();
        if (!_syncingFaults) LoadFaultDefinitions();
    }

    partial void OnSelectedProfileNameChanged(string value)
    {
        if (!_syncingProfileMetadata) CommitSelectedProfileMetadata();
    }

    partial void OnSelectedProfileDescriptionChanged(string value)
    {
        if (!_syncingProfileMetadata) CommitSelectedProfileMetadata();
    }

    partial void OnSelectedProfileEnabledChanged(bool value)
    {
        if (!_syncingProfileMetadata) CommitSelectedProfileMetadata();
    }

    private void LoadSelectedProfileMetadata(string json)
    {
        if (SelectedProfile is null && string.IsNullOrWhiteSpace(json))
        {
            bool wasSyncing = _syncingProfileMetadata;
            _syncingProfileMetadata = true;
            try
            {
                SelectedProfileName = "No profile selected";
                SelectedProfileDescription = string.Empty;
                SelectedProfileEnabled = true;
            }
            finally { _syncingProfileMetadata = wasSyncing; }
            return;
        }
        try
        {
            using JsonDocument document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != JsonValueKind.Object) return;
            JsonElement root = document.RootElement;
            bool wasSyncing = _syncingProfileMetadata;
            _syncingProfileMetadata = true;
            try
            {
                string? id = root.TryGetProperty("id", out JsonElement idElement) && idElement.ValueKind == JsonValueKind.String ? idElement.GetString() : null;
                SelectedProfileName = root.TryGetProperty("name", out JsonElement nameElement) && nameElement.ValueKind == JsonValueKind.String
                    ? nameElement.GetString()! : id ?? SelectedProfile?.Reference ?? "No profile selected";
                SelectedProfileDescription = root.TryGetProperty("description", out JsonElement descriptionElement) && descriptionElement.ValueKind == JsonValueKind.String
                    ? descriptionElement.GetString()! : string.Empty;
                SelectedProfileEnabled = !root.TryGetProperty("enabled", out JsonElement enabledElement) || enabledElement.ValueKind != JsonValueKind.False;
            }
            finally { _syncingProfileMetadata = wasSyncing; }
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException)
        {
            // Leave the last valid graphical metadata projection intact while a user edits invalid JSON.
        }
    }

    private void CommitSelectedProfileMetadata()
    {
        if (_syncingProfileMetadata || SelectedProfile is null || !Profiles.Contains(SelectedProfile)) return;
        string name = SelectedProfileName.Trim();
        if (name.Length is 0 or > 100 || name.Contains('\0'))
        {
            Status = "Profile name must contain 1 to 100 characters.";
            return;
        }
        if (SelectedProfileDescription.Length > 4096 || SelectedProfileDescription.Contains('\0'))
        {
            Status = "Profile description must not exceed 4096 characters or contain null characters.";
            return;
        }
        try
        {
            JsonObject root = JsonNode.Parse(ProfileJson) as JsonObject
                ?? throw new InvalidDataException("The selected profile must be a JSON object before metadata can be edited.");
            root["name"] = name;
            if (string.IsNullOrWhiteSpace(SelectedProfileDescription)) root.Remove("description");
            else root["description"] = SelectedProfileDescription;
            root["enabled"] = SelectedProfileEnabled;
            string json = root.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
            bool wasSyncing = _syncingProfileMetadata;
            _syncingProfileMetadata = true;
            try
            {
                ProfileJson = json;
                WorkspaceProfileDocument updated = SelectedProfile with { Json = json };
                int index = Profiles.IndexOf(SelectedProfile);
                if (index >= 0) Profiles[index] = updated;
                SelectedProfile = updated;
            }
            finally { _syncingProfileMetadata = wasSyncing; }
            Status = $"Profile metadata for '{SelectedProfile.Reference}' is updated in the workspace draft. Save workspace to persist it.";
        }
        catch (Exception exception) when (exception is JsonException or InvalidDataException or InvalidOperationException or ArgumentException)
        {
            Status = $"Profile metadata was not applied: {exception.Message}";
        }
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
            SerialReadTimeoutMilliseconds = 0;
            SerialWriteTimeoutMilliseconds = 0;
            SerialDtrEnabled = false;
            SerialRtsMode = "Auto";
            SerialReadBufferSize = 4096;
            SerialMaximumWriteBytes = 1024 * 1024;
            SerialQueueCapacity = 64;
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
            SerialReadTimeoutMilliseconds = GetSettingInt(settings, "readTimeoutMs", 0);
            SerialWriteTimeoutMilliseconds = GetSettingInt(settings, "writeTimeoutMs", 0);
            SerialDtrEnabled = GetSettingBoolean(settings, "dtrEnable", false);
            SerialRtsMode = settings.TryGetProperty("rtsEnable", out JsonElement rtsValue) && rtsValue.ValueKind is JsonValueKind.True or JsonValueKind.False
                ? rtsValue.GetBoolean() ? "Enabled" : "Disabled"
                : "Auto";
            SerialReadBufferSize = GetSettingInt(settings, "readBufferSize", 4096);
            SerialMaximumWriteBytes = GetSettingInt(settings, "maximumWriteBytes", 1024 * 1024);
            SerialQueueCapacity = GetSettingInt(settings, "queueCapacity", 64);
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

    private bool CommitSerialSettings()
    {
        if (SelectedProfile is null || string.IsNullOrWhiteSpace(ProfileJson)) return false;
        try
        {
            JsonObject root = JsonNode.Parse(ProfileJson) as JsonObject ?? throw new InvalidDataException("The profile must be a JSON object.");
            JsonObject transport = root["transport"] as JsonObject ?? throw new InvalidDataException("The profile has no transport object.");
            if (!StringComparer.Ordinal.Equals(transport["plugin"]?.GetValue<string>(), "transport.serial")) return false;
            JsonObject settings = transport["settings"] as JsonObject ?? new JsonObject();
            if (SerialBaudRate is < 1 or > 12000000) throw new InvalidDataException("Baud rate must be between 1 and 12,000,000.");
            if (SerialDataBits is < 5 or > 8) throw new InvalidDataException("Data bits must be between 5 and 8.");
            if (SerialReadTimeoutMilliseconds is < 0 or > 600000) throw new InvalidDataException("Serial read timeout must be between 0 and 600,000 milliseconds.");
            if (SerialWriteTimeoutMilliseconds is < 0 or > 600000) throw new InvalidDataException("Serial write timeout must be between 0 and 600,000 milliseconds.");
            if (SerialReadBufferSize is < 1 or > 65536) throw new InvalidDataException("Serial read buffer must be between 1 and 65,536 bytes.");
            if (SerialMaximumWriteBytes is < 1 or > 67108864) throw new InvalidDataException("Maximum serial write must be between 1 and 67,108,864 bytes.");
            if (SerialQueueCapacity is < 1 or > 8192) throw new InvalidDataException("Serial queue capacity must be between 1 and 8,192.");
            if (!SerialPortModes.Contains(SerialPortMode, StringComparer.Ordinal) || !SerialParities.Contains(SerialParity, StringComparer.Ordinal) ||
                !SerialStopBits.Contains(SerialStopBit, StringComparer.Ordinal) || !SerialHandshakes.Contains(SerialHandshake, StringComparer.Ordinal) ||
                !SerialRtsModes.Contains(SerialRtsMode, StringComparer.Ordinal))
                throw new InvalidDataException("One or more serial selections are unsupported.");
            if (SerialRtsMode != "Auto" && SerialHandshake is "RequestToSend" or "RequestToSendXOnXOff")
                throw new InvalidDataException("RTS cannot be explicitly set when the selected handshake controls RTS.");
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
            settings["readTimeoutMs"] = SerialReadTimeoutMilliseconds;
            settings["writeTimeoutMs"] = SerialWriteTimeoutMilliseconds;
            settings["dtrEnable"] = SerialDtrEnabled;
            if (SerialRtsMode == "Auto") settings.Remove("rtsEnable");
            else settings["rtsEnable"] = SerialRtsMode == "Enabled";
            settings["readBufferSize"] = SerialReadBufferSize;
            settings["maximumWriteBytes"] = SerialMaximumWriteBytes;
            settings["queueCapacity"] = SerialQueueCapacity;
            transport["settings"] = settings;
            _syncingSerialSelection = true;
            ProfileJson = root.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
            WorkspaceProfileDocument updated = SelectedProfile with { Json = ProfileJson };
            int index = Profiles.IndexOf(SelectedProfile);
            if (index >= 0) Profiles[index] = updated;
            SelectedProfile = updated;
            SerialDiagnosticsStatus = "Graphical serial settings were applied to the profile. Save the profile to persist them.";
            return true;
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException or InvalidDataException)
        {
            SerialDiagnosticsStatus = $"Port selection was not written to profile JSON: {exception.Message}";
            return false;
        }
        finally { _syncingSerialSelection = false; }
    }

    private static string GetSettingString(JsonElement settings, string name, string fallback) =>
        settings.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() ?? fallback : fallback;

    private static int GetSettingInt(JsonElement settings, string name, int fallback) =>
        settings.TryGetProperty(name, out JsonElement value) && value.TryGetInt32(out int result) ? result : fallback;

    private static bool GetSettingBoolean(JsonElement settings, string name, bool fallback) =>
        settings.TryGetProperty(name, out JsonElement value) && value.ValueKind is JsonValueKind.True or JsonValueKind.False
            ? value.GetBoolean()
            : fallback;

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
        OnPropertyChanged(nameof(IsPacketProtocolSelected));
        OnPropertyChanged(nameof(IsSinglePacketLayoutMode));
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

    partial void OnProtocolChecksumAlgorithmChanged(string value)
    {
        OnPropertyChanged(nameof(HasProtocolChecksum));
        OnPropertyChanged(nameof(IsCustomProtocolChecksum));
        OnPropertyChanged(nameof(ProtocolPacketLength));
        RefreshProtocolSegments();
    }

    partial void OnProtocolChecksumOffsetChanged(int value)
    {
        OnPropertyChanged(nameof(ProtocolPacketLength));
        RefreshProtocolSegments();
    }
    partial void OnProtocolChecksumOffsetModeChanged(string value)
    {
        OnPropertyChanged(nameof(ProtocolPacketLength));
        RefreshProtocolSegments();
    }
    partial void OnProtocolChecksumWidthChanged(int value)
    {
        OnPropertyChanged(nameof(ProtocolPacketLength));
        RefreshProtocolSegments();
    }

    partial void OnFramingAdapterIdChanged(string value)
    {
        OnPropertyChanged(nameof(IsDelimiterFramingSelected));
        OnPropertyChanged(nameof(IsLengthPrefixFramingSelected));
        OnPropertyChanged(nameof(IsTimeGapFramingSelected));
        OnPropertyChanged(nameof(IsFixedLengthFramingSelected));
        OnPropertyChanged(nameof(IsEscapedDelimiterFramingSelected));
        OnPropertyChanged(nameof(IsCompositeFramingSelected));
        if (_syncingProtocolFields || SelectedProfile is null || string.IsNullOrWhiteSpace(value)) return;
        try
        {
            JsonObject root = JsonNode.Parse(ProfileJson) as JsonObject ?? throw new InvalidDataException("The profile must be a JSON object.");
            JsonObject framing = root["framing"] as JsonObject ?? new JsonObject();
            framing["plugin"] = value;
            if (StringComparer.Ordinal.Equals(value, "framing.length-prefix"))
                framing["settings"] = new JsonObject { ["lengthFieldWidth"] = 2 };
            else if (StringComparer.Ordinal.Equals(value, "framing.time-gap"))
                framing["settings"] = new JsonObject { ["gapMilliseconds"] = 20 };
            else if (StringComparer.Ordinal.Equals(value, "framing.fixed"))
                framing["settings"] = new JsonObject { ["frameLength"] = 8 };
            else if (StringComparer.Ordinal.Equals(value, "framing.escaped-delimiter"))
                framing["settings"] = new JsonObject { ["startByte"] = "02", ["endByte"] = "03", ["escapeByte"] = "10" };
            else if (StringComparer.Ordinal.Equals(value, "framing.composite"))
            {
                framing["settings"] = new JsonObject
                {
                    ["maximumFrameSize"] = 1024 * 1024,
                    ["outboundFrame"] = "data",
                    ["frames"] = new JsonArray
                    {
                        new JsonObject { ["name"] = "ack", ["type"] = "control", ["bytes"] = "06", ["priority"] = 100 },
                        new JsonObject { ["name"] = "data", ["type"] = "frame", ["adapter"] = "framing.passthrough", ["settings"] = new JsonObject() }
                    }
                };
            }
            root["framing"] = framing;
            _syncingProtocolFields = true;
            ProfileJson = root.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
            WorkspaceProfileDocument updated = SelectedProfile with { Json = ProfileJson };
            int index = Profiles.IndexOf(SelectedProfile);
            if (index >= 0) Profiles[index] = updated;
            SelectedProfile = updated;
            LoadCompositeFraming(framing["settings"]);
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException or InvalidDataException)
        {
            ProtocolDesignerStatus = $"Could not change framing adapter: {exception.Message}";
        }
        finally { _syncingProtocolFields = false; }
    }

    partial void OnSelectedDashboardSimulatorChanged(StudioDashboardSimulatorViewModel? value)
    {
        OnPropertyChanged(nameof(HasSelectedDashboardSimulator));
        OnPropertyChanged(nameof(HasSelectedRuntimeSimulator));
        OnPropertyChanged(nameof(CanStartSelectedSimulator));
        OnPropertyChanged(nameof(CanStopSelectedSimulator));
        StartSelectedSimulatorCommand.NotifyCanExecuteChanged();
        StopSelectedSimulatorCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(SelectedRuntimeVariables));
        OnPropertyChanged(nameof(SelectedRuntimeLastActivity));
        OnPropertyChanged(nameof(DashboardSimulatorStateLabel));
        OnPropertyChanged(nameof(DashboardStateActivityLabel));
        if (value is null) return;
        SelectedProfile = Profiles.FirstOrDefault(profile => StringComparer.Ordinal.Equals(GetProfileId(profile), value.Id));
        SelectedSimulator = Session?.Simulators.FirstOrDefault(simulator => simulator.IsRunning && StringComparer.Ordinal.Equals(simulator.Id, value.Id));
    }

    partial void OnIsSimulatorLifecycleBusyChanged(bool value)
    {
        OnPropertyChanged(nameof(CanStartSelectedSimulator));
        OnPropertyChanged(nameof(CanStopSelectedSimulator));
        StartSelectedSimulatorCommand.NotifyCanExecuteChanged();
        StopSelectedSimulatorCommand.NotifyCanExecuteChanged();
        ToggleSimulatorCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(CanImportSimulatorProfile));
        ImportSimulatorProfileCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(CanCloneProfile));
        CloneSelectedProfileCommand.NotifyCanExecuteChanged();
    }

    partial void OnSelectedDashboardFaultDefinitionChanged(StudioFaultDefinitionViewModel? value)
    {
        OnPropertyChanged(nameof(HasSelectedDashboardFaultDefinition));
        OnPropertyChanged(nameof(CanActivateSelectedDashboardFault));
        OnPropertyChanged(nameof(CanClearSelectedDashboardFault));
    }

    partial void OnSelectedSimulatorChanged(StudioSimulatorSnapshot? value)
    {
        if (value is null && SelectedDashboardSimulator is not { IsRunning: false } &&
            Session is { Simulators.IsDefaultOrEmpty: false } activeSession && activeSession.Simulators.Any(item => item.IsRunning))
        {
            string? retainedId = activeSession.Simulators.Any(item => item.IsRunning && StringComparer.Ordinal.Equals(item.Id, SelectedLiveSimulatorId))
                ? SelectedLiveSimulatorId : activeSession.Simulators.Any(item => item.IsRunning && StringComparer.Ordinal.Equals(item.Id, _lastLiveSimulatorId))
                    ? _lastLiveSimulatorId : activeSession.Simulators.First(item => item.IsRunning).Id;
            SelectedSimulator = activeSession.Simulators.FirstOrDefault(item => StringComparer.Ordinal.Equals(item.Id, retainedId));
            return;
        }
        OnPropertyChanged(nameof(HasRuntimeFaults));
        OnPropertyChanged(nameof(HasNoRuntimeFaults));
        OnPropertyChanged(nameof(ActiveRuntimeFaultCount));
        OnPropertyChanged(nameof(CanActivateSelectedDashboardFault));
        OnPropertyChanged(nameof(CanClearSelectedDashboardFault));
        OnPropertyChanged(nameof(HasSelectedSimulatorEvents));
        OnPropertyChanged(nameof(HasNoSelectedSimulatorEvents));
        OnPropertyChanged(nameof(LiveRecentEvents));
        OnPropertyChanged(nameof(HasLiveRecentEvents));
        OnPropertyChanged(nameof(HasNoLiveRecentEvents));
        OnPropertyChanged(nameof(HasSelectedRuntimeSimulator));
        OnPropertyChanged(nameof(SelectedRuntimeVariables));
        OnPropertyChanged(nameof(SelectedRuntimeLastActivity));
        OnPropertyChanged(nameof(DashboardSimulatorStateLabel));
        OnPropertyChanged(nameof(DashboardStateActivityLabel));
        if (value is null) return;
        _lastLiveSimulatorId = value.Id;
        if (!StringComparer.Ordinal.Equals(SelectedLiveSimulatorId, value.Id)) SelectedLiveSimulatorId = value.Id;
        StudioRuntimeSimulatorOption? option = RuntimeSimulatorOptions.FirstOrDefault(item => StringComparer.Ordinal.Equals(item.Id, value.Id));
        if (option is not null && !Equals(SelectedLiveSimulatorOption, option)) SelectedLiveSimulatorOption = option;
        if (!StringComparer.Ordinal.Equals(FaultSimulatorId, value.Id)) FaultSimulatorId = value.Id;
        SelectedDashboardSimulator = DashboardSimulators.FirstOrDefault(simulator => StringComparer.Ordinal.Equals(simulator.Id, value.Id));
        SelectedEventId = value.Events.FirstOrDefault() ?? SimulatorEvents.FirstOrDefault()?.Id;
    }

    partial void OnSelectedLiveSimulatorIdChanged(string? value)
    {
        if (value is null && Session is { Simulators.IsDefaultOrEmpty: false } session && session.Simulators.Any(item => item.IsRunning))
        {
            string? retainedId = session.Simulators.Any(item => item.IsRunning && StringComparer.Ordinal.Equals(item.Id, _lastLiveSimulatorId))
                ? _lastLiveSimulatorId : session.Simulators.Any(item => item.IsRunning && StringComparer.Ordinal.Equals(item.Id, SelectedSimulator?.Id))
                    ? SelectedSimulator?.Id : session.Simulators.First(item => item.IsRunning).Id;
            _lastLiveSimulatorId = retainedId;
            SelectedLiveSimulatorId = retainedId;
            return;
        }
        if (value is null || Session is null) return;
        _lastLiveSimulatorId = value;
        StudioSimulatorSnapshot? simulator = Session.Simulators.FirstOrDefault(item => StringComparer.Ordinal.Equals(item.Id, value));
        if (simulator is { IsRunning: true } && !ReferenceEquals(SelectedSimulator, simulator)) SelectedSimulator = simulator;
    }

    partial void OnSelectedLiveSimulatorOptionChanged(StudioRuntimeSimulatorOption? value)
    {
        if (value is null && Session is { Simulators.IsDefaultOrEmpty: false })
        {
            string? retainedId = SelectedLiveSimulatorId ?? _lastLiveSimulatorId ?? Session.Simulators.FirstOrDefault(item => item.IsRunning)?.Id;
            SelectedLiveSimulatorOption = RuntimeSimulatorOptions.FirstOrDefault(item => StringComparer.Ordinal.Equals(item.Id, retainedId));
            return;
        }
        if (value is null) return;
        SelectedLiveSimulatorId = value.Id;
    }

    partial void OnSelectedEventIdChanged(string? value)
    {
        if (value is null && SelectedSimulator is not null && SimulatorEvents.Count > 0)
        {
            SelectedEventId = SimulatorEvents[0].Id;
            return;
        }
        RefreshLiveEventParameters();
    }

    private void RefreshLiveEventParameters()
    {
        Dictionary<string, string> retainedValues = StringComparer.Ordinal.Equals(_liveEventProjectionId, SelectedEventId)
            ? LiveEventParameters.ToDictionary(item => item.Name, item => item.Value, StringComparer.Ordinal)
            : new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (StudioLiveEventParameterViewModel item in LiveEventParameters) item.PropertyChanged -= LiveEventParameterChanged;
        ObservableCollection<StudioLiveEventParameterViewModel> editors = [];
        _liveEventProjectionId = SelectedEventId;
        if (SelectedSimulator is null || SelectedEventId is null)
        { LiveEventParameters = editors; EventParametersJson = "{}"; return; }
        StudioSimulatorEventViewModel? selected = SimulatorEvents.FirstOrDefault(item => StringComparer.Ordinal.Equals(item.Id, SelectedEventId));
        if (selected is null) { LiveEventParameters = editors; EventParametersJson = "{}"; return; }
        foreach (StudioEventParameterViewModel parameter in selected.Parameters)
        {
            string[] allowed = [];
            if (parameter.HasAllowedValues)
            {
                try
                {
                    using JsonDocument document = JsonDocument.Parse(parameter.AllowedValuesJson);
                    allowed = document.RootElement.ValueKind == JsonValueKind.Array
                        ? document.RootElement.EnumerateArray().Select(FormatEventScalar).ToArray() : [];
                }
                catch (JsonException) { }
            }
            string key = $"{SelectedEventId}\0{parameter.Name}";
            string initial = _liveEventParameterValues.TryGetValue(key, out string? remembered)
                ? remembered : retainedValues.TryGetValue(parameter.Name, out string? retained)
                    ? retained : allowed.FirstOrDefault() ?? (parameter.DataType switch { "string" => string.Empty, "boolean" => "false", _ => "0" });
            if (allowed.Length > 0 && !allowed.Contains(initial, StringComparer.Ordinal)) initial = allowed[0];
            StudioLiveEventParameterViewModel editor = new(parameter.Name, parameter.DataType, initial, allowed);
            editor.PropertyChanged += LiveEventParameterChanged;
            editors.Add(editor);
        }
        LiveEventParameters = editors;
        ComposeLiveEventParameters();
    }

    private void LiveEventParameterChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (SelectedEventId is { } eventId)
            foreach (StudioLiveEventParameterViewModel item in LiveEventParameters)
                _liveEventParameterValues[$"{eventId}\0{item.Name}"] = item.Value;
        ComposeLiveEventParameters();
    }

    private void ComposeLiveEventParameters()
    {
        if (TryComposeLiveEventParameters(out string json, out _)) EventParametersJson = json;
    }

    private bool TryComposeLiveEventParameters(out string json, out string? error)
    {
        JsonObject values = new();
        try
        {
            foreach (StudioLiveEventParameterViewModel parameter in LiveEventParameters)
            {
                JsonNode? value = parameter.DataType switch
                {
                    "string" => JsonValue.Create(parameter.Value),
                    "boolean" when bool.TryParse(parameter.Value, out bool boolean) => JsonValue.Create(boolean),
                    "integer" when long.TryParse(parameter.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out long integer) => JsonValue.Create(integer),
                    "number" when double.TryParse(parameter.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double number) && double.IsFinite(number) => JsonValue.Create(number),
                    _ => throw new InvalidDataException($"Enter a valid {parameter.DataType} value for '{parameter.Name}'.")
                };
                if (parameter.AllowedValues.Count > 0 && !parameter.AllowedValues.Contains(parameter.Value, StringComparer.Ordinal))
                    throw new InvalidDataException($"Select an allowed value for '{parameter.Name}'.");
                values[parameter.Name] = value;
            }
            json = values.ToJsonString(new JsonSerializerOptions { WriteIndented = true }); error = null; return true;
        }
        catch (InvalidDataException exception) { json = string.Empty; error = exception.Message; return false; }
    }

    private static string FormatEventScalar(JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.String => element.GetString() ?? string.Empty,
        JsonValueKind.True => "true", JsonValueKind.False => "false", JsonValueKind.Null => "null",
        _ => element.GetRawText()
    };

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
        OnPropertyChanged(nameof(IsNotRunning));
        OnPropertyChanged(nameof(CanImportSimulatorProfile));
        ImportSimulatorProfileCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(CanCloneProfile));
        CloneSelectedProfileCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(CanActivateSelectedDashboardFault));
        OnPropertyChanged(nameof(CanClearSelectedDashboardFault));
        OnPropertyChanged(nameof(RuntimeLifecycleLabel));
        OnPropertyChanged(nameof(DashboardSimulatorStateLabel));
        OnPropertyChanged(nameof(DashboardStateActivityLabel));
        OnPropertyChanged(nameof(LiveRecentEvents));
        OnPropertyChanged(nameof(HasLiveRecentEvents));
        OnPropertyChanged(nameof(HasNoLiveRecentEvents));
        if (value is null)
        {
            FaultSimulatorId = null;
            _lastLiveSimulatorId = null;
            SelectedLiveSimulatorId = null;
            SelectedLiveSimulatorOption = null;
            RuntimeSimulatorOptions.Clear();
            HttpTestSimulatorId = null;
            HttpEndpoint = string.Empty;
            SelectedEventId = null;
        }
        else if (IsHttpProfile)
        {
            SyncHttpTargetToSelectedProfile();
        }
        else if (SelectedProfile is null &&
                 !value.Simulators.Any(simulator => simulator.Id == HttpTestSimulatorId && simulator.Endpoint.StartsWith("http://", StringComparison.OrdinalIgnoreCase)))
        {
            StudioSimulatorSnapshot? httpSimulator = value.Simulators.FirstOrDefault(simulator => simulator.Endpoint.StartsWith("http://", StringComparison.OrdinalIgnoreCase));
            HttpTestSimulatorId = httpSimulator?.Id;
            HttpEndpoint = httpSimulator?.Endpoint ?? string.Empty;
        }
        if (value is not null)
        {
            StudioRuntimeSimulatorOption[] options = value.Simulators.Where(simulator => simulator.IsRunning)
                .Select(simulator => new StudioRuntimeSimulatorOption(simulator.Id, simulator.Name)).ToArray();
            if (!RuntimeSimulatorOptions.SequenceEqual(options))
            {
                RuntimeSimulatorOptions.Clear();
                foreach (StudioRuntimeSimulatorOption option in options) RuntimeSimulatorOptions.Add(option);
            }
            string? selectedFaultSimulator = value.Simulators.Any(simulator => simulator.IsRunning && simulator.Id == SelectedLiveSimulatorId)
                ? SelectedLiveSimulatorId : value.Simulators.Any(simulator => simulator.IsRunning && simulator.Id == _lastLiveSimulatorId)
                    ? _lastLiveSimulatorId : value.Simulators.Any(simulator => simulator.IsRunning && simulator.Id == FaultSimulatorId)
                    ? FaultSimulatorId : value.Simulators.FirstOrDefault(simulator => simulator.IsRunning)?.Id;
            FaultSimulatorId = selectedFaultSimulator;
            _lastLiveSimulatorId = selectedFaultSimulator;
            SelectedLiveSimulatorId = selectedFaultSimulator;
            SelectedLiveSimulatorOption = RuntimeSimulatorOptions.FirstOrDefault(item => StringComparer.Ordinal.Equals(item.Id, selectedFaultSimulator));
            SelectedSimulator = value.Simulators.FirstOrDefault(simulator => simulator.IsRunning && simulator.Id == selectedFaultSimulator);
        }
        RefreshDashboardSimulators();
        OnPropertyChanged(nameof(DashboardRunningSimulatorCount));
        OnPropertyChanged(nameof(DashboardSimulatorCount));
        OnPropertyChanged(nameof(DashboardSerialSimulatorCount));
        OnPropertyChanged(nameof(DashboardHttpSimulatorCount));
        OnPropertyChanged(nameof(SimulatorManagerSessionLabel));
        OnPropertyChanged(nameof(DashboardRuntimeEventCount));
        OnPropertyChanged(nameof(DashboardMessageCount));
        NotifyTrafficChanged();
        NotifyTrafficFilterOptionsChanged();
        OnPropertyChanged(nameof(RuntimeFaultHistory));
        OnPropertyChanged(nameof(HasRuntimeFaultHistory));
        OnPropertyChanged(nameof(ReportJson));
        OnPropertyChanged(nameof(DisplayedReport));
        NotifyReportMetricsChanged();
    }

    partial void OnFaultSimulatorIdChanged(string? value)
    {
        if (value is null || Session is null) return;
        StudioSimulatorSnapshot? simulator = Session.Simulators.FirstOrDefault(item => item.IsRunning && item.Id == value);
        if (simulator is not null && !ReferenceEquals(SelectedSimulator, simulator)) SelectedSimulator = simulator;
    }

    partial void OnHttpTestSimulatorIdChanged(string? value)
    {
        HttpEndpoint = Session?.Simulators.FirstOrDefault(simulator => simulator.Id == value && simulator.Endpoint.StartsWith("http://", StringComparison.OrdinalIgnoreCase))?.Endpoint ?? string.Empty;
    }

    private void SyncHttpTargetToSelectedProfile()
    {
        if (Session is null || SelectedProfile is null) return;
        if (!IsHttpProfile)
        {
            HttpTestSimulatorId = null;
            return;
        }

        string profileId = GetProfileId(SelectedProfile);
        StudioSimulatorSnapshot? target = Session.Simulators.FirstOrDefault(simulator =>
            StringComparer.Ordinal.Equals(simulator.Id, profileId) && simulator.Endpoint.StartsWith("http://", StringComparison.OrdinalIgnoreCase));
        HttpTestSimulatorId = target?.Id;
    }

    partial void OnHttpBindHostChanged(string value) => OnPropertyChanged(nameof(HttpEffectiveEndpointPreview));
    partial void OnHttpBindPortChanged(int value) => OnPropertyChanged(nameof(HttpEffectiveEndpointPreview));
    partial void OnHttpEndpointChanged(string value) => OnPropertyChanged(nameof(HttpEffectiveEndpointPreview));

    partial void OnTrafficFilterChanged(string value) => NotifyTrafficChanged();

    partial void OnTrafficHistoryLimitChanged(int value)
    {
        OnPropertyChanged(nameof(VisibleTraffic));
        OnPropertyChanged(nameof(VisibleTrafficCount));
        OnPropertyChanged(nameof(HasVisibleTraffic));
        OnPropertyChanged(nameof(TrafficDirectionSummary));
    }

    partial void OnSelectedTrafficSessionChanged(string value) => NotifyTrafficChanged();
    partial void OnSelectedTrafficSimulatorChanged(string value) => NotifyTrafficChanged();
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
        MarkValidationStale();
        RefreshDashboardSimulators();
    }

    private void MarkValidationStale()
    {
        if (_validationHasRun) ValidationStatus = "Validation results are out of date; validate the workspace again.";
    }

    private void RefreshDashboardSimulators()
    {
        StudioDashboardSimulatorViewModel[] rows = BuildDashboardSimulators().ToArray();
        if (DashboardSimulators.SequenceEqual(rows)) return;
        string? selectedId = SelectedDashboardSimulator?.Id;
        DashboardSimulators.Clear();
        foreach (StudioDashboardSimulatorViewModel row in rows) DashboardSimulators.Add(row);
        ToggleSimulatorCommand.NotifyCanExecuteChanged();
        if (selectedId is not null)
            SelectedDashboardSimulator = DashboardSimulators.FirstOrDefault(simulator => StringComparer.Ordinal.Equals(simulator.Id, selectedId));
        OnPropertyChanged(nameof(DashboardSimulatorCount));
        OnPropertyChanged(nameof(DashboardSerialSimulatorCount));
        OnPropertyChanged(nameof(DashboardHttpSimulatorCount));
        OnPropertyChanged(nameof(DashboardRunningSimulatorCount));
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

    private IReadOnlyList<StudioDashboardSimulatorViewModel> BuildDashboardSimulators()
    {
        Dictionary<string, StudioSimulatorSnapshot> activeSimulators = Session?.Simulators.ToDictionary(simulator => simulator.Id, StringComparer.Ordinal)
            ?? new Dictionary<string, StudioSimulatorSnapshot>(StringComparer.Ordinal);
        List<StudioDashboardSimulatorViewModel> rows = new(Profiles.Count);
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

            bool running = activeSimulators.TryGetValue(id, out StudioSimulatorSnapshot? runtime);
            running = runtime?.IsRunning == true;
            rows.Add(new StudioDashboardSimulatorViewModel(id, runtime?.Name ?? name, transport,
                running ? runtime!.Endpoint : "Not allocated", running ? "Running" : enabled ? "Stopped" : "Disabled", running, enabled));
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

    private static string? ReadJsonString(string json, string propertyName)
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(json);
            return document.RootElement.ValueKind == JsonValueKind.Object &&
                document.RootElement.TryGetProperty(propertyName, out JsonElement value) && value.ValueKind == JsonValueKind.String
                ? value.GetString() : null;
        }
        catch (JsonException) { return null; }
    }
}
