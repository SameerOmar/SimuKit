# External plugin guide

Plugins are trusted C# code running in the host process. Profiles and manifests are data and never authorize arbitrary assembly execution. Static registration is the recommended first integration; dynamic loading is opt-in and does not sandbox code (`AssemblyLoadContext` is not a security boundary).

## Build and register

1. Create a .NET 10 class library referencing `src/Core/SimuKit.Abstractions/SimuKit.Abstractions.csproj` (or the compatible SDK package when available).
2. Implement `ISimulatorPlugin`, register a namespaced extension ID through `IPluginRegistry`, and implement only the relevant public adapter contract. Keep a separate file per public class and provide XML docs.
3. Treat `JsonElement` settings as untrusted bounded data. Validate them before using them; copy buffers that outlive a call. Honor cancellation and implement deterministic async cleanup.
4. Provide a Draft 2020-12 settings schema with an absolute `$id`, tests for valid and invalid settings, and a fictitious profile fixture.
5. Pass the plugin instance explicitly at the application composition root. Example:

   ```csharp
   using SimuKit.Testing;
   using SimuKit.Testing.Defaults;

   await using SimuKitHost host = await SimuKitHost.CreateBuilder()
       .AddDefaultPlugins([new ExamplePlugin()])
       .LoadSimulator("profiles/example-simulator.json")
       .StartAsync();
   ```

The sample source plugin demonstrates descriptor, registration, schema and manifest shape: [SimuKit.SamplePlugin](../samples/SimuKit.SamplePlugin/README.md). See [plugin host](plugin-host.md), [P01 contracts](public-api/P01.md), and [P02 host contract](public-api/P02.md) for the actual API. Never put secrets in manifests or log request payloads.

## Dynamic trusted loading

Use the host's explicit trusted-plugin configuration and allowlist; review source, dependencies, permissions, version range and declared capabilities before enabling. The loader checks manifest and runtime descriptor compatibility and shares the contract assembly. It does not reduce plugin process permissions. Do not enable dynamic loading for untrusted workspace files.

## Compatibility checks

Run `dotnet build -c Release` and `dotnet test tests/ContractConsumer/SimuKit.ExternalContractConsumer.csproj -c Release` from the repository. Add plugin contract tests using `SimuKit.Testing.Xunit` where useful. Until a stable package feed and compatibility policy are released, compile against this repository's current contract baseline and treat `0.1.0-alpha` as unstable.
