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
public interface ISdkInvocationAdapter : IAsyncDisposable {
    ValueTask<string> OpenAsync(string connectionId, CancellationToken ct);
    ValueTask<SdkInvocationResult> InvokeAsync(SdkFunctionInvocation invocation, CancellationToken ct);
    ValueTask CloseAsync(string logicalHandle, CancellationToken ct);
}
public interface ISimulatorBehaviorAdapter : IAsyncDisposable {
    ValueTask InitializeAsync(SimulatorContext context, CancellationToken ct);
    ValueTask<SimulatorActionPlan> HandleMessageAsync(ProtocolMessage message, SimulatorSnapshot snapshot, CancellationToken ct);
    ValueTask<SimulatorActionPlan> HandleEventAsync(SimulatorEvent evt, SimulatorSnapshot snapshot, CancellationToken ct);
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

`ISdkInvocationAdapter` and its factory are optional public contracts for a
portable SDK invocation extension. Function IDs are extensible strings;
arguments use explicit typed values and input/output directions; logical
handles are opaque strings and never native pointers. Invocation arguments are
bounded to 256 entries, byte values to 16 MiB, strings to 1 MiB, and requested
timeouts to ten minutes. `SdkInvocationRuntime` permits up to 1,024 distinct
connection scopes over its lifetime by default. The contract does not define a native ABI or SDK
history/fault policy. `SdkInvocationRuntime` in Engine manages scoped logical
handles, serializes calls per connection, enforces the requested timeout, and
retains bounded metadata-only history without argument or return payloads.
Hosts may inject up to 16 `ISdkInvocationFaultStrategy` instances; strategies
can continue, delay using the Engine clock, or return a bounded synthetic error
before adapter invocation. Native bridge generation and profile-driven fault
selection remain future work.

`IFaultInjectionStrategy` implementations resolve from each fault's `action.plugin` identifier. Evaluation is synchronous and must not perform external I/O. The engine serializes calls per simulator, bounds returned envelopes, schedules requested delays through its scheduler, checks disconnect capability, and disposes each per-fault instance with the simulator runtime. Factories should reject invalid settings when created.

`VirtualPortManagementCapabilities` independently reports pair enumeration,
creation, reservation, owned deletion, and orphan detection. Studio must check
these flags before exposing an operation. Enumeration returns only pairs the
provider can identify; OS-visible unpaired ports are not evidence of orphaned
provider resources. Disposing an acquired lease may clean up a pair only when
the lease reports provider ownership and the caller requested that cleanup.

Additional extensions: middleware (async next delegate, cancellation, order), trace sink, replay provider, report exporter, test assertion provider, storage provider; implement when needed, avoid prematurely freezing unstable signatures. ExtensionDescriptor includes contract type, namespaced ID, version, schema URI/content, UI hints, capabilities and platform support. Context exposes scoped resolver, TimeProvider, diagnostics, safe resource policy; no internal engine state mutation. SimulatorActionPlan is declarative, includes proposed state/variable changes, scheduled events, outgoing responses and diagnostics. Core validates bounds and capabilities. ProtocolDecodeResult discriminated outcome valid/invalid; FrameDecodeResult status complete/incomplete/invalid and consumed/examined lengths, frame ownership. Transport capabilities distinguish byte stream, datagram, complete request, correlated response, unsolicited send, disconnect, TLS, control lines and raw wire sends. Optional interfaces expose additional operations, never assume all transports support them.

### Committed actions and outbound webhooks

The optional `ICommittedActionExecutor` capability is resolved per simulator when a
validated profile contains plugin actions. The engine invokes it after the
behavior plan and simulator snapshot have committed. Executors receive detached,
secret-redacted request/response/profile context and cannot alter the committed
state. The `SimuKit.Webhooks` plugin uses this hook to enqueue notifications on a
bounded per-simulator queue; HTTP delivery runs asynchronously, retries transient
failures, and stores bounded secret-free history. It composes independent
`IWebhookPayloadFormatter` and `IWebhookSignatureProvider` extensions, so new
provider formats do not require engine changes. Invalid request-derived callback
destinations are rejected and recorded without failing the already-committed
simulator transition. HTTP redirects and proxy use are disabled; destinations
are loopback literals unless an explicit private-IP allowlist is supplied.

This generic action contract is distinct from a core payment abstraction. The
built-in payment payloads are example extensions, and their provider SDK
compatibility claims must remain scoped to the tests that actually use those
SDKs.

## Registry and loading
- Registration key (contract type, canonical ID); reject duplicates, validate ID pattern, case policy ordinal lowercase; registry frozen after host build. Extension factory new instance per simulator/session unless immutable documented service. Do not expose generic IServiceProvider as unrestricted service locator; give scoped resolver.
- Static: composition root registers plugin object or factory via builder. Dynamic: scan explicitly allowed directories for plugin.json, validate path containment and schema, version range and platform, then load entry assembly using dedicated collectible AssemblyLoadContext and AssemblyDependencyResolver. Share canonical public contract assembly from default context to preserve type identity; do not load private copies. Reject missing deps/ambiguous entry type. Registration transactional: stage entries then commit if all valid. Reject incompatible plugins before binding endpoints. Unload only when no live instances/tasks and references released; report if unload not achieved. No hot reload in MVP.
- Manifest declares ID, version, minimum contract version, entry assembly/type, platform list, dependencies and declared capabilities; runtime descriptor cross-checked. Semantic version API policy: breaking contract changes require major version; add optional interfaces rather than changing existing interface methods. Version and package compatibility checked separately. Never trust manifest as security proof.
- Configuration schemas supplied by plugin descriptors. Core validates common selection envelope; plugin validators handle settings and capability composition. Studio can render supported schema subset. Do not make core aware of protocol-specific property names.

### Studio editor contributions

Studio editor extensions are separate from simulation plugin contracts and are
not required by headless hosts. `IStudioEditorContribution` declares a stable
editor ID and document kind in `SimuKit.Studio.Extensions`. A contribution may
also implement `IStudioEditorSchemaContribution` and provide a JSON Schema
object for the document. When no Avalonia presenter is registered, the Avalonia
host generates controls recursively through object properties for string, integer, number, and
boolean fields, including typed enum choices, descriptions, displayed defaults,
numeric minimum/maximum, and string minimum/maximum lengths. String arrays have
graphical add/remove controls, min/max item counts, item length checks, and
`uniqueItems` enforcement for string values. Integer and number arrays use typed
text inputs with numeric bounds, while boolean arrays use checkboxes; scalar arrays
also apply schema defaults for new items, min/max item counts, and `uniqueItems`.
Arrays of objects support graphical add/remove rows and scalar
child fields, including typed enums, displayed defaults, and the same
numeric/string edit-time constraints. Nested object properties inside array
items are rendered recursively with scalar child controls and synchronized
through canonical JSON Pointer array indices. Nested arrays and unsupported item
fields remain editable through advanced JSON and are preserved.
Displayed defaults do not add absent values to the document until a user edits
that field. Complex item schemas and unsupported properties remain in the
advanced JSON editor. Host document sessions can target properties through existing array items by
canonical numeric JSON Pointer indices; they do not append, remove, or shift array entries. Missing
object parents can still be created, while paths through scalar parents are rejected.
Both editing paths update the same isolated document
session, preserving fields outside the generated form; the host remains
responsible for validation and commit. The portable contracts do not reference
Avalonia, and the optional presenter contract lives in the Avalonia UI layer.
An Avalonia presenter whose view needs asynchronous cleanup should return a view
that implements `IAsyncDisposable`; the host awaits cleanup of replaced and active
views before disposing its services. View cleanup must be idempotent because
visual detachment may begin release before the host awaits it during shutdown.

Avalonia companions may be loaded from `studio-editor.json` manifests at a
configured root or one directory below it. The host loads them only when
`Studio:EditorExtensions:DynamicLoadingEnabled` is true and the companion's
editor ID and exact discovery directory are both allowlisted through
`TrustedEditorIds` and `TrustedDirectories`. Loading uses a collectible
`AssemblyLoadContext`, shares the Studio/Avalonia contract assemblies with the
host, and rejects paths that escape the companion directory or traverse
reparse points. Manifests are limited to 32 KiB, reject unknown fields, and are
read asynchronously with cancellation. Companion discovery is part of host
startup, so catalogs are not resolved until loading has completed; failed
startup awaits cleanup of already-created companions. This load context is not
a sandbox: trusted companion code runs with the Studio process permissions.
Companions are released when the host shuts down; hot replacement is not
supported.

The corresponding .NET configuration keys are
`Studio:EditorExtensions:DynamicLoadingEnabled`,
`Studio:EditorExtensions:DiscoveryDirectories:0`,
`Studio:EditorExtensions:TrustedDirectories:0`, and
`Studio:EditorExtensions:TrustedEditorIds:0` (use later numeric indices for
additional entries). Loading remains disabled unless the Boolean flag is true
and every discovered editor and directory is explicitly trusted.

Example manifest (`studio-editor.json`):

```json
{
  "schemaVersion": 1,
  "editorId": "vendor.simulator-editor",
  "assembly": "Vendor.SimulatorEditor.dll",
  "contributionType": "Vendor.SimulatorEditor.SimulatorEditorContribution",
  "presenterType": "Vendor.SimulatorEditor.Avalonia.SimulatorEditorPresenter"
}
```

The manifest structure is validated by [`studio-editor.schema.json`](../schemas/studio-editor.schema.json).
Both named types must be public concrete implementations with public
parameterless constructors, and their contribution/presenter editor IDs must
match the manifest's `editorId`.

## External protocol proof
Create separate sample repository/solution against packed public SDK only. Implement a length-prefixed echo protocol and register `protocol.example.echo` and optional framer. Build DLL + manifest. Start original published host, load profile referencing IDs, send request over in-memory and serial where compatible, verify decoded command and response. Compare engine binary hash before/after. Include positive and negative contract tests; no core source reference. This is a mandatory MVP gate, not postponed to P16.

## Extension safety
Trusted plugins execute with process permissions. Dynamic loading defaults off for embedded SDK unless explicit allowlist; CLI/Studio show trust warning. Process isolation for arbitrary third-party code is future work, not provided by AssemblyLoadContext. Plugin configuration is data only.
