# P06 reference and in-memory plugins

## Default composition

`SimuKit.Defaults` is an initial static composition package. Create it at the
application or test composition root:

```csharp
using var plugins = DefaultPluginSet.Create();
var resolver = plugins.Catalog;
```

It registers `behavior.generic`, `transport.memory`, `protocol.binary`,
`protocol.ascii`, `framing.passthrough`, `framing.fixed`, and
`framing.delimiter`. Dynamic loading remains disabled. Dispose simulation
sessions before disposing the plugin set/catalog.

## In-memory duplex transport

Choose `transport.memory` explicitly in the `SimulatorDefinition` to replace a
profile's configured transport. The returned endpoint has a unique
`memory://` address. Connect a client using `plugins.InMemory.Connect(endpoint)`.
Client sends are copied into a bounded channel and delivered as transport
chunks; simulator sends are delivered as immutable envelopes to the client.
`connectionId` can stay constant across chunks so Engine framing sees one
stream. Multiple sessions with the same simulator ID have different endpoints and
independent links.

Settings are optional and bounded:

| Setting | Default | Range |
|---|---:|---:|
| `queueCapacity` | 64 envelopes per direction | 1–8192 |
| `maximumPayloadBytes` | 1 MiB per envelope | 1–64 MiB |

Queue saturation backpressures cancellably. This is a test transport inside
the process; it does not create an OS-visible serial port or network endpoint
and cannot satisfy physical/virtual serial acceptance tests.

## Codecs and framing

- `protocol.binary` preserves raw octets and exposes normalized payload as a
  Base64 JSON string. Encoding consumes that Base64 payload or falls back to
  the supplied raw frame.
- `protocol.ascii` strictly accepts seven-bit ASCII and rejects bytes outside
  that encoding; it uses the normalized command/payload for encoding.
- `framing.passthrough` treats each received envelope as a complete frame.
- `framing.fixed` requires `frameLength` and emits exactly that many bytes,
  retaining incomplete data for the next chunk.
- `framing.delimiter` uses whitespace-tolerant hex `startBytes`/`endBytes`,
  retains incomplete delimiter prefixes, extracts coalesced frames, and enforces
  `maximumFrameSize` (default 1 MiB). Escaping and delimiter quoting are not
  implemented.

The schemas are in `schemas/transport-memory-settings.schema.json`,
`schemas/framing-fixed-settings.schema.json`, and
`schemas/framing-delimiter-settings.schema.json`. They are local files; hosts
must supply them to the P03 configuration loader's local plugin schema map.
The descriptor schema identifiers use `urn:` URIs, and no schema is fetched
from the network at runtime.

Matchers and response templates remain implemented by the generic behavior
plugin from P05; the reference codecs provide the binary/ASCII normalization
that those rules consume. No concrete serial, HTTP, or network transport is
included in P06.
