# Plugin host usage and trust model

P02 implements explicit static registration and opt-in manifest-based dynamic
loading. The catalog is frozen after `Build`; duplicate plugin IDs and duplicate
`(contract type, extension ID)` registrations fail with a typed
`PluginHostException` diagnostic.

```csharp
var options = new PluginHostOptions(
    contractVersion: new Version(1, 0),
    trustPolicy: new PluginTrustPolicy(
        dynamicLoadingEnabled: true,
        trustedPluginIds: ["vendor.protocol"],
        trustedDirectories: [Path.GetFullPath("./trusted-plugins")]));

var builder = new PluginCatalogBuilder(options);
builder.AddPlugin(new BuiltInPlugin()); // explicit static registration
await builder.AddPluginsFromDirectoryAsync(Path.GetFullPath("./trusted-plugins"), cancellationToken);
using var catalog = builder.Build();
```

Dynamic loading remains disabled unless enabled by host code. A manifest's ID
must be allowlisted and its containing discovery root must exactly match an
allowlisted directory. The host checks numeric contract version ranges and
platform compatibility before loading an entry assembly. Entry assembly paths
must stay within the plugin directory and cannot traverse symbolic links or
reparse points. Discovery examines `plugin.json` in the root and its immediate
child directories.

The entry assembly's `.deps.json` drives `AssemblyDependencyResolver`. Private
managed and native dependencies must be present below the plugin directory;
framework dependencies resolve from the host runtime. The host always shares
the canonical `SimuKit.Abstractions` assembly from the default load context, so
plugins see the same contract type identity as the engine.

Registration callbacks execute plugin code. Registry entries are staged and
committed only after registration succeeds; arbitrary side effects performed
by trusted plugin code cannot be rolled back. Dynamic plugins run in-process
with host permissions. `AssemblyLoadContext` is not a security boundary.
Callers own extension instance disposal. Disposing a catalog invalidates
resolution and requests collectible-context unload; unload completes only
after all references to plugin types and instances are released.
