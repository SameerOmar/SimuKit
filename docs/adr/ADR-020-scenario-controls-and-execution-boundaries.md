# ADR-020: Scenario controls and execution boundaries

## Status

Accepted

## Context

P14 scenarios need to update declared device variables and toggle declared profile faults while preserving per-device serialization. Scenario actions also need framework-neutral event, state, and rule helpers. A scenario document must remain data and must not contain executable scripts.

## Decision

- Additive `SimulationDevice` and `SimuKitTestDevice` controls enqueue variable and fault changes through the existing per-device actor. Variables must already be declared and retain their JSON value kind. Faults are addressed by their profile ID; the existing fault strategy remains plugin-selected.
- Reset restores the profile's initial fault-enabled settings and state. Runtime controls emit metadata-only trace kinds and do not record variable values.
- Put scenario definitions, registry, scheduler, and built-in actions in the framework-neutral `SimuKit.Scenarios` feature package. It depends on the public Testing SDK and uses its event/wait/control methods. It does not reference WPF or concrete plugins.
- Validate the complete action tree before execution. A registry contains explicitly trusted in-process action implementations. JSON scenarios cannot load assemblies, invoke methods, or execute scripts.
- A scenario has an overall timeout and execution budget. Parallel branches receive isolated variable scopes; optional `lastWriterWins` merge is deterministic by branch order. Device mutations still pass through the device actor.
- Scenario delays, overall and per-step deadlines, and Testing SDK state/rule wait deadlines use the runner's injected `TimeProvider`.

## Consequences

The Testing SDK gains additive actor-backed variable/fault controls. User-defined actions are trusted executable code and must be registered by the host. The JSON schema bounds document size, nesting, step counts, and loop/parallel sizes. Scenario reports contain step IDs, action IDs, statuses, timestamps, safe failure codes, and trace sequence bounds; they omit action payloads and variable values.
