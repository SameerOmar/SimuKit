# ADR-017 — Framing timestamps and generic packet codec

## Status

Accepted for P10.

## Context

P10 adds time-gap framing and configurable packet fields/checksums. The existing framing contract accepted settings but did not expose receive timing or distinguish already-buffered bytes from the newest input chunk. The core also must not acquire protocol-specific switches for a generic packet layout.

## Decision

- Extend the BCL-only `FramingContext` with optional receive timestamp, current input byte count, `TimeProvider`, and idle-flush state. Preserve the original two-argument constructor and deconstruction contract. Engine supplies the received envelope timestamp and chunk size; when no timestamp is present, the reference framer uses the engine time provider.
- Add a default `IFramingAdapter.GetIdleFrameTimeout` method. Existing adapters inherit `null`; `framing.time-gap` returns its configured gap. Engine races the next transport read with the nearest buffered-frame deadline using `TimeProvider`, then invokes the adapter in idle-flush mode. The plugin also detects a gap directly when a later timestamped chunk arrives.
- Add `protocol.packet` as a reference plugin. Its profile settings define fixed offsets, scalar/fixed-byte field types and an optional checksum. Plugin construction performs semantic layout validation; the locally supplied JSON Schema validates settings before runtime startup when selected through the configuration loader.
- Keep common checksum presets (`crc16-modbus`, `crc32-iso`, `sum8`, `xor8`) and provide a `crc` algorithm whose width, polynomial, initial value, reflection, xor-out, byte order and coverage range are explicit settings. No package or vendor-specific protocol is introduced.

## Consequences

- The extension contract adds optional context and a default interface method. Existing framing plugins remain source-compatible and do not need to implement timing behavior.
- Time-gap output is timer-driven through the generic framing contract; the plugin remains independent of Engine and protocol-specific branches.
- Packet field layouts are intentionally fixed-width and bounded to 1 MiB. Variable-length fields, BCD, bit fields, widths above 32 bits, dynamic expressions and vendor command semantics require a future adapter or phase.
- Plugin settings schemas are host-supplied local documents as established in P03. Hosts must pass the P10 schema documents to receive structural validation during profile loading; plugin constructors still reject invalid semantic layouts before transport startup.
