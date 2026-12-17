# 09 — Advanced components

## Scenario engine (P14)
Scenario is a versioned JSON document with id, timeout, variables and ordered steps. Step has id, action plugin, settings, optional timeout/condition. Built-ins: waitForRule/message/state (cursor semantics), triggerEvent, setVariable, setFault, clearFault, delay, assert, parallel, bounded loop. Execute with cancellation, overall deadline and step budget; parallel branches write isolated local variables or explicit merge, simulator actors serialize operations. Fail-fast default; report step outcomes and trace range. No arbitrary script in profiles. Example workflow enable cash -> trigger insertion -> wait print -> verify totals. Scenarios use public SDK API, not engine internals.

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

`run` validates and starts the complete workspace, emits a ready event with session ID and published simulator endpoints, then waits for Ctrl+C. `--stdin-cancel` supports redirected process control: writing byte `0x03` requests the same orderly cancellation and exit 130. `record` requires an explicitly named upstream; the listener must be loopback, remote upstream requires explicit opt-in, and payload capture is sanitized by default. It writes the final bounded JSONL segment when stopped. `replay` validates a capture and returns one response for the supplied request bytes; it does not create a network listener. Scenario paths must remain within the workspace directory. `plugins validate` checks manifest data and entry-file presence without loading executable code.

Exit codes: 0 success, 2 invalid configuration/capture, 3 missing provider or dependency, 4 usage/startup/runtime failure, 5 scenario assertion failure, and 130 interrupted. No driver installation command is provided. Control running sessions through this foreground process or the future server API, not implicit global state.

## Server (P18)
`SimuKit.Server` is a separate ASP.NET Core composition root. The control plane defaults to `127.0.0.1:8080`; its health probe is public, while every `/api/v1` operation requires a bearer API key. Non-loopback binding requires `SIMUKIT_ALLOW_REMOTE_BIND=true`, a TLS certificate, API keys, and a separate advertised address. CORS and anonymous access are disabled. The server starts only workspaces in its configured approved catalog; clients send an ID and cannot submit paths, profiles, manifests, or plugin code.

The v1 management API is rooted at `/api/v1`:

| Method/path | Behavior |
|---|---|
| `GET /info` | API version and distinct bind/advertised management addresses |
| `POST /sessions` | Starts a ready session from `{ "workspaceId": "demo" }`; returns session ID, lifecycle, TTL and simulator endpoints |
| `GET /sessions/{id}` | Session lifecycle and simulator snapshots |
| `DELETE /sessions/{id}` | Idempotent stop and deterministic disposal |
| `GET /sessions/{id}/simulators` | simulator state, revisions, endpoint details, and variable names/types (not values) |
| `POST /sessions/{id}/simulators/{SimulatorId}/events` | Queues a named simulator event with bounded JSON parameters |
| `PATCH /sessions/{id}/simulators/{SimulatorId}/variables` | Sets a declared variable while preserving its JSON type |
| `POST /sessions/{id}/simulators/{SimulatorId}/faults` | Enables or disables a profile-declared fault |
| `GET /sessions/{id}/traffic?after=...&limit=...` | Bounded metadata-only trace page with cursor and truncation flag |
| `GET /plugins` | Safe registered plugin and extension descriptors with extensible capability identifiers |
| WebSocket `/api/v1/diagnostics` | SignalR JSON protocol; invoke `Subscribe(sessionId, after)` to receive bounded `Trace`, `Diagnostic`, `Gap`, and `SessionEnded` messages |

Credentials map to stable owner IDs. Each session is owned by the credential that created it; another owner receives 404 for reads/stops to avoid leaking session existence. Errors use RFC 9457-style bodies and stable codes: 400 validation, 401 missing/invalid credential, 404 unavailable resource or wrong owner, 409 lifecycle conflict, 429 quota, and 503 startup/provider/runtime failure. Active session count, per-owner sessions, diagnostic subscriptions, request bodies, event parameters, variable values, trace history and trace messages are bounded. Sessions expire at the earlier of their absolute lifetime and idle TTL. Disconnecting a SignalR client releases its subscription; reconnect with the last received sequence. If bounded trace retention has overwritten that cursor, the server emits `Gap` with the earliest retained sequence.

The remote client library uses `HttpClient` and the BCL `ClientWebSocket` SignalR JSON protocol. Repeated deletion of a missing session succeeds, while a session owned by another credential remains a 404 error to the client. Management and simulated simulator endpoints remain separate: simulator addresses are returned directly, and `GET /info` reports the control bind address separately from its optional public address. Network topology may make a simulation endpoint inaccessible from a remote client; configure the transport and deployment port mapping for the advertised reachability. Endpoint metadata is bounded and sensitive-key names and URI query/user-info are omitted from management responses. Variable names and JSON types are returned; variable values and traffic payloads are not.

`SIMUKIT_PROFILE_ROOT` selects the trusted workspace root; `SIMUKIT_WORKSPACE_CATALOG` is an operator-configured JSON object from workspace IDs to relative files. Configure one bearer key with `SIMUKIT_API_KEY` and optional `SIMUKIT_API_OWNER`, or multiple owner/token pairs through `SIMUKIT_API_KEYS`. Other settings are `SIMUKIT_BIND_ADDRESS`, `SIMUKIT_PORT`, `SIMUKIT_ALLOW_REMOTE_BIND`, `SIMUKIT_TLS_CERTIFICATE`, `SIMUKIT_TLS_CERTIFICATE_PASSWORD`, and `SIMUKIT_ADVERTISED_ADDRESS`. Secrets are never included in logs or API responses. See [server operations](../src/Apps/SimuKit.Server/README.md) and [ADR-023](adr/ADR-023-server-control-plane-boundaries.md).

The multi-stage Dockerfile publishes the server and approved sample profiles. The container does not install serial drivers; network transports work inside the container, while virtual serial requires an explicit host simulator/PTY configuration and mapping. Run the real image smoke with `pwsh -NoProfile -File eng/test-server-container.ps1`. The API's default loopback binding remains in force unless deployment explicitly supplies TLS, authentication, remote binding, and an advertised management address.

## Observability
ILogger structured scope session/simulator/correlation; EventSource or OpenTelemetry counters for messages, unmatched, failures, queue depth, active sessions, lease count, request latency. Avoid high-cardinality metric labels (session IDs in logs not metrics). Trace retention bounded. Reports JSON, escaped HTML, JUnit XML; redact at capture/export; include tool/version, OS, config hash, seed, test outcome, truncated count. No telemetry sent externally by default.

## P14 scenario engine

Version 1.0 scenario documents use `schemas/scenario.schema.json`. `ScenarioDocumentLoader` enforces a one MiB document limit, local workspace file containment, duplicate-key rejection, schema validation, and immutable JSON snapshots. `ScenarioRunner` preflights registered actions before side effects and enforces the scenario deadline and step budget. Built-ins wait for states/rule matches, trigger profile events, set scenario or declared simulator variables, toggle declared faults, delay, assert state/variable values, run bounded loops, and execute parallel branches. Parallel branches receive isolated variable scopes; `lastWriterWins` merges in deterministic branch order. Reports contain bounded step metadata and trace sequence bounds without payload or variable contents. Scenarios contain data only; custom action implementations are trusted code registered by the caller.

The Testing SDK's additive `SetVariableAsync` and `SetFaultEnabledAsync` controls are actor-queued. simulator variables must be declared and retain their JSON kind; simulator faults must exist in the profile. Reset restores configured fault enablement. See [ADR-020](adr/ADR-020-scenario-controls-and-execution-boundaries.md) and `profiles/scenarios/cash-payment.json`.
