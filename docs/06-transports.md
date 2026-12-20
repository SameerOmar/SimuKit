# 06 — Transport and virtual endpoint design

## P16 protocol adapters
The reference plugin includes opt-in `protocol.modbus-rtu`, `protocol.cctalk`, and `protocol.escpos` subsets. Each adapter consumes one complete frame supplied by transport/framing composition; see the [supported feature matrix and vectors](reference-protocols.md). These adapters do not change transport behavior or imply full simulator compatibility.

## Serial transport (required)
Use System.IO.Ports with one reader and serialized writer per open port. Physical mode opens named simulator-side port, no provider. Virtual mode resolves independent provider and acquires lease, opens simulator endpoint, exposes client endpoint only after readiness. Existing provider leases preconfigured pairs without deleting them. Validate baud/data bits/parity/stop bits/handshake, DTR/RTS consistency, timeouts, platform support, frame limits. Serial read is a stream: do not equate DataReceived/read count with a packet. Prefer asynchronous read with tested cancellation; closing port may be necessary to unblock platform-specific pending reads. Write whole frame through ordered outbox; flush only when required. Distinguish read timeout from framing timeout and simulated no-response. Capture binary without string conversions. Log control line capability gaps rather than claim full electrical fidelity.

## Virtual serial provider plugins
| Provider ID | Platform | Implementation and constraints |
|---|---|---|
| virtualport.existing | supported OS | externally configured client/simulator paths, non-owned lease, never delete |
| virtualport.serialloom | Windows candidate | wrap documented CLI/API, verify actual installed version, availability and driver signatures; proof of concept required |
| virtualport.com0com | Not implemented | evaluated alternative; old signing/test-mode caveats and GPLv2 distribution review remain |
| virtualport.socat | Linux/macOS candidate | supervised subprocess with two PTYs and unique private links; verify readiness, stop process and remove only owned files |
| virtualport.nativepty | future Unix | native openpty/posix_openpt plus bridge; SafeHandle and platform-specific error handling |

Provider plugin packages optional; driver installation is explicit separate prerequisite. No changing OS security settings. Primary Windows provider selected only after POC. Test Unix PTY paths against actual .NET SerialPort, because PTYs may not emulate modem lines or every configuration. If unavailable, fail with actionable diagnostic, not in-memory fallback.

P08 supplies `SimuKit.VirtualPort.Providers` with `virtualport.existing`,
`virtualport.serialloom`, and `virtualport.socat`. The default composition
registers only the non-owned Existing provider. The other two are individually
registered with `SerialLoomVirtualPortPlugin` and `SocatVirtualPortPlugin`, or
together with `VirtualPortProvidersPlugin`; their executable paths are explicit
provider settings. Provider-specific configuration is stored in
`transport.virtualPort.providerSettings` by extension ID, while common endpoint
names/deletion policy stay in `transport.virtualPort.settings`. Workspace
provider preferences are copied to the immutable runtime selection and guide
the `auto` resolver before stable ID ordering.

The providers do not advertise `parallelSessions` until the POC has exercised
ten independent leases. The opt-in POC tests require `SIMUKIT_RUN_SERIALLOOM_POC=1`
or `SIMUKIT_RUN_SOCAT_POC=1` and an installed executable path; existing endpoint
preservation requires two environment-configured real ports. They are skipped
when the prerequisites are absent. The present Windows development host exposes
only COM1 and has neither executable installed, so P08 code has no verified
OS-level support claim yet. See [ADR-015](adr/ADR-015-virtual-port-provider-isolation-and-POC-policy.md).

Provider resolver: explicit ID -> validate platform, required capabilities and availability; auto -> enumerate registered implementations, filter by capability/platform, check availability, apply workspace preference order then deterministic ID order. No hardcoded provider names in core. Provider-specific schema and options validation. Lease acquisition atomic across processes using provider-scoped lock/reservation and OS verification; handle conflicts with bounded retry. Store lease ownership token, session ID, host process identity/start time and pair IDs in private journal where needed. Crash recovery verifies stale ownership and actual pair identity before cleanup, otherwise report manual action. Never delete unknown or externally owned pairs. Acquire cancellation rolls back partially created endpoints. Disposal idempotent, release only after serial handle closes. Lease must not be reused after disposed. Provider commands use argument lists (no shell), trusted executable path, bounded output, timeout, cancellation and process-tree cleanup as appropriate.

```mermaid
sequenceDiagram
 participant SDK
 participant Serial
 participant Registry
 participant Provider
 participant OS
 SDK->>Serial: StartAsync(profile)
 Serial->>Registry: Resolve provider by capabilities
 Registry-->>Serial: Provider instance
 Serial->>Provider: AcquireAsync(options)
 Provider->>OS: Reserve/create pair
 OS-->>Provider: Two endpoints
 Provider-->>Serial: Lease
 Serial->>OS: Open simulator port
 Serial-->>SDK: Client endpoint, ready
 SDK->>Serial: DisposeAsync
 Serial->>OS: Close port
 Serial->>Provider: Dispose lease
 Provider->>OS: Release owned resources
```

Provider POC matrix: all 256 byte values, bidirectional transfers, concurrent pairs (>=10 if supported), cancellation mid-allocation, collision, restart/orphan recovery, existing pair preservation, Windows secure default configuration, Linux/macOS availability, unattended CI. Document driver/CLI version, OS build and actual outcomes; skip unavailable environment explicitly. No claim of validation until run.

## HTTP transport (required)

SimuKit.Transport.Http hosts one Kestrel app per simulator on an explicit IPv4
or IPv6 loopback address and port 0 by default. It retrieves the actual bound
address after startup, never probes for a free port, bounds active requests,
pending correlations, ingress, callbacks and request/response bodies, and
returns 503 on ingress overload. Each HTTP request gets a unique correlation
ID and a TaskCompletionSource with asynchronous continuations. Client abort,
request deadline and shutdown cancel the pending completion; late responses
are diagnosed and discarded. Cancellation completes the bounded ingress
channel so an idle receive stream ends normally during shutdown. Response
status and headers are validated, while
Kestrel owns framing headers and content length. HEAD, 204 and 304 responses
do not write an entity body. TLS is not implemented in P09; the listener only
binds loopback HTTP.

SimuKit.Protocol.Http preserves the raw request body and normalizes method,
path, query/header value arrays, content type and correlation metadata.
Generic behavior can match method, exact or {capture} path segments,
query/header values, media type and supported JSON body comparisons. Captured
route/query/header values are available through request.route.name,
request.query.name and request.header.name template expressions. A profile's
defaultResponse provides its unmatched response (the payment example returns
404); a request with no behavior response reaches the configured transport
deadline and returns 504.

Outbound callbacks are a generic behavior action with a symbolic target ID.
transport.http.settings.callbackAllowlist maps IDs to fixed absolute HTTP(S)
URLs. P09 accepts IP-literal hosts only, disables redirects and proxy use,
limits methods to POST/PUT/PATCH, bounds callback payloads and queues, uses
the platform's normal TLS validation, and reports outcomes without logging
callback bodies. Loopback/private targets require explicit
allowPrivateCallbackTargets: true. Callbacks run on a separate bounded worker
so they do not hold the simulator actor or delay the correlated HTTP response.
DNS names and TLS certificate configuration are not supported yet. See
[ADR-016](adr/ADR-016-http-transport-correlation-and-callback-policy.md).

## P06 in-memory and reference implementation

`SimuKit.Transport.InMemory` provides an explicitly selected duplex channel
transport for tests and examples. It has bounded per-direction queues, payload
limits, cancellation-aware backpressure, unique endpoint IDs, and an external
client API through a composition-owned hub. It preserves each client write as
one owned chunk and copies bytes at the envelope boundary. It does not open an
OS endpoint and is not a serial fallback. See [reference plugin usage](reference-plugins.md).

`SimuKit.Reference` implements `protocol.binary`, strict seven-bit
`protocol.ascii`, and configurable `protocol.packet`, plus pass-through,
fixed, delimiter, escaped-delimiter, length-prefix, time-gap, and composite framers. These
are generic building blocks and do not claim vendor protocol compatibility.

P10 schemas are `protocol-packet-settings.schema.json`,
`framing-length-prefix-settings.schema.json`,
`framing-time-gap-settings.schema.json`, and
`framing-escaped-delimiter-settings.schema.json`, and
`framing-composite-settings.schema.json`. Packet fields use fixed
offsets and widths; supported values are signed/unsigned 8/16/32-bit integers,
fixed-length hex, Base64 bytes, and strict ASCII. Layouts are bounded to 1 MiB,
reject duplicate names and overlapping fields, and use checked integer
conversion. `offsetMode` defaults to `absolute` for compatibility; `sequential`
places a field after the preceding occupied range, `relative` places it after an
earlier named field plus a non-negative displacement, and `endRelative` places
it a configured distance before `packetLength`. Sequential fields omit `offset`;
other modes use `offset` as a byte position or mode-specific displacement.
Relative anchors must be declared earlier, and construction rejects overlaps
and out-of-bound calculations. `source` defaults to `payload`; `constant` fields write a validated
numeric or string `constantValue`, and unsigned `length` fields write and verify
the encoded byte length of the referenced `lengthOf` field. `lengthMode: payload`
is available for one final `hex`, `bytes`, or `ascii` field; its `length` is a
maximum, and `packetLength` bounds the largest encoded packet. A length source
referencing that field uses its actual encoded size. A checksum after a
payload-sized field must use `offsetMode: endRelative`, where `offset` is the
distance from the end of the encoded packet; its maximum placement is validated
against `packetLength`. These source options are optional, so prior packet
definitions keep their payload behavior. Optional checksums are `sum8`, `xor8`, `crc16-modbus` and
`crc32-iso`; checksum bytes are excluded from calculation and default to
little-endian representation. `crc` additionally accepts widths 8, 16, or 32,
polynomial, initial value, input/output reflection, xor-out, byte order, and an
optional coverage range; all values are checked to fit the selected width.

Example for a bounded variable payload, byte-count field, and trailing XOR byte:

```json
{
  "packetLength": 259,
  "fields": [
    { "name": "payloadLength", "offset": 0, "type": "uint16", "source": "length", "lengthOf": "payload" },
    { "name": "payload", "offsetMode": "sequential", "type": "bytes", "length": 256, "lengthMode": "payload" }
  ],
  "checksum": { "algorithm": "xor8", "offset": 0, "offsetMode": "endRelative" }
}
```

The JSON message carries `payload` as a Base64 string. The `payloadLength` value
is calculated from the decoded byte count; the checksum follows the actual
payload at the configured packet end. The 259-byte packet limit covers the
two-byte length, up to 256 payload bytes, and one checksum byte.

For profiles with multiple packet shapes, replace the top-level `fields` array
with `layouts`. Each layout has a unique name, a numeric or string discriminator
field/value, and optional `direction` (`request`, `response`, or `both`). Encode
selects by the payload's `$layout` property or a uniquely matching discriminator;
decode checks every candidate layout and returns `$layout` in decoded JSON. When
`ProtocolMessage.Metadata` includes `direction`, encode checks it against the
selected layout. A discriminator must name a field in that layout. At most 64
layouts are accepted, nested layouts are rejected, and an ambiguous decode
returns `PACKET_LAYOUT_AMBIGUOUS` instead of choosing by registration order.

Length prefixes support 1, 2, or 4-byte lengths, offset, byte order, and a flag
for whether the prefix itself is included in the declared length. Escaped
delimiter framing uses one-byte start/end/escape markers and XOR escaping for
marker bytes. Time-gap framing uses each transport chunk's timestamp (or the
engine `TimeProvider` when absent). The framing contract exposes an optional
idle-frame timeout; Engine races the next transport read against that timeout
and flushes buffered data when the configured gap elapses. A later chunk can
also reveal a gap directly. Invalid prefixes and overlong input return
progress-making invalid results so the engine can resynchronize.

`framing.composite` combines up to 64 named frame definitions. A `control`
definition matches an exact standalone HEX byte sequence such as ACK (`06`),
NAK (`15`), or EOT (`04`). A `frame` definition delegates fixed-length,
length-prefix, escaped-delimiter, or another registered framing implementation
to its existing adapter; optional constant start/end markers wrap that child
frame. `priority` resolves a complete control/data prefix collision. Equal
priority matches are rejected as invalid, and an incomplete higher-priority
candidate keeps the input buffered rather than allowing a shorter candidate to
win. Invalid input advances at least one byte; partial markers and child frames
remain buffered; the engine can repeatedly call the adapter to drain coalesced
frames. `outboundFrame` selects the one data definition used for outbound
payloads; standalone controls continue to use the behavior raw-send path.

For composite framing, the framing layer owns any configured start/end markers
and any length bytes generated by its delegated framing adapter. The protocol
layer owns protocol command, payload, and checksum fields. Adapters may declare
semantic roles through `IWireByteOwnership`; the packet adapter reports generated
protocol lengths and checksums automatically and packet fields may declare
`wireRole` for frame lengths, headers, or markers. Framing adapters report frame
lengths and markers. Engine rejects overlapping protocol/framing roles before
transport startup when both adapters expose this contract. Third-party adapters
that omit the optional contract remain responsible for documenting their byte
ownership. Composite framing does not calculate protocol checksums.

```json
{
  "maximumFrameSize": 1024,
  "outboundFrame": "binary-data",
  "frames": [
    { "name": "ack", "type": "control", "bytes": "06", "priority": 20 },
    { "name": "nak", "type": "control", "bytes": "15", "priority": 20 },
    { "name": "eot", "type": "control", "bytes": "04", "priority": 20 },
    {
      "name": "binary-data", "type": "frame", "adapter": "framing.length-prefix",
      "settings": { "lengthFieldWidth": 2, "byteOrder": "bigEndian", "maximumFrameSize": 1020 },
      "startMarker": "F2", "endMarker": "03", "maximumFrameSize": 1024
    }
  ]
}
```

## P07 serial transport

`SimuKit.Transport.Serial` registers `transport.serial` using the portable
`ITransportAdapter` contract and `System.IO.Ports`. Physical mode opens the
configured OS port. Virtual mode resolves a provider by
`IVirtualSerialPortProvider` through the scoped extension resolver, checks
availability and required capabilities, acquires a lease, then opens the
lease's simulator-facing port. The returned endpoint publishes the
client-facing port and provider/lease metadata. Default composition registers
only the non-owned Existing provider; no virtual-port fallback is attempted.

Providers may optionally implement `IVirtualSerialPortManagementCapability`
to report supported pair administration and enumerate managed pairs. The
Studio manager tracks only leases acquired by the current Studio process when
a provider cannot enumerate. It never treats unpaired OS-visible serial ports
as orphans and never deletes externally owned endpoints. Unsupported provider
operations are displayed as unavailable.

Reads preserve arbitrary binary bytes and transport copies each received
chunk into an owned envelope. A bounded single-writer queue serializes sends.
Read/write timeouts are optional millisecond bounds (zero means no timeout);
stopping closes the port to unblock I/O. For virtual mode cleanup closes the
serial handle before disposing the lease and provider. P07 unit tests use a
fake port abstraction; OS-visible loopback tests remain skipped until P08
provides a real provider and a supported runner. See
[serial settings and configuration normalization](adr/ADR-014-serial-transport-settings-normalization.md).

## P13 loopback network transports

`SimuKit.Transport.Network` registers `transport.tcp`, `transport.udp`, and
`transport.websocket` using the same `ITransportAdapter` contract as serial and
HTTP. All listeners require an explicit loopback IP literal, default to
127.0.0.1 and port 0, and report their bound endpoint. TCP emits owned stream
chunks tagged with a stable per-connection ID so Engine framing remains
isolated per connection; sends are serialized per connection. UDP emits one
envelope for each datagram and retains a bounded peer token so replies go to
the captured sender. WebSocket assembles fragmented messages before enqueue,
records text/binary type metadata, bounds message size and allowlists supplied
browser origins. Queues, connections/peers, stream read chunks, UDP datagrams,
and inbound/outbound WebSocket messages are bounded. These are plaintext loopback transports;
TLS and arbitrary public-interface binding are not implemented.

UDP peer entries are bounded for the adapter lifetime and currently have no
idle expiration; once the configured peer limit is reached, new peers are
dropped until restart. The endpoint lifecycle closes active TCP/WebSocket
connections and drains/cancels workers on stop. See `schemas/transport-*-settings.schema.json`
for the P13 settings contracts. Network transports are included in the default
plugin composition, but remain selected explicitly by JSON profile IDs.

In-memory duplex channels model message or stream mode explicitly; they are
not equivalent to OS-level communication.

## Framing and configurable protocol
Framers: pass-through for complete message, delimiter/start-end with escape rules, fixed length, length prefix (offset/width/endianness/includes header), time gap with explicit timer contract. Support split/coalesced input, invalid length resync, max frame and timeout. Raw frame includes markers, decoded payload separate. Checksums configured by algorithm parameters (polynomial, init, reflection, xorout, byte order, coverage); verify standard test vectors. Configurable binary field spec includes name, offset or previous-field relative offset, type, length expression, endian, constant/enum, bounds; no overlapping fields unless explicit bit fields. Validate before reading/writing, checked arithmetic, BCD validity. Protocol-specific stateful handshake or unsupported framing needs custom adapter. HTTP/JSON protocol adapters preserve metadata; generic behavior uses logical commands/fields rather than vendor names in core.
