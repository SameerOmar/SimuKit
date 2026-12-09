# 09 — Advanced components

## Scenario engine (P14)
Scenario is a versioned JSON document with id, timeout, variables and ordered steps. Step has id, action plugin, settings, optional timeout/condition. Built-ins: waitForRule/message/state (cursor semantics), triggerEvent, setVariable, setFault, clearFault, delay, assert, parallel, bounded loop. Execute with cancellation, overall deadline and step budget; parallel branches write isolated local variables or explicit merge, device actors serialize operations. Fail-fast default; report step outcomes and trace range. No arbitrary script in profiles. Example workflow enable cash -> trigger insertion -> wait print -> verify totals. Scenarios use public SDK API, not engine internals.

## Recording and replay (P15)
The optional `SimuKit.Recording` feature provides a loopback TCP proxy, bounded sanitized JSONL capture, import validation, and exact or unique request-matched replay. It is separate from Engine and is not enabled by default. See [recording format](recording-format.md) and [ADR-021](adr/ADR-021-recording-and-replay.md) for guarantees and limitations. TCP chunks are observations because no protocol framing is inferred.

## CLI (P17)
`SimuKit.Cli` is a standalone .NET 10 composition root and does not load manifest assemblies during validation or listing.

```text
simukit validate <workspace.json> [--json]
simukit run <workspace.json> [--json] [--stdin-cancel]
simukit plugins list [--json]
simukit plugins validate <plugin.manifest.json> [--json]
simukit providers list [--json]
simukit providers doctor [provider-id] [--json]
simukit scenario run <scenario.json> --workspace <workspace.json> [--json]
simukit record <capture.jsonl> --upstream <ip:port> [--listen <loopback-ip:port>] [--include-payload] [--allow-remote-upstream]
simukit replay <capture.jsonl> --request <hex> [--connection <id>] [--match exact|request] [--json]
```

`run` validates and starts the complete workspace, emits a ready event with session ID and published device endpoints, then waits for Ctrl+C. `--stdin-cancel` supports redirected process control: writing byte `0x03` requests the same orderly cancellation and exit 130. `record` requires an explicitly named upstream; the listener must be loopback, remote upstream requires explicit opt-in, and payload capture is sanitized by default. It writes the final bounded JSONL segment when stopped. `replay` validates a capture and returns one response for the supplied request bytes; it does not create a network listener. Scenario paths must remain within the workspace directory. `plugins validate` checks manifest data and entry-file presence without loading executable code.

Exit codes: 0 success, 2 invalid configuration/capture, 3 missing provider or dependency, 4 usage/startup/runtime failure, 5 scenario assertion failure, and 130 interrupted. No driver installation command is provided. Control running sessions through this foreground process or the future server API, not implicit global state.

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
