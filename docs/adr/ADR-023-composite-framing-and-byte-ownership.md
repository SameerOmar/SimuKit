# ADR-023 — Composite stream framing and byte ownership

## Status

Accepted for the generic framing extension.

## Context

Binary peripherals may send standalone control bytes between variable-length data frames. Existing framing adapters each describe one wire mode. Duplicating length-prefix, delimiter, or escape algorithms in a new parser would create inconsistent bounds and recovery behavior. The profile also needs a clear owner for markers, length bytes, and protocol checksums.

## Decision

- Add the reusable `framing.composite` extension in `SimuKit.Reference`.
- A composite configuration contains named exact control sequences and data definitions. Data definitions delegate framing to an existing registered `IFramingAdapter` and can add constant start/end markers around that child framing.
- `maximumFrameSize` and a maximum of 64 definitions bound the parser. The parser retains partial markers/frames, reports complete input one frame at a time, and returns progress-making invalid results. `priority` resolves a complete control/data prefix collision; unresolved equal-priority matches are rejected.
- `outboundFrame` chooses the data definition used to frame logical payloads. Control messages remain raw behavior outputs so the same bytes are not accidentally wrapped as data.
- The framing layer owns configured markers and delegated frame-length bytes. The protocol layer owns command, data, protocol-length, and checksum fields. The composite does not add protocol checksums. Optional `IWireByteOwnership` declarations identify semantic roles; Engine rejects overlapping roles before endpoint startup when both selected adapters implement the contract. Packet fields can explicitly declare frame-length, header, or marker roles, while generated protocol length and checksum roles are reported automatically.
- The composite is a registered reference plugin and resolves children through the scoped extension resolver. Nested composite adapters are rejected to keep bounds and selection understandable.

## Consequences

- ACK/NAK/EOT-like controls can share a stream with fixed or length-prefixed data without adding protocol-specific branching to Engine.
- Existing framing algorithms remain the implementation source for delegated frame mechanics. The wrapper owns only mixed-definition selection, markers, controls, and stream recovery.
- The configuration schema validates control/data definitions and bounds; semantic construction validates plugin resolution and adapter bounds before transport startup.
- Cross-validation applies only to adapters that implement the optional ownership contract. An opaque third-party adapter that omits it cannot be automatically inspected, so its ownership remains an extension author responsibility.
- No claim is made about CRT-288 command values, framing variants, checksum behavior, or hardware compatibility.
