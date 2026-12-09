[![License: Apache 2.0](https://img.shields.io/badge/License-Apache_2.0-blue.svg)](https://opensource.org/licenses/Apache-2.0)

# SimuKit

**Virtual devices. Real integration tests.**

SimuKit is an open-source .NET framework being developed for device simulation, protocol emulation, and hardware-independent integration testing. Define virtual devices using JSON, communicate with them over real serial ports or HTTP endpoints, and extend the framework with independently developed C# plugins.

SimuKit is designed for developers building kiosks, IoT applications, industrial automation systems, embedded-device integrations, payment applications and other hardware-dependent software.

> **Project status: architecture / pre-release.** This README describes the intended public API and implementation roadmap. NuGet package names, CLI commands, plugin contracts and usage examples are proposed, not claims of currently published or working software. Consult the repository's implementation status and release notes before using them in production.

## Contents

- [Why SimuKit?](#why-simukit)
- [Features and roadmap](#features-and-roadmap)
- [Architecture](#architecture)
- [Getting started](#getting-started)
- [JSON device profiles](#json-device-profiles)
- [Integration testing](#integration-testing)
- [Virtual serial ports](#virtual-serial-ports)
- [Developing plugins](#developing-plugins)
- [SimuKit Studio](#simukit-studio)
- [CLI and server](#cli-and-server)
- [Building from source](#building-from-source)
- [Security and limitations](#security-and-limitations)
- [Contributing](#contributing)
- [License](#license)

## Why SimuKit?

Hardware-dependent applications are difficult to test when devices are expensive, unavailable, shared between developers, or unable to reproduce intermittent failures on demand. Mocking a device client is useful for unit tests, but it does not exercise the application's actual communication implementation.

SimuKit aims to bridge that gap. A virtual cash acceptor can receive binary commands over an OS-visible virtual COM port; a simulated payment terminal can accept real HTTP requests on an isolated loopback endpoint. Both can expose programmable state, events, faults and communication assertions through the same testing API.

- **Configuration-first:** define common devices without writing C#.
- **Plugin-first:** add compatible protocols, transports and providers without rebuilding the engine.
- **Testing-first:** use the same profiles in automated tests and manual debugging.
- **Headless-first:** no desktop application required for integration tests or CI.
- **Reusable:** share device definitions across applications, teams and execution environments.

## Features and roadmap

The phase numbers identify implementation gates. P00–P10 have code in this repository; see implementation status for actual platform validation and open acceptance gates.

| Capability | Target |
|---|---|
| Public plugin SDK, registry and trusted DLL discovery | P01–P02 |
| Versioned JSON profiles and configuration validation | P03 |
| Isolated sessions, lifecycle, state, rules and events | P04–P05 |
| In-memory test transport, reference codecs/framers, default composition | P06 |
| In-memory, binary and ASCII simulation | P06 |
| Physical/virtual serial adapter with provider-contract resolution | P07 |
| OS-visible virtual-port provider implementations | P08 |
| Loopback HTTP request/response simulation, HTTP/JSON normalization, allowlisted callbacks | P09 |
| Configurable framing, packet fields and checksums | P10 |
| Integration testing SDK and plugin contract tests | P11 |
| Fault injection, traces and diagnostics | P12 |
| **Developer MVP** | **P00–P12** |
| TCP, UDP and WebSocket | P13 |
| Multi-device scenarios | P14 |
| Traffic recording and replay | P15 |
| Advanced scripting and reference protocols | P16 |
| CLI and remote simulation server | P17–P18 |
| WPF Studio | P19 |
| Documentation, packaging and stable release | P20–P21 |

See [implementation phases](codex/PHASES.md) for detailed acceptance gates.

## Architecture

SimuKit uses a Modular Microkernel architecture. The core orchestrates simulation lifecycle, isolated device sessions, processing, scheduling and diagnostics. Plugins implement specialized functionality through public interfaces. Built-in plugins follow the same contracts as third-party plugins.

```mermaid
flowchart TD
    SDK[Testing SDK] --> API[Public simulation API]
    WPF[WPF Studio] --> API
    CLI[CLI / Server] --> API
    API --> Engine[Simulation engine]
    JSON[JSON profiles] --> Config[Configuration engine]
    Config --> Engine
    Engine --> Contracts[Public abstractions]
    Host[Plugin host and registry] --> Contracts
    Serial[Serial transport] --> Contracts
    HTTP[HTTP transport] --> Contracts
    Protocol[Protocol and framing plugins] --> Contracts
    Behavior[Generic and custom behavior] --> Contracts
    Provider[Virtual port providers] --> Contracts
    Fault[Faults and matchers] --> Contracts
```

The arrows from implementations to contracts represent dependency direction. The engine never references concrete plugins, WPF or third-party serial drivers. The application composition root registers the default distribution and optional extensions.

| Extension | Responsibility |
|---|---|
| Transport | Move bytes or complete request envelopes |
| Framing | Identify message boundaries in byte streams |
| Protocol | Decode and encode messages |
| Behavior | Define device state, commands and events |
| Virtual port provider | Allocate and release OS-visible serial endpoints |
| Matcher / response generator | Evaluate rules and construct responses |
| Checksum / fault strategy | Integrity checks and deliberate failures |

```mermaid
sequenceDiagram
    participant A as Application
    participant T as Transport
    participant E as Engine
    participant B as Behavior plugin
    A->>T: Serial bytes or HTTP request
    T->>E: Framed message
    E->>E: Decode protocol
    E->>B: Message and state snapshot
    B-->>E: Action plan
    E->>E: Validate and commit state
    E->>E: Encode, inject faults, schedule
    E->>T: Outbound response
    T-->>A: Response or device event
```

Each device has isolated mutable state and a serialized command/event queue. Different devices can execute concurrently. Delayed sends do not block the device actor. HTTP requests are correlated with at most one response; serial devices may emit unsolicited messages.

## Getting started

### Requirements

- .NET 10 SDK for the planned framework and development environment.
- Windows, Linux or macOS for headless components, subject to transport support.
- Windows for WPF Studio.
- An installed, compatible virtual serial provider for OS-visible virtual serial tests. HTTP and in-memory simulation do not need a serial driver.

### Planned NuGet installation

Once packages are published, install the framework-neutral testing SDK and default plugins:

```bash
dotnet add package SimuKit.Testing
dotnet add package SimuKit.DefaultPlugins
```

For automated virtual serial allocation, additionally install a compatible provider package, for example:

```bash
dotnet add package SimuKit.VirtualPort.SerialLoom
```

The package alone does not install the external driver or application. Follow the provider's setup instructions. Until releases exist, use the source repository and its actual project references.

### First HTTP simulation

Create a console app and place the [payment terminal profile](profiles/payment-terminal.json) in its working directory under `profiles/`. The following is the planned usage pattern; API namespaces will be finalized during implementation.

```csharp
using System.Net.Http.Json;
using System.Text.Json;

await using var simulator = await SimuKitHost.CreateBuilder()
    .AddDefaultPlugins()
    .LoadDevice("profiles/payment-terminal.json")
    .StartAsync();

var terminal = simulator.GetDevice("payment-terminal");
using var http = new HttpClient
{
    BaseAddress = new Uri(terminal.Endpoint.Address)
};
using var response = await http.PostAsJsonAsync(
    "/api/payments", new { amount = 100 });
response.EnsureSuccessStatusCode();
var body = await response.Content.ReadFromJsonAsync<JsonElement>();
Console.WriteLine(body.GetProperty("status").GetString());
```

Expected behavior after implementation: the host binds an available loopback port, matches the payment rule, returns `Approved` with a generated transaction identifier, and updates its simulated transaction totals. Disposing the host closes the endpoint.

## JSON device profiles

A device profile selects its transport, protocol, optional framer and behavior. Rules describe incoming messages, conditions, actions and responses. Events model externally initiated hardware activity.

### Serial example

Save as `profiles/simple-serial.json`. This is an illustrative binary protocol, not a vendor specification.

```json
{
  "$schema": "../schemas/device.schema.json",
  "schemaVersion": "1.0",
  "id": "simple-serial",
  "name": "Example serial device",
  "transport": {
    "plugin": "transport.serial",
    "settings": {
      "portMode": "virtual",
      "baudRate": 9600,
      "dataBits": 8,
      "parity": "None",
      "stopBits": "One",
      "handshake": "None"
    },
    "virtualPort": {
      "plugin": "auto",
      "settings": {
        "clientPort": "auto",
        "simulatorPort": "auto",
        "deleteOnDispose": true
      }
    }
  },
  "protocol": { "plugin": "protocol.binary" },
  "framing": {
    "plugin": "framing.delimiter",
    "settings": {
      "startBytes": "02",
      "endBytes": "03",
      "maximumFrameSize": 1024
    }
  },
  "behavior": {
    "plugin": "behavior.generic",
    "initialState": "Disabled",
    "states": ["Disabled", "Enabled"]
  },
  "rules": [
    {
      "id": "enable",
      "match": { "type": "hex", "value": "02 02 03" },
      "response": {
        "encoding": "hex", "value": "06", "applyFraming": false
      },
      "transitionTo": "Enabled"
    }
  ],
  "defaultResponse": {
    "encoding": "hex", "value": "15", "applyFraming": false
  }
}
```

The application sends `02 02 03` and receives `06` (ACK). An unmatched complete request receives `15` (NAK). `applyFraming: false` prevents the framer from wrapping the raw one-byte ACK. A stream may deliver a frame over several reads; the framing adapter handles this. Use length-based or escaped framing for protocols whose payload may contain delimiter bytes.

### HTTP example

Save as `profiles/simple-http.json`.

```json
{
  "$schema": "../schemas/device.schema.json",
  "schemaVersion": "1.0",
  "id": "simple-http",
  "name": "Example HTTP device",
  "transport": {
    "plugin": "transport.http",
    "settings": { "host": "127.0.0.1", "port": 0, "https": false }
  },
  "protocol": { "plugin": "protocol.http" },
  "behavior": {
    "plugin": "behavior.generic",
    "initialState": "Ready",
    "states": ["Ready"]
  },
  "rules": [
    {
      "id": "status",
      "match": { "method": "GET", "path": "/api/status" },
      "response": {
        "statusCode": 200,
        "body": { "status": "${state}" }
      }
    }
  ],
  "defaultResponse": {
    "statusCode": 404,
    "body": { "error": "No matching rule" }
  }
}
```

Port `0` requests an OS-assigned port. Read the bound address from the running device rather than hardcoding a port. The HTTP adapter uses Kestrel and correlates each request with its response.

### Rules, state and expressions

Rules are evaluated in descending priority, with declaration order breaking ties. The first matching rule wins. Conditions are ANDed. Actions execute in order against a working state copy; templates see the resulting state. Validated changes commit atomically before outbound delivery. A failed send does not automatically undo simulated state.

| Feature | Examples |
|---|---|
| Matchers | Exact HEX, wildcard byte, ASCII, regex, HTTP method/path, headers, JSONPath subset |
| Conditions | Device state, variable equality, numeric comparison |
| Actions | `setVariable`, `increment`, `setState`, `send`, `scheduleEvent`, `triggerEvent` |
| Expressions | `${state}`, `${variables.totalAccepted}`, `${request.body.amount}`, `${parameters.denomination}` |
| Functions | `hex8(...)`, `uuid()`, `utcNow()`; subject to implementation |

An expression occupying a whole JSON value preserves its underlying type. Embedded expressions render text. Expressions are restricted data evaluation, not unrestricted C# or shell execution.

### Device events and faults

The full [cash acceptor profile](profiles/cash-acceptor.json) includes `InsertBanknote` and `JamDevice` events. For example:

```json
{
  "id": "InsertBanknote",
  "requiredState": "Enabled",
  "parameters": {
    "denomination": { "type": "integer", "allowedValues": [10, 20, 50, 100] }
  },
  "actions": [
    { "type": "increment", "variable": "totalAccepted", "value": "${parameters.denomination}" },
    { "type": "send", "encoding": "hex", "value": "02 10 ${hex8(parameters.denomination)} 03", "applyFraming": false }
  ]
}
```

This event belongs inside the cash acceptor's `events` array and requires its declared `totalAccepted` variable. Faults can be activated per test; this example drops the response on the first matching initialization rule:

```json
{
  "id": "initialization-timeout",
  "enabled": false,
  "trigger": { "ruleId": "initialize", "occurrence": 1 },
  "action": { "plugin": "fault.timeout" }
}
```

A fault that suppresses a response may still leave the simulated state changed. Design retry tests to account for that distinction.

### Multiple devices

The [workspace profile](profiles/simulator.json) references both full example device profiles. Relative paths resolve against the owning JSON file. The host validates schemas, plugin settings and capability compatibility before allocating resources.

See [configuration design](docs/05-configuration.md) and [device schema](schemas/device.schema.json) for the baseline format. Plugin-owned settings receive additional validation from their respective plugins.

## Integration testing

SimuKit's testing API is framework-neutral. xUnit, NUnit and MSTest integrations are planned for fixtures and diagnostic output. Use `await using` to release session resources even when an assertion fails.

### HTTP integration test (xUnit)

```csharp
[Fact]
public async Task Payment_Uses_Real_Http_Endpoint()
{
    await using var sim = await SimuKitHost.CreateBuilder()
        .AddDefaultPlugins()
        .LoadDevice("profiles/payment-terminal.json")
        .StartAsync();
    var terminal = sim.GetDevice("payment-terminal");
    using var http = new HttpClient { BaseAddress = new Uri(terminal.Endpoint.Address) };
    using var response = await http.PostAsJsonAsync("/api/payments", new { amount = 100 });
    response.EnsureSuccessStatusCode();
    var body = await response.Content.ReadFromJsonAsync<JsonElement>();
    Assert.Equal("Approved", body.GetProperty("status").GetString());
    terminal.VerifyRuleMatched("process-payment", Times.Once());
    terminal.VerifyVariable("totalProcessed", 100);
}
```

In a real application test, replace the direct HTTP call with the application's payment client or service and inject the simulator endpoint into its configuration. This example tests the communication path, not a real payment processor.

### Serial integration test (xUnit)

```csharp
[Fact]
public async Task Serial_Device_Acknowledges_Enable()
{
    await using var sim = await SimuKitHost.CreateBuilder()
        .AddDefaultPlugins()
        .AddPlugin<SerialLoomPlugin>() // Windows example; use a compatible provider
        .LoadDevice("profiles/simple-serial.json")
        .StartAsync();
    var device = sim.GetDevice("simple-serial");
    using var port = new System.IO.Ports.SerialPort(device.Endpoint.Address, 9600)
    {
        ReadTimeout = 2000,
        WriteTimeout = 2000
    };
    port.Open();
    byte[] request = [0x02, 0x02, 0x03];
    port.Write(request, 0, request.Length);
    Assert.Equal(0x06, port.ReadByte());
    device.VerifyRuleMatched("enable", Times.Once());
}
```

The application uses standard serial I/O rather than a mocked serial client. This test requires an available provider and a compatible OS. Replace the provider registration on Linux/macOS. For full application tests, use your own hardware client in place of `SerialPort`.

### Events, overrides and isolation

```csharp
await using var sim = await SimuKitHost.CreateBuilder()
    .AddDefaultPlugins()
    .AddPlugin<SerialLoomPlugin>()
    .LoadDevice("profiles/cash-acceptor.json")
    .LoadDevice("profiles/payment-terminal.json")
    .ConfigureDevice("payment-terminal", d => d.SetVariable("paymentApproved", false))
    .StartAsync(cancellationToken);
var cash = sim.GetDevice("cash-acceptor");
var terminal = sim.GetDevice("payment-terminal");
// Configure and start your application with the two device endpoints first.
await cash.WaitForRuleAsync("enable", TimeSpan.FromSeconds(5), cancellationToken);
await cash.TriggerEventAsync("InsertBanknote", new { denomination = 50 }, cancellationToken);
cash.VerifyVariable("totalAccepted", 50);
```

This is a workflow fragment: `cancellationToken` comes from the test and the application must actually send the enable command before the wait completes. Trigger completion indicates state commit, not guaranteed delivery to the application. Use bounded waits for application-side events and sent-message assertions where needed.

The planned SDK supports message/rule counts, ordering, state snapshots, fault activation, reset, trace cursors and asynchronous waits. Prefer these waits over arbitrary sleeps. Parallel tests should each own a session and endpoints. Fake time controls simulator scheduling; actual OS communication timeouts still use real time unless the application also injects a clock.

| Testing level | What it validates |
|---|---|
| In-memory | Rules, protocol logic and injectable client abstractions |
| Virtual serial / loopback HTTP | Actual application communication through OS interfaces |
| Physical hardware | Electrical behavior, vendor drivers, real timing and device-specific quirks |

Run in-memory and HTTP tests in normal CI. Run virtual serial tests on provisioned runners, reporting unavailable dependencies explicitly. Keep real hardware validation separate. See [testing design](docs/07-testing.md).

## Virtual serial ports

SimuKit does not implement a kernel-mode serial driver. Its serial transport opens normal serial endpoints using `System.IO.Ports`. An independent provider plugin may create and manage a connected endpoint pair.

```mermaid
flowchart LR
    App[Application under test] <-->|COM41| Pair[Virtual serial pair]
    Pair <-->|COM42| Serial[SimuKit Serial plugin]
    Provider[Virtual port provider plugin] -->|Acquire / release lease| Pair
```

| Provider ID | External dependency | Platform code path | Role |
|---|---|---|---|
| `virtualport.existing` | User-provisioned pair | Windows/Linux/macOS code path | Non-owned endpoints; POC pair required |
| `virtualport.serialloom` | SerialLoom CLI | Windows candidate | Owned virtual pair; POC pending |
| `virtualport.socat` | socat CLI | Linux/macOS candidate | Owned PTY pair; POC pending |
| `virtualport.com0com` | com0com | Not implemented | Evaluated; not selected |
| `virtualport.nativepty` | Native OS APIs | Unix-like systems | Future provider |

Provider code is opt-in and does not bundle or install external tools or drivers. P08 OS-level byte/parallelism/cleanup proof-of-concept tests are gated by explicit environment variables. No OS support claim is made until those tests run on a configured trusted runner. Never disable OS security features merely to satisfy a test prerequisite.

The `transport.virtualPort` selection can explicitly choose a plugin or use `auto`. Automatic resolution filters registered providers by platform, capability, availability and workspace preference. It never silently substitutes in-memory transport for real serial I/O.

```json
{
  "plugin": "virtualport.socat",
  "requiredCapabilities": {
    "dynamicAllocation": true
  },
  "settings": {
    "clientPort": "auto",
    "simulatorPort": "auto",
    "deleteOnDispose": true
  },
  "providerSettings": {
    "virtualport.socat": { "executablePath": "/usr/bin/socat" }
  }
}
```

Use this object as `transport.virtualPort` in a serial profile. `settings` contains common lease options; `providerSettings` holds provider-specific settings keyed by extension ID. The provider owns the lease lifecycle, including rollback on failed allocation. SimuKit closes its serial handle before releasing the lease. Existing externally managed ports must never be deleted. See [transport design](docs/06-transports.md) for provider validation and ownership rules.

`DefaultPluginSet` registers `virtualport.existing` only. Register `new SerialLoomVirtualPortPlugin()` or `new SocatVirtualPortPlugin()` explicitly when that external tool is installed and configured. `new VirtualPortProvidersPlugin()` registers all three provider IDs.

## Developing plugins

SimuKit's goal is to allow external developers to extend the framework without modifying or recompiling its core. You can write a custom transport, framing algorithm, protocol adapter, device behavior, virtual port provider, matcher, checksum provider or fault strategy. A plugin may register more than one extension.

### 1. Create a plugin project

After the public SDK is published:

```bash
dotnet new classlib -n Acme.SimuKit.Extensions -f net10.0
cd Acme.SimuKit.Extensions
dotnet add package SimuKit.PluginSdk
```

During framework development, reference the actual public SDK project or a locally packed SDK. Do not reference `SimuKit.Engine`, WPF or concrete built-in adapters. Use the public contracts and the scoped extension context instead.

Suggested layout:

```text
Acme.SimuKit.Extensions/
├── Acme.SimuKit.Extensions.csproj
├── AcmePlugin.cs
├── AcmeChecksum.cs
├── AcmeChecksumFactory.cs
├── settings.schema.json
├── plugin.json
└── tests/
```

### 2. Understand the extension contracts

The following excerpts match the architecture baseline. Supporting types and namespace placement will be finalized in P01; the installed SDK is authoritative once available.

```csharp
public interface ISimulatorPlugin
{
    PluginDescriptor Descriptor { get; }
    void Register(IPluginRegistry registry);
}

public interface IExtensionFactory<T> where T : class
{
    T Create(ExtensionContext context, JsonElement settings);
}

public interface IPluginRegistry
{
    void Register<TContract>(
        string id,
        IExtensionFactory<TContract> factory,
        ExtensionDescriptor descriptor) where TContract : class;
}
```

The registry key is the contract type and a unique lowercase namespaced identifier. A descriptor describes the extension's version, capabilities, platform requirements and configuration schema. Factories produce isolated instances unless they explicitly document a safe immutable implementation.

### 3. Implement a small custom extension

A checksum extension is a useful first plugin because it has a small, independently testable contract. The following XOR example returns one byte and does not depend on engine internals.

```csharp
using System.Text.Json;

// Resolve SimuKit contract namespaces from the actual SDK.
public sealed class AcmeChecksum : IChecksumProvider
{
    public byte[] Compute(ReadOnlySpan<byte> payload, JsonElement options)
    {
        byte checksum = 0;
        foreach (byte value in payload)
            checksum ^= value;
        return [checksum];
    }
}

public sealed class AcmeChecksumFactory : IExtensionFactory<IChecksumProvider>
{
    public IChecksumProvider Create(ExtensionContext context, JsonElement settings)
        => new AcmeChecksum();
}
```

Register the extension using the public registry. The `BuildDescriptor()` call below is intentionally an integration point: construct the descriptor using the actual SDK API, declaring the contract type, extension ID, version and settings schema. It is not a built-in SDK method.

```csharp
public sealed class AcmePlugin : ISimulatorPlugin
{
    public PluginDescriptor Descriptor => new(
        "acme.extensions",
        new Version(1, 0, 0),
        new Version(1, 0, 0),
        null);

    public void Register(IPluginRegistry registry)
    {
        registry.Register<IChecksumProvider>(
            "checksum.acme.xor",
            new AcmeChecksumFactory(),
            BuildDescriptor());
    }
    // Implement BuildDescriptor() against the published SDK.
}
```

This example illustrates a proposed registration flow, not a complete compilable project. Once registered, a configurable protocol that accepts a checksum provider can resolve `checksum.acme.xor` using the extension resolver. The core does not need to know the checksum algorithm.

### 4. Implement a custom protocol

Use a protocol adapter for wire formats or semantic transformations that cannot be expressed by the configurable binary/ASCII/HTTP profiles.

```csharp
public interface IProtocolAdapter
{
    ProtocolDecodeResult Decode(
        TransportEnvelope completeFrame,
        ProtocolContext context);

    TransportEnvelope Encode(
        ProtocolMessage message,
        ProtocolContext context);
}

public interface IFramingAdapter
{
    FrameDecodeResult TryReadFrame(
        ReadOnlySequence<byte> buffer,
        FramingContext context);

    ReadOnlyMemory<byte> Frame(
        ReadOnlyMemory<byte> payload,
        FramingContext context);
}
```

For an illustrative length-prefixed echo protocol, define a one-byte payload length followed by the payload. The framing adapter extracts exactly `length + 1` bytes, retains incomplete frames and rejects invalid or oversized lengths. For a received frame `03 45 43 48`, the protocol adapter decodes the three payload bytes and exposes a logical command such as `Echo`. The behavior adapter can return an echo response, and the encoding/framing stages rebuild the outgoing message. Assign responsibility for the length prefix to the framer or the protocol, never both.

Implementation requirements:

- Validate lengths, checksums, byte ordering and required fields before parsing.
- Return structured invalid/incomplete outcomes rather than throwing for ordinary malformed input.
- Preserve raw bytes, correlation and connection metadata where relevant.
- Avoid retaining borrowed buffers after decoding; copy or transfer ownership according to the contract.
- Keep per-device and per-connection state isolated; do not assume a read equals a packet.
- Register a factory under an ID such as `protocol.acme.echo`; register its framer separately if required.
- Declare supported transport capabilities and supply a settings schema/validator.

A device profile can then select those extensions by identifier:

```json
{
  "protocol": { "plugin": "protocol.acme.echo" },
  "framing": { "plugin": "framing.acme.length" }
}
```

These are fragments for a complete device profile, not standalone configuration files. The custom behavior or matching rules must also support the decoded command. See [public plugin SDK](docs/04-plugin-sdk.md) and [engine design](docs/03-engine.md) for the complete design contracts.

### 5. Implement a virtual serial port provider

A virtual port provider is independent from the Serial Transport plugin. Its job is endpoint management, not device behavior or byte parsing.

```csharp
public interface IVirtualSerialPortProvider
{
    string Id { get; }
    VirtualPortCapabilities Capabilities { get; }
    Task<ProviderAvailability> CheckAvailabilityAsync(CancellationToken ct);
    Task<IVirtualSerialPortLease> AcquireAsync(
        VirtualSerialPortOptions options, CancellationToken ct);
}

public interface IVirtualSerialPortLease : IAsyncDisposable
{
    string Id { get; }
    string ProviderId { get; }
    string ClientPort { get; }
    string SimulatorPort { get; }
    bool IsOwned { get; }
}
```

Implement the provider using an installed driver, CLI, local service or native OS API. Register an `IExtensionFactory<IVirtualSerialPortProvider>` under a unique ID, for example `virtualport.acme`. Validate capabilities honestly; do not claim hardware line emulation if the underlying tool cannot provide it.

The provider should reserve ports atomically across processes, respect cancellation, roll back partial allocations, detect conflicts, and dispose only owned resources. Use argument-list based process invocation and trusted executable paths; never construct shell commands from profile data. Test all byte values, bidirectional transfer, concurrent allocations, interrupted creation, disposal and existing-port preservation.

### 6. Static registration

For embedded applications and integration tests, explicit registration is the preferred approach:

```csharp
await using var sim = await SimuKitHost.CreateBuilder()
    .AddDefaultPlugins()
    .AddPlugin<AcmePlugin>()
    .LoadDevice("profiles/my-device.json")
    .StartAsync();
```

Reference the plugin package or project in the host. Static registration makes dependencies explicit and does not require directory scanning.

### 7. Dynamic plugin loading

For Studio, CLI or server hosting, package the DLL, dependency files and a manifest in a trusted directory. Example manifest:

```json
{
  "id": "acme.extensions",
  "name": "Acme SimuKit Extensions",
  "version": "1.0.0",
  "minimumContractVersion": "1.0.0",
  "entryAssembly": "Acme.SimuKit.Extensions.dll",
  "entryType": "Acme.SimuKit.Extensions.AcmePlugin"
}
```

The fully qualified entry type must match the actual compiled class. The version numbers are illustrative and must be replaced with the supported contract range.

```text
plugins/
└── acme.extensions/
    ├── plugin.json
    ├── Acme.SimuKit.Extensions.dll
    ├── Acme.SimuKit.Extensions.deps.json
    ├── settings.schema.json
    └── required dependency assemblies
```

Build/package against the public SDK and preserve the dependency layout required by `AssemblyDependencyResolver`. The host shares the canonical contract assembly rather than loading a private incompatible copy. Enable external loading explicitly in a workspace's `plugins` settings and configure trusted paths according to the host policy. Dynamic loading is disabled by default for embedded SDK use.

The loader validates the manifest, paths, platform and contract version, resolves dependencies, registers extensions transactionally, and rejects duplicates. `AssemblyLoadContext` is not a security sandbox: in-process plugins run with the host's permissions. Only load trusted code.

See [plugin manifest schema](schemas/plugin.schema.json).

### 8. Test and distribute your plugin

Write unit tests for parsing, encoding and edge cases; add integration tests using the actual transport and public SDK. For the checksum example:

```csharp
[Fact]
public void Xor_Checksum_Is_Correct()
{
    var checksum = new AcmeChecksum();
    byte[] result = checksum.Compute([0x01, 0x02, 0x03], default);
    Assert.Equal(new byte[] { 0x00 }, result);
}
```

The planned `SimuKit.PluginContractTests` package will supply reusable contract suites. Validate malformed input, round trips, cancellation, resource ownership, concurrency and configuration compatibility as appropriate to the extension type. Test dynamic loading with the actual published host and without referencing its internals.

Publish the plugin as an independent NuGet package or a DLL distribution. Document supported contract versions, platforms, external dependencies, configuration examples and license. Use your own namespaced IDs and package prefix; do not imply official endorsement. A compatible plugin must work against an unchanged engine binary.

## SimuKit Studio

The planned Windows desktop application uses WPF, MVVM and CommunityToolkit.Mvvm. It is a consumer of the same public engine API used by tests, not a separate simulator implementation.

| Workspace | Planned functions |
|---|---|
| Devices | Import, configure, start and stop virtual devices |
| Configuration | JSON editor, schema validation and plugin-driven forms |
| Protocols | Inspect and define binary packet structures |
| Rules and state | Configure responses, variables and state transitions |
| Events and faults | Trigger banknotes, scans, errors and timeouts |
| Traffic | Inspect HEX, ASCII, JSON and communication history |
| Plugins and ports | Inspect availability, settings and diagnostics |
| Scenarios and reports | Execute workflows and review test traces |

Plugin schemas should enable generic configuration forms without requiring Studio to be rebuilt. Specialized WPF extensions may be introduced separately; the headless framework must remain UI-independent. See [Studio design](docs/08-studio.md).

## CLI and server

Planned commands after P17:

```bash
simukit validate profiles/payment-terminal.json
simukit run profiles/simulator.json
simukit plugins list
simukit providers doctor
simukit scenario run scenarios/payment-success.json
```

The CLI is intended for headless simulations and CI. It reports readiness, allocated endpoints and meaningful exit codes. The planned server exposes a versioned management API for sessions, device events, faults and trace queries. Remote access requires explicit network configuration and authentication; network simulation endpoints are distinct from the management API. See [advanced design](docs/09-advanced.md).

## Building from source

The repository is initially an architecture baseline. Once the solution and projects exist (P00 onward), the standard development workflow will be:

```bash
dotnet restore SimuKit.sln
dotnet build SimuKit.sln -c Release --no-restore
dotnet test SimuKit.sln -c Release --no-build
```

Run the full WPF solution on Windows. On Linux/macOS, use the headless projects or headless solution filter provided by the implementation. Do not claim WPF runtime tests pass on non-Windows runners. Virtual serial tests require provisioned providers and should be reported separately from ordinary unit tests.

### Planned package structure

| Package family | Role |
|---|---|
| `SimuKit.Abstractions`, `SimuKit.PluginSdk` | Shared public contracts |
| `SimuKit.Engine`, `SimuKit.PluginHost`, `SimuKit.Configuration` | Runtime and configuration infrastructure |
| `SimuKit.DefaultPlugins` | Convenience registration for default plugins |
| `SimuKit.Transport.Serial`, `.Http`, `.InMemory` | Initial transports |
| `SimuKit.Protocol.*`, `SimuKit.Framing` | Protocol processing |
| `SimuKit.Behavior.Generic` | Declarative JSON behavior |
| `SimuKit.VirtualPort.*` | Optional infrastructure provider packages |
| `SimuKit.Testing`, `SimuKit.Testing.Xunit`, `.NUnit`, `.MSTest` | Testing API and framework helpers |
| `SimuKit.PluginContractTests` | Extension conformance tests |
| `SimuKit.Cli`, `SimuKit.Server`, `SimuKit.Studio` | Application hosts |

Package names are proposed and publication/availability has not been established.

### Engineering documentation

| Document | Content |
|---|---|
| [AGENTS.md](AGENTS.md) | Repository-wide development rules for Codex and contributors |
| [Product requirements](docs/01-product.md) | Scope and acceptance criteria |
| [High-level architecture](docs/02-architecture.md) | Modules and dependencies |
| [Engine design](docs/03-engine.md) | Domain, lifecycle and concurrency |
| [Plugin SDK](docs/04-plugin-sdk.md) | Extension contracts and loading |
| [Configuration](docs/05-configuration.md) | JSON semantics |
| [Transports](docs/06-transports.md) | Serial, HTTP and endpoint providers |
| [Testing](docs/07-testing.md) | Integration SDK and test gates |
| [Studio](docs/08-studio.md) | WPF design |
| [Advanced features](docs/09-advanced.md) | Scenarios, replay, CLI and server |
| [Security and release](docs/10-security-release.md) | Security, packaging and governance |
| [Development phases](codex/PHASES.md) | Incremental implementation plan |

## Security and limitations

SimuKit is a development and testing tool, not a certified substitute for physical devices or safety-critical validation.

- Bind simulated HTTP endpoints to loopback by default; enable remote access deliberately.
- Load only trusted plugins. Dynamic assembly loading is not isolation from malicious code.
- Treat profiles, captured traffic and response templates as potentially untrusted data. Enforce limits and do not execute arbitrary shell commands.
- Use synthetic payment and personal data. Do not capture credentials, cardholder data or medical information by default.
- Restrict outbound callbacks to explicitly permitted targets; use timeouts and bounded payloads.
- Virtual serial communication does not necessarily reproduce electrical characteristics, modem control lines, device firmware timing, USB enumeration or proprietary vendor SDK behavior.
- No third-party driver is installed silently. Review the applicable license and system requirements for every provider.
- Prefer versioned configurations, deterministic seeds, bounded queues and explicit failure diagnostics.

Report security issues privately through the repository's security reporting channel once configured. Avoid posting exploit details or sensitive traces in public issues.

## Contributing

Contributions are welcome, especially transport and protocol plugins, device profiles, integration tests, documentation and platform compatibility reports.

1. Open an issue describing the problem or proposed feature.
2. Read `AGENTS.md` and the relevant architecture documents.
3. Fork the repository and create a focused branch.
4. Implement changes with tests and updated documentation.
5. Run the applicable build, unit, integration and architecture checks.
6. Submit a pull request with test outcomes, compatibility notes and any remaining limitations.

Keep concrete plugins outside the engine dependency graph. Preserve public contract compatibility, do not add protocol-specific branches to the core, and document breaking changes through the project's architecture decision process. New protocol plugins should be demonstrably usable without rebuilding the engine. Do not include proprietary vendor documentation or recorded sensitive device data without permission.

## License

**Recommended project license: Apache License 2.0** (`Apache-2.0`), pending confirmation in the repository's root `LICENSE` file. This permissive license is intended to encourage commercial use and independent open-source or proprietary plugins while providing an explicit patent grant under its terms.

[Read the Apache License 2.0](https://www.apache.org/licenses/LICENSE-2.0).

The actual repository license governs distribution. Third-party drivers, dependencies and plugins retain their own licenses and notice requirements. The earlier architecture baseline proposed MIT; if Apache 2.0 is adopted, update the architecture documents, package metadata and release instructions consistently before publishing. Do not interpret a plugin boundary as automatically resolving third-party licensing obligations.

---

**SimuKit — Virtual devices. Real integration tests.**

