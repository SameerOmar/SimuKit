# SimuKit.PluginHost

Framework-independent host-side registration and resolution for SimuKit
extensions. The project references only `SimuKit.Abstractions` and the BCL.

Static plugins are supplied explicitly by a composition root with
`PluginCatalogBuilder.AddPlugin`. Disk loading is disabled by default. Enabling
it requires both `DynamicLoadingEnabled`, an exact trusted plugin ID, and an
exact trusted discovery directory in `PluginTrustPolicy`.

Manifests are discovered at the trusted root or one directory below it. The
entry assembly and dependencies must resolve within the plugin directory; the
shared `SimuKit.Abstractions` assembly is always taken from the default load
context. The host validates contract compatibility and platform declarations
before loading plugin code, then compares the runtime descriptor to the
manifest. A malformed registration is staged and discarded without committing
its extensions.

Plugins are trusted executable code and run with the host process permissions.
The collectible `AssemblyLoadContext` supports dependency resolution and an
unload request; it is not a sandbox, and unloading can wait while plugin types
or instances remain referenced. The catalog does not own instances created by
extension factories; their caller owns their lifecycle.
