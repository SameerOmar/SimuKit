# API reference

SimuKit's source is the current API authority; this guide indexes implemented public surfaces. All projects target .NET 10. Public contract and SDK types emit XML documentation during build. The repository does not yet publish versioned hosted API pages or stable NuGet packages.

| Project | Purpose | Reference |
|---|---|---|
| `SimuKit.Abstractions` | Plugin contracts, immutable models, diagnostics and extension interfaces | [P01 contract baseline](public-api/P01.md) |
| `SimuKit.PluginHost` | Static registration, catalog and trusted manifest-based loading | [P02 host API](public-api/P02.md), [plugin host guide](plugin-host.md) |
| `SimuKit.Engine` | Isolated sessions, startup/rollback, simulator actor, events, tracing and disposal | [Engine runtime](engine-runtime.md) |
| `SimuKit.Configuration` | JSON workspace/profile loading, schema and semantic diagnostics, immutable documents | [Configuration loader](configuration-loader.md) |
| `SimuKit.Testing` / `.Testing.Defaults` | Host builder and simulator test controls; opt-in default composition | [Testing SDK guide](testing-sdk.md) |
| `SimuKit.Testing.Xunit` | xUnit assertion adapter | [Testing SDK guide](testing-sdk.md) |
| `SimuKit.Scenarios` | Validated multi-simulator scenario execution | [Scenario reference](09-advanced.md#p14-scenario-engine) |
| `SimuKit.Recording` | Bounded JSONL record/replay APIs | [Recording format](recording-format.md) |
| `SimuKit.Server.Contracts` / `.Server.Client` | Versioned remote control and BCL client | [Server application guide](../src/Apps/SimuKit.Server/README.md) |
| `SimuKit.Cli` / `SimuKit.Server` | Application composition roots | [CLI guide](../src/Apps/SimuKit.Cli/README.md), [server guide](../src/Apps/SimuKit.Server/README.md) |
| `SimuKit.Studio.Core` / `.ViewModels` / `.Studio` | Portable Studio logic/view models and Windows-only WPF shell | [Studio guide](08-studio.md) |

Plugin identifiers and capabilities are extensible strings. The engine references abstractions, not concrete plugins. `DefaultPluginSet` is an optional composition convenience; built-in and third-party plugins use the same contracts. The WPF project is the only Windows desktop UI and is not required by headless consumers.

## Core construction

The short path for tests and small applications is documented in [Getting started](getting-started.md). Advanced hosts can load a validated `SimulationDefinition`, supply an `IExtensionResolver`, attach cloned simulator profile documents, and start a `SimulationSession` using `SimulationBuilder`. Startup publishes a session only after adapters and behavior are ready; failure rolls back acquired resources. See the XML docs in `src/Core/SimuKit.Engine` for members and cancellation behavior.

## Compatibility

The current baseline is prerelease `0.1.0-alpha`. Public contract changes are reviewed against [P01](public-api/P01.md), [P02](public-api/P02.md), and [P12](public-api/P12.md); profile schema versions are tracked separately. See [implementation status](implementation-status.md) before relying on platform/provider features.
