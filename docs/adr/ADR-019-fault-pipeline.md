# ADR-019: Bounded post-commit fault pipeline

## Status

Accepted for P12.

## Context

P12 requires reproducible communication faults while preserving the engine's actor ordering and state commit semantics. The current engine stores validated profile JSON and already owns delayed sends, bounded outboxes, transport capabilities, and a bounded metadata-only trace.

## Decision

Apply common outbound faults after behavior state is committed and before envelopes enter the existing ordered scheduler. The P12 strategies are selected by the extensible configuration identifier (`fault.delay`, `fault.drop`, `fault.timeout`, `fault.corrupt`, `fault.fragment`, `fault.disconnect`). Occurrence counts are scoped to a device session and reset with device state. Probability uses a per-device seeded generator. Delay is scheduled through the injected `TimeProvider`; engine code does not sleep. Fragment envelopes enter the same ordered outbox. Disconnect requests are gated by the transport's `disconnect` capability and produce a diagnostic when unsupported.

The engine owns trigger selection, seeded probability, output bounds, delay scheduling, transport capability checks, and trace recording. Strategy behavior is supplied through the public `IFaultInjectionStrategy` extension contract and the normal resolver. Built-in reference strategies are registered by `ReferencePlugins`; third-party strategies use the same factory contract. Strategy factories are created during device runtime construction before any transport is started, so an unregistered strategy or invalid built-in settings fail before a listening endpoint is opened. Plugin-specific settings schemas can be advertised by descriptors and validated by the configuration loader where those schemas are installed.

## Consequences

- Behavior state remains committed if a response is dropped, delayed, corrupted, or fragmented.
- Reports expose retained trace counts and diagnostic codes only; payload bytes and profile values are not copied into reports.
- Receive-side faults and transport disconnect execution remain unsupported by current transports. Custom strategy plugins are supported; unsupported disconnect requests are observable and never reported as applied.
- The common fault IDs are configuration values and remain extensible; no protocol-specific logic is introduced into the engine.
