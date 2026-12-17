# Virtual serial providers

The serial transport depends on `IVirtualSerialPortProvider` to allocate an OS-visible pair. The provider returns an owned lease identifying the client and simulator endpoints. The provider registry matches extensible string IDs and required capabilities; core does not contain provider-specific selection switches.

## Available implementations

| ID | How it is composed | Prerequisites and notes |
|---|---|---|
| `virtualport.existing` | Included by `DefaultPluginSet` | Uses caller-supplied endpoints; does not create or own a pair. |
| `virtualport.serialloom` | Explicit optional CLI/Studio plugin | Windows SerialLoom CLI and its configured/installed driver; set `SIMUKIT_SERIALLOOM_CLI` when the executable is outside the default path. The provider never installs the tool or driver. |
| `virtualport.socat` | Explicit optional CLI/Studio plugin | Linux/macOS `socat` executable and permission to create a PTY; configure its absolute executable path in provider settings. No in-memory substitute is used. |

Check the current machine before running the serial workspace:

```powershell
dotnet run --project src/Apps/SimuKit.Cli -- providers list
dotnet run --project src/Apps/SimuKit.Cli -- providers doctor virtualport.serialloom
```

Use `virtualport.socat` in the doctor command on Linux/macOS. A provider can be registered but unavailable if its external tool or OS capability is absent. Follow the external provider's documentation for installation and pair setup. SimuKit does not elevate privileges or alter host security settings.

The cash profile requests `dynamicAllocation` and `parallelSessions` and uses provider `auto`; the workspace's platform preference list selects a compatible registered provider. See [the serial quickstart](getting-started.md#os-visible-serial-simulator), [provider settings schemas](../schemas/virtualport-serialloom-settings.schema.json), and [serial transport](06-transports.md).
