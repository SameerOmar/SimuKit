# ADR-019: Bounded post-commit fault pipeline

## Status

Accepted for P12.

## Context

P12 requires reproducible communication faults while preserving the engine's actor ordering and state commit semantics. The current engine stores validated profile JSON and already owns delayed sends, bounded outboxes, transport capabilities, and a bounded metadata-only trace.

## Decision

Apply common outbound faults after behavior state is committed and before envelopes enter the existing ordered scheduler. The P12 strategies are selected by the extensible configuration identifier (`fault.delay`, `fault.drop`, `fault.timeout`, `fault.corrupt`, `fault.fragment`, `fault.disconnect`). Occurrence counts are scoped to a device session and reset with device state. Probability uses a per-device seeded generator. Delay is scheduled through the injected `TimeProvider`; engine code does not sleep. Fragment envelopes enter the same ordered outbox. Disconnect requests are gated by the transport's `disconnect` capability and produce a diagnostic when unsupported.

The initial strategy dispatch lives in the engine because the existing public plugin contracts have no fault-stage contract and the profile semantic validator is owned by the behavior extension. This is a deliberate P12 implementation boundary: P16 may replace the internal selection table with a public strategy factory contract after a contract/version compatibility design. Custom fault strategy execution is not claimed in P12.

## Consequences

- Behavior state remains committed if a response is dropped, delayed, corrupted, or fragmented.
- Reports expose retained trace counts and diagnostic codes only; payload bytes and profile values are not copied into reports.
- Receive-side faults, transport disconnect execution, and custom fault plugins remain unsupported. Unsupported disconnects are observable and never reported as applied.
- The common fault IDs are configuration values and remain extensible; no protocol-specific logic is introduced into the engine.
