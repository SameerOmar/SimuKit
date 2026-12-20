# Advanced protocol and native SDK capability audit

**Audit date:** 2026-12-20
**Scope:** Existing reusable SimuKit capabilities relevant to the CRT-288 request. This is an implementation gap record, not a compatibility claim for the CRT-288.

## Current reusable capabilities

- `protocol.packet` is registered by `SimuKit.Reference`. It supports unsigned/signed 8/16/32-bit scalars, fixed-width or one bounded final payload-sized HEX/Base64/strict ASCII field, constants, byte-count fields, and the existing sum8, xor8, CRC-16/MODBUS, CRC-32/ISO and configurable CRC calculation. It resolves absolute, sequential, earlier-field-relative, and packet-end-relative offsets. Named request/response/bidirectional layouts can be selected by a discriminator. The codec validates field overlap and packet bounds before encoding.
- Named layouts and discriminator selection are implemented. Conditions and optional fields are unsupported. Variable lengths are limited to one final payload-backed field; other dynamic length expressions and dependency chains are unsupported.
- Checksum coverage can be configured as a start and optional fixed length. Checksum position may be absolute or packet-end-relative; end-relative placement can follow a payload-sized field. Dynamic coverage expressions and per-layout checksums remain unsupported.
- Studio Protocol Designer edits one ordered list of fields, exposes offset modes, payload sizing, checksum position and coverage, and calls the registered adapter for encode/decode preview. It still has one layout and one encoded/decoded preview path.
- `framing.length-prefix` handles one length-prefixed frame definition, including 1/2/4-byte endian choice, optional prefix-inclusive length and a bounded frame. `framing.escaped-delimiter` handles one start/end/escape definition. `framing.time-gap` handles idle-delimited data.
- Framing adapter calls can return one complete frame, one incomplete frame or an invalid result with a consumed byte count. `framing.composite` now combines bounded control-byte definitions and delegated framing adapters with optional markers, priorities, partial-frame handling and resynchronization. Multiple frames are consumed through repeated calls over the remaining input. It reuses existing framing adapters for length-prefix encoding/decoding.
- The framing/protocol ownership contract is documented in transport guidance and ADR-023. `IWireByteOwnership` allows adapters to declare semantic roles, distinguishing protocol lengths from frame lengths; packet codec reports generated protocol lengths/checksums, framing adapters report markers/frame prefixes, and Engine rejects overlapping roles at startup when both adapters implement the interface. Opaque third-party adapters without the optional declaration cannot be checked.
- `SimuKit.Engine.CommunicationSessionCoordinator` provides per-connection pending ACK/NAK exchanges, bounded retransmission, reset, and bounded cached response replay. Each Simulator runtime owns one; `SimulatorInstance` can send encoded request bytes via framing/outbox. Simulator profiles can identify decoded command names as ACK/NAK, which the receive path routes to the oldest pending exchange on that connection. General handshake transitions and payload-based correlation rules are not available. Generic SDK invocation models/contracts and `SdkInvocationRuntime` support typed calls, logical connection handles, bounded timeouts, per-connection serialization, metadata-only bounded history, and up to 16 injected strategies for continue/delay/synthetic-error faults. Native bridge generation and profile-driven fault selection are not implemented. No CRT-288 header or model-specific protocol source was located in the repository files reviewed, so command values, wire variant, serial settings and native ABI cannot be verified from current repository evidence.

## Exact requested gaps

| Capability | Existing state | Work required |
|---|---|---|
| Variable packet length and payload-sized fields | One final bounded payload-sized HEX/Base64/ASCII field supported | General dynamic fields, multiple variable regions and payload-dependent generated length expressions |
| Multiple request/response layouts and discriminators | Named request/response/bidirectional layouts and discriminator selection implemented | Add optional/conditional field behavior and graphical layout authoring |
| Sequential, relative, end-relative offsets | Implemented in the first packet slice | Extend resolution to dynamic field plans and named layouts |
| Dynamic lengths and length dependencies | `source:length` now uses actual encoded size for the bounded payload-sized field; other targets use configured width | General dependency plans, cycle rejection and semantic length expressions |
| Markers, conditional/optional fields, command identity | Constants only | Declarative presence and selection rules with deterministic decode behavior |
| Dynamic checksum position/coverage | Absolute/end-relative position; fixed-start/ranged coverage, reusing existing checksum algorithms | Layout-selected positions and dynamic coverage expressions |
| Composite framing and standalone controls | `framing.composite` delegates framing, recognizes control bytes, markers, buffering/resync/recovery, and enforces bounds | Add Studio graphical authoring and a machine-readable ownership contract that can be validated |
| Layer ownership of header/length/checksum | Optional ownership declarations and pre-endpoint overlap validation for participating adapters | Extend declarations to all relevant adapters and retain documentation for opaque extensions |
| Studio graphical authoring | Fixed fields and adapter preview | Graphical layout/dependency/framing authoring and preview of selected layouts |
| Handshake/runtime session state | Engine coordinator primitive with ack/retry/timeout/cancellation/reset/cache; not runtime-wired or profile-driven | Integrate lifecycle and ack routing; add configurable transitions and engine-level isolation tests |
| Generic SDK invocation and native bridge | Typed invocation models/contracts plus Engine runtime lifecycle, timeout, serialization, bounded metadata history and injected pre-call fault strategies | Add profile-driven fault selection and explicitly enabled test-only native bridge generation |
| CRT-288 validation | No supplied header/spec evidence found in reviewed repository | Obtain and verify model-specific header/docs, application P/Invoke and vendor exports before claiming support |

## Proposed implementation gates

1. **Generic packet codec:** extend `protocol.packet` compatibly; update schema, Studio editor/preview, docs and automated vectors.
2. **Composite framing:** add a generic framing extension where it fits existing adapter lifecycle; specify byte ownership and prove mixed control/data recovery.
3. **Communication sessions:** implement and test generic connection-scoped handshake behavior without engine CRT-288 branches.
4. **CRT-288 serial profile:** only after authoritative model/version evidence and real virtual serial validation are available.
5. **SDK invocation and bridge:** implement portable invocation abstractions before optional native code generation and target-specific ABI validation.

No CRT-288 behavior, DLL semantics, buffer capacities, or protocol variant is inferred by this audit.
