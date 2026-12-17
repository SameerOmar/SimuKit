# 02 — High-level architecture

## Context
```mermaid
flowchart LR
 App[Application under test] <-->|Serial / HTTP / network| End[Transport plugins]
 Tests[Integration tests] --> API[Public host API]
 StudioApp[SimuKit Studio] --> API
 CLI[CLI] --> API
 Server[Remote control server] --> API
 API --> Kernel[Simulation microkernel]
 Kernel --> End
 Kernel --> Registry[Plugin registry and factories]
 JSON[Versioned JSON profiles] --> Config[Configuration loader]
 Config --> API
 Registry --> Plugins[Independent extension implementations]
```

Logical layers: public contracts, runtime orchestration, configuration, plugins, composition/distribution, consumers. The engine orchestrates runtime behavior; the generic rule interpreter is a plugin. Serial and HTTP are transport plugin IDs, not branches in engine code. Transport and protocol are different layers (HTTP adapter preserves request metadata; protocol.http normalizes it). A plugin may register several capabilities.

## Dependency graph (compile time)
```mermaid
flowchart TD
 Engine --> Abstractions
 PluginHost --> Abstractions
 Configuration --> Abstractions
 PluginSdk --> Abstractions
 Serial --> Abstractions
 HTTP --> Abstractions
 GenericBehavior --> Abstractions
 VirtualProvider --> Abstractions
 DefaultPlugins --> Serial
 DefaultPlugins --> HTTP
 DefaultPlugins --> GenericBehavior
 DefaultPlugins --> ReferencePlugins
 Testing --> Engine
 Testing --> Abstractions
 StudioApp --> StudioHosting
 StudioApp --> StudioViewModels
 StudioHosting --> DefaultPlugins
 CLI --> Engine
 CLI --> DefaultPlugins
 Server --> Engine
 Server --> DefaultPlugins
 Server --> Testing
 Server --> ServerContracts
 ServerClient --> ServerContracts
 Studio --> StudioViewModels
 StudioViewModels --> StudioCore
 StudioCore --> Configuration
 StudioCore --> Testing
```
Domain is internal or BCL-only shared value contracts; avoid cycles. PluginSdk is a convenience package referencing the canonical contract assembly, not a second copy of interfaces. Composition roots register plugins explicitly; `DefaultPlugins` excludes driver-installing components, includes Existing provider. Testing API uses public engine API, no direct WPF or specific provider dependency. Cross-platform solution filter excludes WPF.

`SimuKit.Server.Contracts` contains BCL-only versioned wire models. `SimuKit.Server.Client` depends only on those models and BCL HTTP/WebSocket APIs. The ASP.NET Core server is an application composition root and may compose the Testing SDK and selected virtual-port providers; neither server nor client is referenced by Engine or plugin contracts.

Studio is split into a portable desktop composition root (`src/Apps/SimuKit.Studio`), portable `Studio.Hosting`, `Studio.ViewModels`, and `Studio.Core` services. The core uses the canonical configuration loader and Testing SDK; only application composition selects `DefaultPlugins` and resolves trusted dynamic extensions. Neither core nor view models reference desktop UI frameworks or concrete optional UI companions. The former WPF application remains in the solution as a migration reference while visual and functional acceptance continues.

## Repository structure
```
src/Core/SimuKit.Abstractions
src/Core/SimuKit.Domain
src/Core/SimuKit.Engine
src/Core/SimuKit.PluginHost
src/Core/SimuKit.PluginSdk
src/Core/SimuKit.Configuration
src/Plugins/Transports/SimuKit.Transport.{InMemory,Serial,Http,Tcp,Udp,WebSocket}
src/Plugins/Protocols/SimuKit.Protocol.{Binary,Ascii,Http,Json,Configurable,Modbus,CcTalk,EscPos}
src/Plugins/VirtualPorts/SimuKit.VirtualPort.{Existing,SerialLoom,Com0Com,Socat,NativePty}
src/Plugins/SimuKit.{Framing,Checksums,Matchers,ResponseGenerators,Behavior.Generic,FaultInjection,Scripting}
src/Features/SimuKit.{Scenarios,Recording,Replay,Proxy,Diagnostics,Reporting}
src/Distribution/SimuKit.DefaultPlugins
src/SDK/SimuKit.Testing
src/SDK/SimuKit.Testing.{Xunit,NUnit,MSTest}
src/SDK/SimuKit.PluginContractTests
src/Apps/SimuKit.{Cli,Server,Client,Studio}
src/Apps/SimuKit.Studio.{Core,Controls,ViewModels}
tests/{Unit,Integration,Architecture,Contract,EndToEnd,Performance}
samples/{SerialClient,HttpClient,ExternalPlugin}
profiles/ schemas/ docs/ codex/
```
Braces denote separate projects; create only as needed. Use Directory.Build.props, Directory.Packages.props, global.json, solution filters, CI. Public SDK should not expose third-party concrete types. Package names proposed, verify before publication.

## Runtime composition
Workspace -> validated immutable simulator definitions -> session factory -> adapter factories -> each simulator instance owns transport, framing context per connection, protocol session, behavior instance, bounded mailbox and cancellation scope. Session owns timer scheduler, trace budget, endpoint leases and simulator registry. Global host owns immutable registry and plugin load contexts. Configuration override produces a new immutable definition. No mutable singleton simulator state.

## Deployment
| Mode | Components | Platform |
|---|---|---|
| Embedded | Engine + selected plugins in test/application process | .NET supported OS |
| Desktop Studio | Avalonia composition root + engine | Windows/Linux/macOS, subject to transport/provider support |
| WPF migration reference | Existing WPF app and reference-only views | Windows only; temporary |
| CLI | headless host | Windows/Linux/macOS subject to plugins |
| Server | ASP.NET control plane + session hosts | same |
| Docker | headless network/in-memory, optional explicitly configured PTY | Linux containers |

Management and simulated traffic endpoints are separate; server APIs authenticate control operations; emulated endpoints may deliberately simulate authentication failures without affecting management auth. Default bind loopback.

## Architectural decisions
- ADR-001 Microkernel with adapter contracts; avoid reflection in hot path; dynamic discovery at startup. New compatible plugin needs no core modification. Novel transport semantics may require versioned contract evolution.
- ADR-002 JSON-first; explicit semantics, schema extension hooks, no executable arbitrary code in profile.
- ADR-003 Per-simulator single-reader actor; parallel across simulators; I/O independent from state mutation; bounded queues.
- ADR-004 Virtual ports independent lease providers, not driver dependencies; no silent fallback.
- ADR-005 records the historical WPF/MVVM consumer decision; superseded for the Studio presentation by ADR-024. No UI types in runtime contracts.
- ADR-006 In-process trusted plugins only in MVP; later process isolation for untrusted code; dynamic loading not sandbox.
- ADR-007 TimeProvider for engine-controlled timing; OS timeout behavior remains real.
- ADR-008 Local persistence optional; JSON profiles and bounded memory required, SQLite only for Studio history/indexes if justified.
- ADR-009 Default HTTP real Kestrel rather than fake HttpMessageHandler; in-memory mode explicitly distinct.
- ADR-010 Separate raw inbound frames from decoded payloads; never add delimiters twice; raw wire responses explicit.
- ADR-011 MIT proposed for original SimuKit code; third-party licensing and naming clearance before publish.
