# Getting started

SimuKit is implemented in this repository and targets .NET 10. The current version is `0.1.0-alpha`; public APIs and schemas can change before a stable release. Examples below run from a fresh checkout on a supported .NET 10 SDK.

## HTTP simulator

```powershell
dotnet run --project samples/SimuKit.Quickstart.Http
```

This starts a real Kestrel endpoint on loopback and an ephemeral port, posts a fictitious payment to the profile, prints the JSON reply, and shuts down. It needs no credentials, external service, or serial provider. The sample source is in [SimuKit.Quickstart.Http](../samples/SimuKit.Quickstart.Http/README.md).

## In-memory binary simulator

```powershell
dotnet run --project samples/SimuKit.Quickstart.InMemory
```

Expected output is `06`, the cash profile's initialization acknowledgement. The sample explicitly builds an in-memory transport; this path does not pretend to be an OS serial port. See [SimuKit.Quickstart.InMemory](../samples/SimuKit.Quickstart.InMemory/README.md).

## OS-visible serial device

The serial profile requires a real virtual serial pair and the corresponding provider/tool on the machine. SimuKit does not install a driver, elevate privileges, or silently replace serial with memory.

1. Install and configure a supported provider using its vendor or OS instructions. On Windows, the CLI can use SerialLoom when its CLI is installed; set `SIMUKIT_SERIALLOOM_CLI` to the executable path if it is not installed at `%ProgramFiles%\SerialLoom\serialloom-cli.exe`. On Linux, install `socat` through the distribution package manager and select/configure the `virtualport.socat` profile provider. The provider guide documents the contract and constraints.
2. Check availability before opening endpoints:

   ```powershell
   dotnet run --project src/Apps/SimuKit.Cli -- providers doctor virtualport.serialloom
   ```

   On Linux use `virtualport.socat`. The doctor reports missing tools as unavailable; it does not install them.
3. Run the shipped serial workspace after the provider reports available:

   ```powershell
   dotnet run --project src/Apps/SimuKit.Cli -- validate profiles/simulator.json
   dotnet run --project src/Apps/SimuKit.Cli -- run profiles/simulator.json
   ```

   Connect the application under test to the client endpoint reported by the CLI. Stop the workspace with Ctrl+C. The workspace includes both the cash acceptor and HTTP payment profile; the latter remains loopback-only.

`profiles/cash-acceptor.json` asks the provider registry to select a provider with dynamic allocation and parallel-session capabilities. Configure provider-specific settings or preferences in a workspace as described in [virtual-port providers](providers.md). This serial workflow requires OS/provider prerequisites and is not part of the provider-free quickstart commands above.

## Use from tests

Add project/package references to `SimuKit.Testing` and `SimuKit.Testing.Defaults`, then compose with `SimuKitHost.CreateBuilder().AddDefaultPlugins().LoadSimulator(profilePath).StartAsync()`. Use `GetSimulator(id).Endpoint` for the bound address and dispose the host with `await using`. Tests should use the in-memory transport when OS serial integration is not required. See [the API reference](api-reference.md).
