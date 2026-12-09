# SimuKit.Abstractions

The canonical, framework-independent contract assembly shared by the SimuKit
engine and every built-in or third-party extension. It targets `net10.0` and
depends only on the .NET base class library. UI frameworks and concrete plugin
implementations must not be added here.

This package is prerelease and its public API is versioned independently from
profile schema versions. See the repository architecture documentation before
implementing an extension. Plugins are trusted executable code; this assembly
does not provide a security sandbox.
