# Codex phase implementation prompts

Implement one phase at a time. Prefix each phase with the template in START.md. Phase numbers are the established P00–P21 roadmap; dependencies are minimum gates, not permission to skip unfinished prerequisites. Each phase includes unit/integration tests, documentation and status updates. For unsupported hardware/OS, report skipped tests and preserve the relevant release blocker.

## P00 — Foundation
Prerequisites: none. Read architecture docs: 02,10 (number prefixes).

**Implementation prompt:** Initialize repository, SDK pin, central package versions, nullable/analyzers, solution filters, CI matrix, license proposal, architecture tests and status ledger.

**Acceptance gate:** Clean build and CI configuration; verify no WPF dependency in headless projects.

Deliver a reviewable diff, actual build/test commands and outcomes, and update implementation-status.md. Stop at this gate.

## P01 — Domain and public contracts
Prerequisites: P00. Read architecture docs: 03,04 (number prefixes).

**Implementation prompt:** Implement immutable shared models, typed diagnostics, extension descriptors, capabilities, lease interfaces, adapter factories and public API docs.

**Acceptance gate:** Compile external contract consumer; API baseline; no concrete plugin references.

Deliver a reviewable diff, actual build/test commands and outcomes, and update implementation-status.md. Stop at this gate.

## P02 — Plugin host
Prerequisites: P01. Read architecture docs: 04,10 (number prefixes).

**Implementation prompt:** Implement frozen registry, factory scoping, static registration, manifest discovery, dependency resolver, compatibility checks, trusted allowlist, transactional registration.

**Acceptance gate:** Separate DLL registers with unchanged engine binaries; duplicate, missing dependency and contract identity tests.

Deliver a reviewable diff, actual build/test commands and outcomes, and update implementation-status.md. Stop at this gate.

## P03 — JSON configuration
Prerequisites: P02. Read architecture docs: 05 (number prefixes).

**Implementation prompt:** Implement versioned workspace/simulator/manifest loader, structural and semantic validation, plugin settings schemas, override merge, path containment, useful diagnostics.

**Acceptance gate:** Validate supplied fixtures; malformed, duplicate key, invalid reference and traversal cases rejected before startup.

Deliver a reviewable diff, actual build/test commands and outcomes, and update implementation-status.md. Stop at this gate.

## P04 — Simulation engine
Prerequisites: P03. Read architecture docs: 03,04 (number prefixes).

**Implementation prompt:** Implement builder, session/simulator handles, lifecycle, mailbox, stream framing integration, scheduler/outbox, snapshots, bounded trace, cancellation and rollback.

**Acceptance gate:** Fake adapters verify readiness, ordering, reset generation, independent state, rollback and deterministic disposal.

Deliver a reviewable diff, actual build/test commands and outcomes, and update implementation-status.md. Stop at this gate.

## P05 — Generic behavior plugin
Prerequisites: P04. Read architecture docs: 05 (number prefixes).

**Implementation prompt:** Implement first-match rules, typed variables, conditions, actions, event params, restricted expressions, post-action response templates and default response.

**Acceptance gate:** Rule order, state/event constraints, type errors, atomic commit, deterministic functions and unmatched tests.

Deliver a reviewable diff, actual build/test commands and outcomes, and update implementation-status.md. Stop at this gate.

## P06 — In-memory and reference plugins
Prerequisites: P05. Read architecture docs: 03,05,06 (number prefixes).

**Implementation prompt:** Implement duplex transport, binary/ASCII codecs, basic delimiter/fixed/pass-through framing, matchers and response generators; default composition package initial version.

**Acceptance gate:** Run cash profile via explicit in-memory override; split/coalesced input and fake-time events; concurrent sessions.

Deliver a reviewable diff, actual build/test commands and outcomes, and update implementation-status.md. Stop at this gate.

## P07 — Serial transport
Prerequisites: P06. Read architecture docs: 06 (number prefixes).

**Implementation prompt:** Implement System.IO.Ports transport, physical/virtual mode, endpoint metadata, read/write lifecycle, cancellation, timeout and binary integrity. Resolve provider by contract.

**Acceptance gate:** Unit/contract with fake port abstraction; OS tests conditional on P08. No concrete provider dependency.

Deliver a reviewable diff, actual build/test commands and outcomes, and update implementation-status.md. Stop at this gate.

## P08 — Virtual port plugins
Prerequisites: P07. Read architecture docs: 06,07 (number prefixes).

**Implementation prompt:** Implement Existing provider, resolver, owned leases and at least one Windows candidate plus socat; evaluate com0com alternative. Implement safe process wrapper and conflict/cleanup diagnostics.

**Acceptance gate:** Run POC on target OS for byte integrity, parallel leases, cancellation and preservation; unavailable runners block corresponding support claim.

Deliver a reviewable diff, actual build/test commands and outcomes, and update implementation-status.md. Stop at this gate.

## P09 — HTTP plugins
Prerequisites: P06. Read architecture docs: 06 (number prefixes).

**Implementation prompt:** Implement Kestrel transport and HTTP/JSON codecs, real dynamic endpoint, typed request metadata, pending correlation, routes, body matching, status/headers, controlled callbacks.

**Acceptance gate:** Real HttpClient payment profile, cancellation and concurrent requests; no leaks; callback policy tests.

Deliver a reviewable diff, actual build/test commands and outcomes, and update implementation-status.md. Stop at this gate.

## P10 — Framing and configurable protocols
Prerequisites: P07,P09. Read architecture docs: 05,06 (number prefixes).

**Implementation prompt:** Implement length-prefix/time gap framing, packet fields, checksums and escaping; generic protocol schema and validation.

**Acceptance gate:** Known checksum vectors, boundary/fuzz tests, encode/decode supported messages, malformed lengths progress.

Deliver a reviewable diff, actual build/test commands and outcomes, and update implementation-status.md. Stop at this gate.

## P11 — Testing SDK
Prerequisites: P08,P09,P10. Read architecture docs: 07 (number prefixes).

**Implementation prompt:** Implement fluent host/profile API, overrides, simulator handles, wait/verify/sequence assertions, fixtures and framework-specific adapters, plugin contract tests.

**Acceptance gate:** Serial + HTTP same session, real endpoint tests, parallel sessions, history truncation and clean package consumer.

Deliver a reviewable diff, actual build/test commands and outcomes, and update implementation-status.md. Stop at this gate.

## P12 — Faults and diagnostics
Prerequisites: P11. Read architecture docs: 03,05,07,09 (number prefixes).

**Implementation prompt:** Implement fault strategies, deterministic occurrence/probability, delay/drop/corruption/fragmentation, capability-checked disconnect, trace and reports.

**Acceptance gate:** Reproducible fault tests, no real sleep for engine time, response/state order; run G1–G10 MVP gates.

Deliver a reviewable diff, actual build/test commands and outcomes, and update implementation-status.md. Stop at this gate.

## P13 — Network transports
Prerequisites: P12. Read architecture docs: 06 (number prefixes).

**Implementation prompt:** Implement TCP/UDP/WebSocket plugins, per-connection framing, datagram preservation, limits and lifecycle.

**Acceptance gate:** Real network clients, concurrent connections, malformed inputs, disconnect and cleanup; no core changes.

Deliver a reviewable diff, actual build/test commands and outcomes, and update implementation-status.md. Stop at this gate.

## P14 — Scenario engine
Prerequisites: P12. Read architecture docs: 09 (number prefixes).

**Implementation prompt:** Implement versioned scenario schema, action registry, waits, event/control/assertion steps, bounded loops and parallel execution.

**Acceptance gate:** Multi-simulator cash/HTTP workflow, timeout, cancellation, parallel isolation and reports.

Deliver a reviewable diff, actual build/test commands and outcomes, and update implementation-status.md. Stop at this gate.

## P15 — Recording and replay
Prerequisites: P13,P14. Read architecture docs: 09,10 (number prefixes).

**Implementation prompt:** Implement proxy, sanitized JSONL format, recording bounds, exact/request-matched replay, diagnostics and import validation.

**Acceptance gate:** Replay fixture matches byte sequence and timing; redaction and invalid capture tests.

Deliver a reviewable diff, actual build/test commands and outcomes, and update implementation-status.md. Stop at this gate.

## P16 — Scripting and reference protocols
Prerequisites: P10,P12. Read architecture docs: 04,06,10 (number prefixes).

**Implementation prompt:** Implement opt-in bounded expression/script extensions, documented reference Modbus/ccTalk/ESC-POS subsets with verified specs; independent sample plugin.

**Acceptance gate:** Known protocol vectors and supported feature matrix; sandbox limitations documented; external package consumer tests.

Deliver a reviewable diff, actual build/test commands and outcomes, and update implementation-status.md. Stop at this gate.

## P17 — CLI
Prerequisites: P14,P15. Read architecture docs: 09 (number prefixes).

**Implementation prompt:** Implement run/validate/plugins/providers/scenario/record/replay commands, cancellation, structured readiness and exits.

**Acceptance gate:** Process-level tests for success, config error, missing provider, assertion failure and interrupt.

Deliver a reviewable diff, actual build/test commands and outcomes, and update implementation-status.md. Stop at this gate.

## P18 — Simulation server
Prerequisites: P14,P17. Read architecture docs: 09,10 (number prefixes).

**Implementation prompt:** Implement versioned session APIs, remote client, authorization, quotas, streaming diagnostics, separate endpoints and Docker.

**Acceptance gate:** Cross-session authorization, quota, TTL, cancellation and container smoke tests.

Deliver a reviewable diff, actual build/test commands and outcomes, and update implementation-status.md. Stop at this gate.

## P19 — WPF Studio
Prerequisites: P12,P14,P15. Read architecture docs: 08 (number prefixes).

**Implementation prompt:** Implement P19.01–P19.18 slices with MVVM, dynamic schema forms, JSON editing, live controls/traffic and plugin/provider managers.

**Acceptance gate:** Windows build, VM tests, real runtime smoke, accessibility and dynamic external schema UI; no WPF dependency in core.

Deliver a reviewable diff, actual build/test commands and outcomes, and update implementation-status.md. Stop at this gate.

## P20 — Documentation and ecosystem
Prerequisites: P16,P17,P18,P19. Read architecture docs: 01,07,10 (number prefixes).

**Implementation prompt:** Complete quickstarts, API reference, schema reference, external plugin/provider guides, samples and contribution workflow.

**Acceptance gate:** Fresh developer can run documented HTTP/in-memory quickstarts and serial with documented prerequisites.

Deliver a reviewable diff, actual build/test commands and outcomes, and update implementation-status.md. Stop at this gate.

## P21 — Release readiness
Prerequisites: P20. Read architecture docs: 10 (number prefixes).

**Implementation prompt:** Pack NuGet, installer and container; API compatibility, SBOM, licenses, security, benchmark and OS matrix, release notes.

**Acceptance gate:** Clean package installation, release artifact verification, documented test evidence and human approval before publish.

Deliver a reviewable diff, actual build/test commands and outcomes, and update implementation-status.md. Stop at this gate.
