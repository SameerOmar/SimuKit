// -----------------------------------------------------------------------
//  <copyright file="AdapterContracts.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Buffers;
using System.Collections.Immutable;
using System.Text.Json;
using SimuKit.Abstractions.Diagnostics;
using SimuKit.Abstractions.Models;

namespace SimuKit.Abstractions.Plugins;

/// <summary>Receives immutable context for transport startup.</summary>
public sealed record TransportStartContext(string SimulatorId, CancellationToken CancellationToken);

/// <summary>Receives settings for a framing operation.</summary>
public sealed record FramingContext
{
    /// <summary>Creates the original framing context without transport timing metadata.</summary>
    public FramingContext(string SimulatorId, JsonElement Settings) : this(SimulatorId, Settings, null, 0, null, false) { }

    /// <summary>Creates a framing context with source timestamp and current input chunk size.</summary>
    public FramingContext(string SimulatorId, JsonElement Settings, DateTimeOffset? ReceiveTimestamp, int CurrentInputByteCount)
        : this(SimulatorId, Settings, ReceiveTimestamp, CurrentInputByteCount, null, false) { }

    /// <summary>Creates a framing context with source timing and engine clock data.</summary>
    public FramingContext(string SimulatorId, JsonElement Settings, DateTimeOffset? ReceiveTimestamp, int CurrentInputByteCount, TimeProvider? TimeProvider)
        : this(SimulatorId, Settings, ReceiveTimestamp, CurrentInputByteCount, TimeProvider, false) { }

    /// <summary>Creates a framing context with source timing, engine clock, and idle-flush state.</summary>
    public FramingContext(string SimulatorId, JsonElement Settings, DateTimeOffset? ReceiveTimestamp, int CurrentInputByteCount, TimeProvider? TimeProvider, bool IsIdleFlush)
    {
        this.SimulatorId = SimulatorId;
        this.Settings = Settings;
        this.ReceiveTimestamp = ReceiveTimestamp;
        this.CurrentInputByteCount = CurrentInputByteCount;
        this.TimeProvider = TimeProvider;
        this.IsIdleFlush = IsIdleFlush;
    }

    /// <summary>Simulator whose framing adapter is running.</summary>
    public string SimulatorId
    {
        get; init;
    }
    /// <summary>Immutable adapter settings.</summary>
    public JsonElement Settings
    {
        get; init;
    }
    /// <summary>Optional timestamp attached to the received transport chunk.</summary>
    public DateTimeOffset? ReceiveTimestamp
    {
        get; init;
    }
    /// <summary>Number of newly received bytes at the end of the current accumulated buffer.</summary>
    public int CurrentInputByteCount
    {
        get; init;
    }
    /// <summary>Engine clock used when the transport does not supply a timestamp.</summary>
    public TimeProvider? TimeProvider
    {
        get; init;
    }
    /// <summary>True when the engine calls the adapter after its declared idle-frame timeout.</summary>
    public bool IsIdleFlush
    {
        get; init;
    }

    /// <summary>Deconstructs the original simulator/settings contract.</summary>
    public void Deconstruct(out string SimulatorId, out JsonElement Settings)
    {
        SimulatorId = this.SimulatorId;
        Settings = this.Settings;
    }
}

/// <summary>Receives settings for protocol encoding or decoding.</summary>
public sealed record ProtocolContext(string SimulatorId, JsonElement Settings);

/// <summary>Receives simulator identity and behavior settings during initialization.</summary>
public sealed record SimulatorContext(string SimulatorId, JsonElement Settings, TimeProvider TimeProvider);

/// <summary>Result status for incremental frame decoding.</summary>
public enum FrameDecodeStatus
{
    /// <summary>More bytes are required.</summary>
    Incomplete,
    /// <summary>A complete frame was decoded.</summary>
    Complete,
    /// <summary>The input was invalid and the caller must advance to make progress.</summary>
    Invalid
}

/// <summary>Result of an incremental framing operation.</summary>
public sealed record FrameDecodeResult(FrameDecodeStatus Status, int Consumed, int Examined, ImmutableArray<byte> Frame);

/// <summary>Outcome of protocol decoding.</summary>
public enum ProtocolDecodeStatus
{
    /// <summary>Message was decoded.</summary>
    Valid,
    /// <summary>Input did not represent a valid message.</summary>
    Invalid
}

/// <summary>Normalized protocol message.</summary>
public sealed record ProtocolMessage(
    string ProtocolId,
    string Command,
    ImmutableArray<byte> RawFrame,
    JsonElement Payload,
    ImmutableDictionary<string, string> Metadata,
    string? CorrelationId = null);

/// <summary>Result of protocol decoding.</summary>
public sealed record ProtocolDecodeResult(ProtocolDecodeStatus Status, ProtocolMessage? Message, string? ErrorCode = null);

/// <summary>Transport adapter lifecycle and message exchange.</summary>
public interface ITransportAdapter : IAsyncDisposable
{
    /// <summary>Capabilities available from this transport instance.</summary>
    TransportCapabilities Capabilities
    {
        get;
    }

    /// <summary>Starts the endpoint and returns its published address.</summary>
    ValueTask<SimulationEndpoint> StartAsync(TransportStartContext context, CancellationToken cancellationToken);

    /// <summary>Receives transport-owned envelopes until cancellation or completion.</summary>
    IAsyncEnumerable<TransportEnvelope> ReceiveAsync(CancellationToken cancellationToken);

    /// <summary>Sends an envelope using this transport.</summary>
    ValueTask SendAsync(TransportEnvelope envelope, CancellationToken cancellationToken);

    /// <summary>Stops accepting or producing messages.</summary>
    ValueTask StopAsync(CancellationToken cancellationToken);
}

/// <summary>Creates transport adapters.</summary>
public interface ITransportAdapterFactory : IExtensionFactory<ITransportAdapter>
{
}

/// <summary>Frames and unframes transport bytes.</summary>
public interface IFramingAdapter
{
    /// <summary>Returns a timeout after which the engine should retry buffered input with an idle-flush context; null disables idle callbacks.</summary>
    TimeSpan? GetIdleFrameTimeout(FramingContext context)
    {
        return null;
    }

    /// <summary>Attempts to read one frame from a sequence.</summary>
    FrameDecodeResult TryReadFrame(ReadOnlySequence<byte> buffer, FramingContext context);

    /// <summary>Frames a payload into an immutable owned byte sequence.</summary>
    ImmutableArray<byte> Frame(ReadOnlyMemory<byte> payload, FramingContext context);
}

/// <summary>Creates framing adapters.</summary>
public interface IFramingAdapterFactory : IExtensionFactory<IFramingAdapter>
{
}

/// <summary>Decodes and encodes normalized protocol messages.</summary>
public interface IProtocolAdapter
{
    /// <summary>Decodes a complete transport envelope.</summary>
    ProtocolDecodeResult Decode(TransportEnvelope completeFrame, ProtocolContext context);

    /// <summary>Encodes a normalized message as an owned transport envelope.</summary>
    TransportEnvelope Encode(ProtocolMessage message, ProtocolContext context);
}

/// <summary>Creates protocol adapters.</summary>
public interface IProtocolAdapterFactory : IExtensionFactory<IProtocolAdapter>
{
}

/// <summary>Semantic role for bytes owned by either protocol encoding or transport framing.</summary>
public enum WireByteRole
{
    /// <summary>Length of a protocol-level payload or message field.</summary>
    ProtocolLength,
    /// <summary>Length prefix added by transport framing.</summary>
    FrameLength,
    /// <summary>Integrity checksum value.</summary>
    Checksum,
    /// <summary>Frame start marker.</summary>
    StartMarker,
    /// <summary>Frame end marker.</summary>
    EndMarker,
    /// <summary>Protocol or transport header bytes.</summary>
    Header
}

/// <summary>Optional declaration of semantic wire bytes owned by an adapter.</summary>
public interface IWireByteOwnership
{
    /// <summary>Roles whose bytes this adapter writes or consumes as part of its encoding.</summary>
    IReadOnlySet<WireByteRole> OwnedWireByteRoles { get; }
}

/// <summary>Portable SDK invocation adapter; native pointers and ABI-specific types stay in its implementation.</summary>
public interface ISdkInvocationAdapter : IAsyncDisposable
{
    /// <summary>Opens a logical SDK connection and returns an opaque, non-native handle.</summary>
    ValueTask<string> OpenAsync(string connectionId, CancellationToken cancellationToken);

    /// <summary>Invokes one typed SDK function. Implementations honor the invocation timeout and cancellation.</summary>
    ValueTask<SdkInvocationResult> InvokeAsync(SdkFunctionInvocation invocation, CancellationToken cancellationToken);

    /// <summary>Closes a logical SDK connection.</summary>
    ValueTask CloseAsync(string logicalHandle, CancellationToken cancellationToken);
}

/// <summary>Creates per-scope SDK invocation adapters.</summary>
public interface ISdkInvocationAdapterFactory : IExtensionFactory<ISdkInvocationAdapter>
{
}

/// <summary>Evaluates one generic SDK invocation for deterministic fault injection.</summary>
public interface ISdkInvocationFaultStrategy
{
    /// <summary>Returns a bounded delay, synthetic error, or continue decision.</summary>
    SdkInvocationFaultDecision Evaluate(SdkFunctionInvocation invocation);
}

/// <summary>Declarative changes and outbound work proposed by a behavior adapter.</summary>
public sealed record SimulatorActionPlan(
    string? TransitionTo = null,
    ImmutableDictionary<string, JsonElement>? VariableUpdates = null,
    ImmutableArray<TransportEnvelope> Outgoing = default,
    ImmutableArray<Diagnostic> Diagnostics = default,
    ImmutableArray<PluginActionRequest> PostCommitActions = default,
    ImmutableArray<ScheduledSimulatorEvent> ScheduledEvents = default);

/// <summary>A behavior event requested for bounded, delayed dispatch through the owning simulator actor.</summary>
public sealed record ScheduledSimulatorEvent
{
    /// <summary>Maximum delay accepted for one scheduled event.</summary>
    public static readonly TimeSpan MaximumDelay = TimeSpan.FromDays(1);

    /// <summary>Creates a delayed event request.</summary>
    public ScheduledSimulatorEvent(SimulatorEvent simulatorEvent, TimeSpan delay)
    {
        ArgumentNullException.ThrowIfNull(simulatorEvent);
        if (delay < TimeSpan.Zero || delay > MaximumDelay) throw new ArgumentOutOfRangeException(nameof(delay));
        Event = simulatorEvent;
        Delay = delay;
    }

    /// <summary>Event delivered through the simulator's serialized actor.</summary>
    public SimulatorEvent Event { get; }

    /// <summary>Time to wait after the creating behavior transaction commits.</summary>
    public TimeSpan Delay { get; }
}

/// <summary>A registered plugin action that runs only after the behavior plan commits.</summary>
public sealed record PluginActionRequest
{
    /// <summary>Creates a plugin action request with owned settings.</summary>
    public PluginActionRequest(string pluginId, JsonElement settings)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        if (settings.ValueKind != JsonValueKind.Object) throw new ArgumentException("Plugin action settings must be a JSON object.", nameof(settings));
        PluginId = pluginId;
        Settings = settings.Clone();
    }

    /// <summary>Registered action executor ID.</summary>
    public string PluginId { get; }

    /// <summary>Owned immutable action settings.</summary>
    public JsonElement Settings { get; }
}

/// <summary>State and redacted-capable request context supplied to a committed action.</summary>
public sealed record CommittedActionContext(
    Guid SessionId,
    string SimulatorId,
    string? RuleId,
    string? EventName,
    SimulatorSnapshot PreviousSnapshot,
    SimulatorSnapshot CommittedSnapshot,
    JsonElement? Request,
    JsonElement? Response,
    JsonElement Profile,
    DateTimeOffset CommittedAt);

/// <summary>Executes one named behavior action after the owning state transaction has committed.</summary>
public interface ICommittedActionExecutor : IAsyncDisposable
{
    /// <summary>Queues or performs a committed action. Implementations should return promptly and avoid blocking a simulator actor on network I/O.</summary>
    ValueTask ExecuteAsync(CommittedActionContext context, JsonElement settings, CancellationToken cancellationToken);
}

/// <summary>Optional bounded history exposed by committed action plugins to testing and host integrations.</summary>
public interface ICommittedActionHistoryProvider
{
    /// <summary>Returns retained action history in insertion order.</summary>
    ImmutableArray<PluginActionHistoryEntry> GetHistory();

    /// <summary>Waits until a history sequence newer than <paramref name="afterSequence"/> is available.</summary>
    ValueTask<ImmutableArray<PluginActionHistoryEntry>> WaitForHistoryChangeAsync(long afterSequence, CancellationToken cancellationToken);
}

/// <summary>Secret-free summary of a committed plugin action and its delivery outcome.</summary>
public sealed record PluginActionHistoryEntry(
    long Sequence,
    Guid ActionId,
    DateTimeOffset Timestamp,
    string SimulatorId,
    string ActionIdName,
    string Status,
    int Attempt,
    int? ResponseStatusCode,
    TimeSpan? Duration,
    string? DiagnosticCode);

/// <summary>Processes messages and external events for one simulator instance.</summary>
public interface ISimulatorBehaviorAdapter : IAsyncDisposable
{
    /// <summary>Initializes behavior state for a simulator instance.</summary>
    ValueTask InitializeAsync(SimulatorContext context, CancellationToken cancellationToken);

    /// <summary>Plans state changes and responses for an incoming message.</summary>
    ValueTask<SimulatorActionPlan> HandleMessageAsync(ProtocolMessage message, SimulatorSnapshot snapshot, CancellationToken cancellationToken);

    /// <summary>Plans state changes and responses for a named event.</summary>
    ValueTask<SimulatorActionPlan> HandleEventAsync(SimulatorEvent simulatorEvent, SimulatorSnapshot snapshot, CancellationToken cancellationToken);

    /// <summary>Resets behavior state.</summary>
    ValueTask ResetAsync(CancellationToken cancellationToken);
}

/// <summary>Optional pure preflight validation for a behavior-owned simulator profile.</summary>
/// <remarks>Implementations must not allocate runtime resources or mutate runtime state while validating.</remarks>
public interface ISimulatorProfileValidator
{
    /// <summary>Validates profile semantics before the engine starts any transport resources.</summary>
    IReadOnlyList<Diagnostic> ValidateProfile(JsonElement profile);
}

/// <summary>Creates per-simulator behavior adapters.</summary>
public interface ISimulatorBehaviorAdapterFactory : IExtensionFactory<ISimulatorBehaviorAdapter>
{
}

/// <summary>Named event with typed JSON parameters.</summary>
public sealed class SimulatorEvent
{
    /// <summary>Creates an event and clones its parameter values.</summary>
    public SimulatorEvent(string name, ImmutableDictionary<string, JsonElement>? parameters = null, DateTimeOffset? timestamp = null, string? source = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        Name = name;
        Parameters = (parameters ?? ImmutableDictionary<string, JsonElement>.Empty)
            .ToImmutableDictionary(pair => pair.Key, pair => pair.Value.Clone(), StringComparer.Ordinal);
        Timestamp = timestamp;
        Source = source;
    }

    /// <summary>Extensible event name.</summary>
    public string Name
    {
        get;
    }

    /// <summary>Cloned immutable parameter values.</summary>
    public ImmutableDictionary<string, JsonElement> Parameters
    {
        get;
    }

    /// <summary>Optional event timestamp.</summary>
    public DateTimeOffset? Timestamp
    {
        get;
    }

    /// <summary>Optional event source.</summary>
    public string? Source
    {
        get;
    }
}

/// <summary>Availability result from a virtual port provider.</summary>
public sealed record ProviderAvailability(bool IsAvailable, string? Reason = null);

/// <summary>Configuration for acquiring a virtual serial port pair.</summary>
public sealed record VirtualSerialPortOptions(string ClientPort, string SimulatorPort, bool DeleteOnDispose);

/// <summary>Provider for OS-visible virtual serial endpoints.</summary>
public interface IVirtualSerialPortProvider
{
    /// <summary>Provider identifier.</summary>
    string Id
    {
        get;
    }

    /// <summary>Provider capabilities.</summary>
    VirtualPortCapabilities Capabilities
    {
        get;
    }

    /// <summary>Checks whether the provider can acquire a lease.</summary>
    ValueTask<ProviderAvailability> CheckAvailabilityAsync(CancellationToken cancellationToken);

    /// <summary>Acquires a provider-owned lease.</summary>
    ValueTask<IVirtualSerialPortLease> AcquireAsync(VirtualSerialPortOptions options, CancellationToken cancellationToken);
}

/// <summary>Owned or externally managed OS-visible virtual serial endpoints.</summary>
public interface IVirtualSerialPortLease : IAsyncDisposable
{
    /// <summary>Stable lease identifier.</summary>
    string Id
    {
        get;
    }

    /// <summary>Provider that created the lease.</summary>
    string ProviderId
    {
        get;
    }

    /// <summary>Client-facing serial endpoint.</summary>
    string ClientPort
    {
        get;
    }

    /// <summary>Simulator-facing serial endpoint.</summary>
    string SimulatorPort
    {
        get;
    }

    /// <summary>Whether disposal owns cleanup of the endpoints.</summary>
    bool IsOwned
    {
        get;
    }
}

/// <summary>Describes administrative virtual-pair operations that a provider can perform safely.</summary>
public sealed record VirtualPortManagementCapabilities(
    bool CanEnumerateProviderPairs,
    bool CanCreatePairs,
    bool CanReserveExistingPairs,
    bool CanDeleteOwnedPairs,
    bool CanDetectOrphans);

/// <summary>A pair a provider can identify without inferring ownership from endpoint names.</summary>
public sealed record ManagedVirtualSerialPair(
    string ProviderId,
    string ClientPort,
    string SimulatorPort,
    bool IsOwned,
    bool IsReserved,
    string? LeaseId = null);

/// <summary>Optional provider capability for safe administrative inspection of virtual serial pairs.</summary>
/// <remarks>Providers that do not implement this interface remain valid for simulation leases.</remarks>
public interface IVirtualSerialPortManagementCapability
{
    /// <summary>Administrative capabilities supported by this provider.</summary>
    VirtualPortManagementCapabilities ManagementCapabilities { get; }

    /// <summary>Lists only pairs whose relationship and ownership the provider can establish.</summary>
    ValueTask<IReadOnlyList<ManagedVirtualSerialPair>> ListManagedPairsAsync(CancellationToken cancellationToken);
}

/// <summary>Immutable context for evaluating one configured fault against a matched response.</summary>
public sealed record FaultContext(
    string SimulatorId,
    string FaultId,
    string RuleId,
    long RuleOccurrence,
    string? CorrelationId,
    ImmutableArray<TransportEnvelope> Outgoing);

/// <summary>Result requested by a fault strategy; the engine applies bounds and transport capabilities.</summary>
public sealed record FaultDecision(
    ImmutableArray<TransportEnvelope> Outgoing,
    int DelayMilliseconds = 0,
    bool RequestDisconnect = false,
    string OutcomeCode = "FaultApplied");

/// <summary>Extensible strategy for changing a bounded set of outgoing transport envelopes.</summary>
/// <remarks>
/// Evaluate synchronously without external I/O. Instances are scoped to one fault in one simulator
/// runtime. The engine serializes calls for that simulator, bounds returned envelopes, and checks
/// requested disconnect support before applying the result.
/// </remarks>
public interface IFaultInjectionStrategy : IAsyncDisposable
{
    /// <summary>Evaluates one matching fault occurrence using the settings validated at startup.</summary>
    FaultDecision Evaluate(FaultContext context, JsonElement settings);
}

/// <summary>Creates virtual serial providers.</summary>
public interface IVirtualSerialPortProviderFactory : IExtensionFactory<IVirtualSerialPortProvider>
{
}
