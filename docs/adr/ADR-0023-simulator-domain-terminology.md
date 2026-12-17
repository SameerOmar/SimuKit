# ADR-0023: Rename Device domain abstraction to Simulator

- Status: Accepted
- Date: 2026-12-17

## Context

SimuKit has expanded from peripheral simulation to APIs, external services, software systems, and network endpoints. “Device” incorrectly implies physical hardware and is ambiguous beside actual serial/USB hardware and external protocol terminology.

## Decision

Use **Simulator** for every SimuKit-managed simulated component. Keep **Simulation** for the execution environment and **Device** for actual hardware or externally defined terms. Workspace JSON uses `simulators`; individual profile identity remains `id`/`name`. The workspace stays schema version 1.0 and accepts its previous `devices` property through an explicit normalization step. Conflicting aliases are rejected. New writes use canonical terminology.

## Alternatives considered

- Keep Device and clarify in documentation: rejected because the word continues to mislead across APIs and product UI.
- Rename the whole system to Simulator: rejected because Simulation Host, Simulation Session, and Simulation Engine identify distinct concepts.
- Accept only a new configuration version: rejected because existing supported workspaces should remain readable.

## Consequences

Public model and plugin contract identifiers change; the current packages are unpublished, so consumers should rebuild rather than rely on obsolete forwarding members. The plugin contract major version advances to 2.0. Built-in plugins declare 2.0, and the host rejects unbounded plugin ranges from a different major so stale assemblies cannot be silently loaded. Third-party plugins must target the updated contract or explicitly declare a compatible range. Legacy workspace files continue to load. Profile schema filename changes to `simulator-profile.schema.json`; generic profile fields and actual hardware/protocol identifiers remain unchanged. Historical screenshots and external-format fields are not rewritten.
