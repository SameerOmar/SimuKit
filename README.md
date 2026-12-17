[![License: Apache 2.0](https://img.shields.io/badge/License-Apache_2.0-blue.svg)](LICENSE)

# SimuKit

**Virtual systems. Real integration tests.**

SimuKit is an open-source, cross-platform, plugin-based .NET framework for system simulation, protocol emulation, and integration testing. Simulate hardware peripherals, APIs, external services, and communication endpoints using JSON configurations, extensible plugins, graphical editors, and a powerful testing SDK. The current codebase is `0.1.0-alpha`; APIs and schemas remain prerelease.

## Run the quickstarts

Requirements: .NET 10 SDK.

```powershell
dotnet run --project samples/SimuKit.Quickstart.Http
dotnet run --project samples/SimuKit.Quickstart.InMemory
```

The HTTP sample starts a real loopback Kestrel simulator and sends a fictitious payment. The in-memory sample explicitly selects a bounded in-process transport and prints the binary cash profile ACK. Neither requires external services or serial drivers.

For OS-visible serial, install and configure a supported provider and its prerequisites first; SimuKit does not install drivers. See the [serial quickstart and provider guide](docs/getting-started.md#os-visible-serial-device).

## Payment gateway Simulators

`examples/Simulators/PaymentGateways/` contains ten synthetic, loopback-only payment gateway simulators, their canonical combined workspace, and ordered API request fixtures. Validate and start them with the CLI:

```powershell
dotnet run --project src/Apps/SimuKit.Cli -- validate examples/Simulators/PaymentGateways/simulator.json
dotnet run --project src/Apps/SimuKit.Cli -- run examples/Simulators/PaymentGateways/simulator.json
```

The HTTP transport binds each Simulator to an ephemeral loopback port; use the bound endpoint printed by `run`. The profiles use the built-in `transport.http`, `protocol.http`, `behavior.generic`, and `fault.delay` extensions. They are deterministic test fixtures, not certified vendor API emulators, and never call real payment hosts. See the [Simulator pack guide](examples/Simulators/PaymentGateways/README.md) for supported operations, fixture execution, and limitations.

The pack's provider event actions enqueue asynchronous outbound notifications through the reusable Webhooks plugin. Configure only a local receiver in these examples. Delivery history and test fault modes are included; only the Stripe signature/event path has been verified with an official provider SDK (Stripe.net 47.4.0). See the pack guide for the exact signature coverage and compatibility limits.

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

The repository includes isolated engine sessions, JSON configuration validation, static and opt-in trusted manifest plugin loading, in-memory/serial/HTTP/TCP/UDP/WebSocket transports, reference protocols, generic behavior and fault injection, integration-test helpers, scenarios, recording/replay, CLI, authenticated server/client, and the cross-platform SimuKit Studio desktop application. The former WPF application remains as a migration reference. Exact supported behavior and platform/provider evidence are tracked in [implementation status](docs/implementation-status.md); roadmap completion is not a release-support claim.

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
