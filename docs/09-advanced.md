# 09 — Advanced components

## Scenario engine (P14)
Scenario is a versioned JSON document with id, timeout, variables and ordered steps. Step has id, action plugin, settings, optional timeout/condition. Built-ins: waitForRule/message/state (cursor semantics), triggerEvent, setVariable, setFault, clearFault, delay, assert, parallel, bounded loop. Execute with cancellation, overall deadline and step budget; parallel branches write isolated local variables or explicit merge, device actors serialize operations. Fail-fast default; report step outcomes and trace range. No arbitrary script in profiles. Example workflow enable cash -> trigger insertion -> wait print -> verify totals. Scenarios use public SDK API, not engine internals.

## Recording and replay (P15)
Proxy separate from device engine, bidirectional streams with backpressure and transport-aware framing. Real device connection explicitly configured. Trace schema version, correlation, direction, sequence, monotonic delta, raw/decoded preview, redaction flag, session/device, transport. Bounded recording storage, rotation and explicit opt-in raw capture; payment/credential data never captured by default. Replay modes exact sequence/timing, request matched, stateful rule approximation; missing or ambiguous match is explicit diagnostic. Never present inferred device behavior as vendor truth. Recording files JSONL with manifest and checksum, safe parser, size limits; sanitized export default.

## CLI (P17)
`simukit validate <file>`, `run <workspace>`, `plugins list|validate`, `providers list|doctor`, `scenario run <file>`, `record`, `replay`. Run uses Ctrl+C cancellation, readiness output containing session endpoints, structured JSON output option. Exit 0 success, 2 invalid config, 3 missing dependency, 4 startup/runtime failure, 5 scenario assertion failure, 130 interrupted. No driver installation command in MVP. Control running sessions through server or explicit local control channel, not implicit global state.

## Server (P18)
ASP.NET Core control plane with separate simulated endpoints. Default loopback, explicit remote binding and TLS/auth. API version `/api/v1`:
| Method/path | Behavior |
|---|---|
| POST /sessions | validate workspace payload or approved profile ID, create session, 201 + endpoint list |
| GET /sessions/{id} | snapshot + lifecycle |
| DELETE /sessions/{id} | idempotent stop/dispose |
| GET /sessions/{id}/devices | device snapshots |
| POST /sessions/{id}/devices/{deviceId}/events | validated event, return command outcome |
| PATCH /sessions/{id}/devices/{deviceId}/variables | typed runtime overrides |
| POST /sessions/{id}/devices/{deviceId}/faults | set/clear fault |
| GET /sessions/{id}/traffic?after=...&limit=... | bounded trace page, truncation flag |
| GET /plugins | safe descriptors/capabilities, no secrets |

ProblemDetails error mapping: 400 validation, 401/403 auth, 404 not found, 409 lifecycle conflict, 429 quota, 503 unavailable provider. Session scoped ownership, every request authorizes session access; no arbitrary filesystem path or plugin upload through API. SignalR stream with bounded subscriptions and reconnect cursor; slow clients dropped or receive gap notice. Server session quotas, TTL, idle cleanup, total trace budgets and startup rate limit. Docker supports network transports; virtual serial only with explicit device/PTY environment. Client SDK mirrors host control interface where feasible, but remote endpoints may be inaccessible due to network topology; expose advertised address separately from bind address.

## Observability
ILogger structured scope session/device/correlation; EventSource or OpenTelemetry counters for messages, unmatched, failures, queue depth, active sessions, lease count, request latency. Avoid high-cardinality metric labels (session IDs in logs not metrics). Trace retention bounded. Reports JSON, escaped HTML, JUnit XML; redact at capture/export; include tool/version, OS, config hash, seed, test outcome, truncated count. No telemetry sent externally by default.

## P14 scenario engine

Version 1.0 scenario documents use `schemas/scenario.schema.json`. `ScenarioDocumentLoader` enforces a one MiB document limit, local workspace file containment, duplicate-key rejection, schema validation, and immutable JSON snapshots. `ScenarioRunner` preflights registered actions before side effects and enforces the scenario deadline and step budget. Built-ins wait for states/rule matches, trigger profile events, set scenario or declared device variables, toggle declared faults, delay, assert state/variable values, run bounded loops, and execute parallel branches. Parallel branches receive isolated variable scopes; `lastWriterWins` merges in deterministic branch order. Reports contain bounded step metadata and trace sequence bounds without payload or variable contents. Scenarios contain data only; custom action implementations are trusted code registered by the caller.

The Testing SDK's additive `SetVariableAsync` and `SetFaultEnabledAsync` controls are actor-queued. Device variables must be declared and retain their JSON kind; device faults must exist in the profile. Reset restores configured fault enablement. See [ADR-020](adr/ADR-020-scenario-controls-and-execution-boundaries.md) and `profiles/scenarios/cash-payment.json`.
