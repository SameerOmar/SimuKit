# 04 — Public plugin SDK and extensibility

This section is an architectural overview and illustrative signature sketch, not a standalone compilable listing. The implemented public API and reviewed compatibility surface are documented in [P01](public-api/P01.md), [P02](public-api/P02.md), and [P12](public-api/P12.md); generated XML documentation in the projects is the member-level reference. Model and runtime semantics are described in [engine runtime](engine-runtime.md) and [getting started](getting-started.md).

```csharp
public interface ISimulatorPlugin {
    PluginDescriptor Descriptor { get; }
    void Register(IPluginRegistry registry);
}
public sealed record PluginDescriptor(string Id, Version Version, Version MinimumContractVersion, Version? MaximumContractVersion);
public interface IPluginRegistry {
    void Register<TContract>(string id, IExtensionFactory<TContract> factory, ExtensionDescriptor descriptor) where TContract : class;
}
public interface IExtensionFactory<T> where T : class {
    T Create(ExtensionContext context, JsonElement settings);
}
public interface IExtensionResolver {
    T Create<T>(string id, JsonElement settings, ExtensionContext context) where T : class;
    IReadOnlyList<ExtensionDescriptor> Describe<T>() where T : class;
}
public interface ITransportAdapter : IAsyncDisposable {
    TransportCapabilities Capabilities { get; }
    Task<SimulationEndpoint> StartAsync(TransportStartContext context, CancellationToken ct);
    IAsyncEnumerable<TransportEnvelope> ReceiveAsync(CancellationToken ct);
    ValueTask SendAsync(TransportEnvelope envelope, CancellationToken ct);
    Task StopAsync(CancellationToken ct);
}
public interface IFramingAdapter {
    FrameDecodeResult TryReadFrame(ReadOnlySequence<byte> buffer, FramingContext context);
    ReadOnlyMemory<byte> Frame(ReadOnlyMemory<byte> payload, FramingContext context);
}
public interface IProtocolAdapter {
    ProtocolDecodeResult Decode(TransportEnvelope completeFrame, ProtocolContext context);
    TransportEnvelope Encode(ProtocolMessage message, ProtocolContext context);
}
public interface IDeviceBehaviorAdapter : IAsyncDisposable {
    ValueTask InitializeAsync(DeviceContext context, CancellationToken ct);
    ValueTask<DeviceActionPlan> HandleMessageAsync(ProtocolMessage message, DeviceSnapshot snapshot, CancellationToken ct);
    ValueTask<DeviceActionPlan> HandleEventAsync(DeviceEvent evt, DeviceSnapshot snapshot, CancellationToken ct);
    ValueTask ResetAsync(CancellationToken ct);
}
public interface IVirtualSerialPortProvider {
    string Id { get; }
    VirtualPortCapabilities Capabilities { get; }
    Task<ProviderAvailability> CheckAvailabilityAsync(CancellationToken ct);
    Task<IVirtualSerialPortLease> AcquireAsync(VirtualSerialPortOptions options, CancellationToken ct);
}
// Optional administrative features; providers that do not support a feature
// keep using IVirtualSerialPortProvider without implementing this interface.
public interface IVirtualSerialPortManagementCapability {
    VirtualPortManagementCapabilities ManagementCapabilities { get; }
    Task<IReadOnlyList<ManagedVirtualSerialPair>> ListManagedPairsAsync(CancellationToken ct);
}
public interface IVirtualSerialPortLease : IAsyncDisposable {
    string Id { get; }
    string ProviderId { get; }
    string ClientPort { get; }
    string SimulatorPort { get; }
    bool IsOwned { get; }
}
public interface IChecksumProvider { byte[] Compute(ReadOnlySpan<byte> payload, JsonElement options); }
public interface IMessageMatcher { MatchResult Match(MatchContext context, JsonElement settings); }
public interface IResponseGenerator { ResponsePlan Generate(ResponseContext context, JsonElement settings); }
public interface IFaultInjectionStrategy : IAsyncDisposable
{
    FaultDecision Evaluate(FaultContext context, JsonElement settings);
}
public interface IScenarioAction { ValueTask ExecuteAsync(ScenarioActionContext context, CancellationToken ct); }
public interface IConfigurationValidator { IReadOnlyList<Diagnostic> Validate(JsonElement settings, ValidationContext context); }
```

`IFaultInjectionStrategy` implementations resolve from each fault's `action.plugin` identifier. Evaluation is synchronous and must not perform external I/O. The engine serializes calls per device, bounds returned envelopes, schedules requested delays through its scheduler, checks disconnect capability, and disposes each per-fault instance with the device runtime. Factories should reject invalid settings when created.

`VirtualPortManagementCapabilities` independently reports pair enumeration,
creation, reservation, owned deletion, and orphan detection. Studio must check
these flags before exposing an operation. Enumeration returns only pairs the
provider can identify; OS-visible unpaired ports are not evidence of orphaned
provider resources. Disposing an acquired lease may clean up a pair only when
the lease reports provider ownership and the caller requested that cleanup.

Additional extensions: middleware (async next delegate, cancellation, order), trace sink, replay provider, report exporter, test assertion provider, storage provider; implement when needed, avoid prematurely freezing unstable signatures. ExtensionDescriptor includes contract type, namespaced ID, version, schema URI/content, UI hints, capabilities and platform support. Context exposes scoped resolver, TimeProvider, diagnostics, safe resource policy; no internal engine state mutation. DeviceActionPlan is declarative, includes proposed state/variable changes, scheduled events, outgoing responses and diagnostics. Core validates bounds and capabilities. ProtocolDecodeResult discriminated outcome valid/invalid; FrameDecodeResult status complete/incomplete/invalid and consumed/examined lengths, frame ownership. Transport capabilities distinguish byte stream, datagram, complete request, correlated response, unsolicited send, disconnect, TLS, control lines and raw wire sends. Optional interfaces expose additional operations, never assume all transports support them.

## Registry and loading
- Registration key (contract type, canonical ID); reject duplicates, validate ID pattern, case policy ordinal lowercase; registry frozen after host build. Extension factory new instance per device/session unless immutable documented service. Do not expose generic IServiceProvider as unrestricted service locator; give scoped resolver.
- Static: composition root registers plugin object or factory via builder. Dynamic: scan explicitly allowed directories for plugin.json, validate path containment and schema, version range and platform, then load entry assembly using dedicated collectible AssemblyLoadContext and AssemblyDependencyResolver. Share canonical public contract assembly from default context to preserve type identity; do not load private copies. Reject missing deps/ambiguous entry type. Registration transactional: stage entries then commit if all valid. Reject incompatible plugins before binding endpoints. Unload only when no live instances/tasks and references released; report if unload not achieved. No hot reload in MVP.
- Manifest declares ID, version, minimum contract version, entry assembly/type, platform list, dependencies and declared capabilities; runtime descriptor cross-checked. Semantic version API policy: breaking contract changes require major version; add optional interfaces rather than changing existing interface methods. Version and package compatibility checked separately. Never trust manifest as security proof.
- Configuration schemas supplied by plugin descriptors. Core validates common selection envelope; plugin validators handle settings and capability composition. Studio can render supported schema subset. Do not make core aware of protocol-specific property names.

## External protocol proof
Create separate sample repository/solution against packed public SDK only. Implement a length-prefixed echo protocol and register `protocol.example.echo` and optional framer. Build DLL + manifest. Start original published host, load profile referencing IDs, send request over in-memory and serial where compatible, verify decoded command and response. Compare engine binary hash before/after. Include positive and negative contract tests; no core source reference. This is a mandatory MVP gate, not postponed to P16.

## Extension safety
Trusted plugins execute with process permissions. Dynamic loading defaults off for embedded SDK unless explicit allowlist; CLI/Studio show trust warning. Process isolation for arbitrary third-party code is future work, not provided by AssemblyLoadContext. Plugin configuration is data only.
