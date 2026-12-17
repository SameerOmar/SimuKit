# Configuration loader (P03)

`SimuKit.Configuration` loads workspace documents (`profiles/simulator.json`), referenced simulator profiles, and plugin manifests as data. It validates JSON structure against the embedded Draft 2020-12 schemas and performs semantic checks before returning immutable snapshots. It does not start transports, create plugins, or load a manifest's entry assembly.

## Usage

```csharp
var loader = new SimulationConfigurationLoader();
var result = await loader.LoadWorkspaceAsync("profiles/simulator.json", cancellationToken: cancellationToken);
if (!result.IsValid)
{
    foreach (var diagnostic in result.Diagnostics)
        Console.Error.WriteLine($"{diagnostic.Code}: {diagnostic.File}{diagnostic.JsonPointer} {diagnostic.Message}");
    return;
}

WorkspaceConfiguration workspace = result.Value!;
```

For plugin-aware checks, pass the host's frozen `IExtensionResolver` and trusted settings schemas through `ConfigurationLoadOptions`. Settings schemas are local JSON documents keyed by the extension's declared schema URI. The loader rejects remote/external `$ref` values and performs no network access. Without a resolver, plugin ID existence and plugin-owned settings checks are intentionally deferred; the host must resolve these before startup.

Workspace overrides and per-profile overrides are JSON object overlays. Objects merge recursively, arrays replace, and `null` overwrites the previous value. The merged document is validated and cloned; source files are not modified.

## Paths and bounds

Relative simulator-profile references resolve under the workspace root. Parent-directory traversal and symbolic-link/reparse-point paths are rejected. An application may opt in to additional `TrustedFileRoots`; those roots are explicit host policy. Plugin manifest entry assemblies must be relative files beside the manifest and are checked for containment, but are not loaded by this API.

Each input document is bounded to 4 MiB by default. Hosts may select a limit from 1 KiB through 64 MiB. JSON comments, trailing commas, duplicate object properties, and nesting deeper than 64 levels are rejected. Diagnostics carry stable codes and JSON pointers and omit input values.

See [ADR-012](adr/ADR-012-configuration-validation-boundary.md) and [the configuration architecture](05-configuration.md) for policy details. The data schemas live under `schemas/`.
