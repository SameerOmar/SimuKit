# SimuKit sample plugin

This independent `ISimulatorPlugin` demonstrates registering a protocol adapter using only the `SimuKit.Abstractions` contracts. The example codec handles a bounded two-byte big-endian length prefix and base64 JSON payload. It is a contract example, not a production protocol.

The plugin is executable trusted code. Hosts must opt in to loading third-party assemblies and validate provenance; `AssemblyLoadContext` is not a security boundary.
