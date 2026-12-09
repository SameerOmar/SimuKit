[![License: Apache 2.0](https://img.shields.io/badge/License-Apache_2.0-blue.svg)](LICENSE)

# SimuKit

**Virtual devices. Real integration tests.**

SimuKit is a .NET 10 framework for configuration-first device simulation and hardware-independent integration testing. JSON profiles define devices; a modular microkernel composes transports, protocols, behavior and providers through public plugin contracts. The current codebase is `0.1.0-alpha`; APIs and schemas remain prerelease.

## Run the quickstarts

Requirements: .NET 10 SDK.

```powershell
dotnet run --project samples/SimuKit.Quickstart.Http
dotnet run --project samples/SimuKit.Quickstart.InMemory
```

The HTTP sample starts a real loopback Kestrel device and sends a fictitious payment. The in-memory sample explicitly selects a bounded in-process transport and prints the binary cash profile ACK. Neither requires external services or serial drivers.

For OS-visible serial, install and configure a supported provider and its prerequisites first; SimuKit does not install drivers. See the [serial quickstart and provider guide](docs/getting-started.md#os-visible-serial-device).

## Documentation

- [Getting started and serial prerequisites](docs/getting-started.md)
- [API reference](docs/api-reference.md)
- [Configuration schema reference](docs/schema-reference.md)
- [External plugin guide](docs/plugin-guide.md)
- [Virtual serial provider guide](docs/providers.md)
- [Contribution workflow](docs/contributing.md)
- [Release readiness](docs/release-readiness.md) and [0.1.0-alpha release notes](docs/releases/0.1.0-alpha.md)
- [Architecture and implementation status](docs/02-architecture.md), [implementation status](docs/implementation-status.md)
- [Phase roadmap](codex/PHASES.md)

## Current capabilities

The repository includes isolated engine sessions, JSON configuration validation, static and opt-in trusted manifest plugin loading, in-memory/serial/HTTP/TCP/UDP/WebSocket transports, reference protocols, generic behavior and fault injection, integration-test helpers, scenarios, recording/replay, CLI, authenticated server/client, and Windows WPF Studio. The exact supported behavior and platform/provider evidence are tracked in [implementation status](docs/implementation-status.md); roadmap completion is not a release-support claim.

## Build and test

On Windows, validate the full solution including WPF:

```powershell
dotnet restore SimuKit.sln
dotnet build SimuKit.sln -c Release --no-restore
dotnet test SimuKit.sln -c Release --no-build
```

On Linux/macOS, use `SimuKit.Headless.slnf`; it excludes Windows-only Studio. See [contributing](docs/contributing.md) for both workflows and reporting requirements.

## Security and license

External plugins execute trusted in-process code. Dynamic loading is explicit and does not sandbox code. Profiles are data, callbacks are allowlisted, and network endpoints default to loopback. Serial drivers/providers are external prerequisites. See [security and release guidance](docs/10-security-release.md). SimuKit is licensed under [Apache-2.0](LICENSE); dependencies and external tools have their own licenses.
