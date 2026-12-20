# 03 — Low-level engine and domain design

## Model catalog
| Type | Fields / constraints |
|---|---|
| SimulationDefinition | schemaVersion, name, limits, seed, simulator definitions, plugin policy; immutable |
| SimulatorDefinition | id (unique per session), name, enabled, transport, optional framing, protocol, behavior, rules, events, faults, default response |
| PluginSelection | plugin string, settings JsonElement clone; opaque to core |
| SessionId / SimulatorId | GUID session; ordinal case-sensitive string simulator ID |
| SimulationSession | id, lifecycle, createdAt, cancellation, simulators, scheduler, history; runtime only |
| SimulatorRuntime | sessionId, SimulatorId, lifecycle, current state snapshot, typed variables, counters, adapter instances, mailbox |
| SimulationEndpoint | kind string, address, metadata; e.g. COM41 or http://127.0.0.1:49152 |
| TransportEnvelope | endpointId, connectionId, correlationId, owned payload, typed/opaque metadata, timestamp, message boundary |
| ProtocolMessage | protocolId, command, raw frame, decoded payload, fields, metadata, correlation |
| SimulatorEvent | name, typed parameters, timestamp, source, eventId |
| RuleDefinition | id, priority, matcher, conditions, actions, response, transition |
| FaultDefinition | id, enabled, trigger, plugin, settings, pipeline stage |
| CommunicationRecord | seq, timestamp, session/simulator, direction, correlation, payload preview, original length, ruleId, faultId, outcome |
| Diagnostic | code, severity, message, file, JSON pointer, session/simulator, exception summary |
| PortLease | id, provider, client/simulator endpoint, ownership, cleanup policy |

IDs stable within a workspace. Never use EF entities for runtime objects. Persist configuration DTOs separate from live references. Value snapshots use immutable dictionaries or cloned JsonElements; no disposed JsonDocument references. Money in sample profiles is fictitious; use decimal or integer minor units rather than floating point.

## Lifecycle
```mermaid
stateDiagram-v2
 [*] --> Created
 Created --> Validating
 Validating --> Starting
 Validating --> Faulted: invalid profile
 Starting --> Running: readiness barrier
 Starting --> Faulted: rollback
 Running --> Stopping
 Running --> Faulted: fatal error
 Faulted --> Stopping
 Stopping --> Stopped
 Stopped --> Disposed
```
Workspace startup validates all definitions before allocating runtime resources. By default, the session starts all enabled simulators transactionally; a caller may create the session with a selected subset active. Every enabled simulator has a stable session handle and serialized lifecycle transition. Starting one simulator recreates its adapters from the immutable validated definition/profile, validates behavior, acquires endpoint leases, initializes behavior, starts its actor and receive loop, and publishes readiness only after that simulator is ready. A failed individual start rolls back only that simulator and leaves its peers running. Stopping one simulator cancels its timers and ingress, closes I/O, waits workers, disposes adapters and leases, and preserves its last state snapshot as stopped. Restart initializes fresh runtime state from the profile. Session stop still releases all active simulators in reverse definition order. Stop/Dispose are idempotent. Reset remains an actor command that resets variables, state, counters, faults and scheduled work using a generation token; history reset is optional.

## Processing pipeline
```mermaid
sequenceDiagram
 participant App as Application
 participant T as Transport
 participant F as Framer
 participant E as Engine actor
 participant P as Protocol
 participant B as Behavior
 participant S as Scheduler/outbox
 App->>T: request bytes or complete HTTP envelope
 T->>F: stream chunks (if stream)
 F->>E: complete owned frame
 E->>P: decode and validate
 E->>B: normalized message and snapshot
 B-->>E: action/response plan
 E->>E: validate plan and commit state
 E->>S: schedule outbound work
 S->>P: encode response using captured data
 S->>T: correlated send
 T-->>App: response
```
Implementation refinement: encode within actor if protocol encoder is stateful; outbox receives immutable encoded payload. Do not call mutable adapter instance concurrently unless it explicitly supports it. Per connection stream parser maintains buffer and framing state; advance consumed bytes only after copying/ownership transfer. Invalid frame: record diagnostic, resync according to framer; guarantee progress on invalid data. On incomplete frame retain bytes up to max bound and timeout; never busy loop. HTTP transport correlates one pending request with exactly one completion; duplicate serial messages may be supported, duplicate HTTP responses rejected by capability validation. HTTP response body size capped. Unmatched behavior determined by profile; default serial no response, default HTTP 404 unless profile override. Fatal exceptions terminate simulator or session according to configured policy; never swallowed.

## Concurrency and scheduling
- Bounded Channel per simulator (single reader); producers use cancellable backpressure. Network overload rejects HTTP with 503 if not queued; serial ingress overflow fails simulator with diagnostic rather than dropping bytes silently.
- Actor processes one logical command/event/reset/control at a time. Rules match snapshot; actions evaluated in order on working copy; response templated from post-action state; validate output before commit. Commit state, publish snapshot and rule-match record before scheduling response. Outbound failure does not undo already simulated simulator state; record outcome. No side effects while preparing plan; callbacks/outbound send after commit.
- Delay is due time, not actor sleep. Scheduler uses TimeProvider, priority queue ordered by due time then monotonic sequence, wakes when earlier timer inserted. Each simulator/connection has ordered outbox; preserve order by default unless explicit reorder fault and compatible transport. Delayed work tagged generation, cancellation removes stale sends. Bound pending timers and event nesting (default depth 16). TriggerEventAsync completes when actor commits, not necessarily when I/O finishes; WaitForSentAsync for actual delivery attempt.
- Concurrent HTTP requests serialize state within simulator; correlation maps request to response independently; request cancellation cleans pending map. No lock across I/O. State reads return snapshots. History has monotonically increasing session sequence, bounded bytes and record count, truncation marker; waits use sequence cursor + subscription registered atomically to prevent missed events.
- TimeProvider inject into session, use provider for timestamps and delays. Seeded RNG per simulator derived via stable hash (not randomized GetHashCode). Fake clock affects simulator only; real driver/network deadlines remain wall-clock. Use monotonic time for durations.
- P12 outbound faults run after the actor's state commit and before the ordered outbox. Fault occurrence and seeded probability state are per simulator and reset with the simulator generation. Delay uses the outbox and TimeProvider rather than blocking the actor; drop, corruption and fragmentation affect the response only. A failed communication does not roll back simulated state.

## Error and diagnostics policy
Codes: CFG_SCHEMA, CFG_PLUGIN_MISSING, CFG_CAPABILITY, PLUGIN_LOAD, PLUGIN_VERSION, PORT_UNAVAILABLE, PORT_LEASE_CONFLICT, TRANSPORT_BIND, FRAME_INVALID, FRAME_LIMIT, PROTOCOL_INVALID, RULE_UNMATCHED, RULE_EVAL, QUEUE_LIMIT, SEND_FAILED, TIMEOUT, SHUTDOWN_TIMEOUT. Include correlation and path where relevant; safe exception details only. A rejected startup returns diagnostics and rolls back; no partially ready session. For runtime protocol errors prefer recoverable diagnostic and configured response; resource corruption or unavailable transport faults simulator.

## P04 implementation
The runtime slice is in `SimuKit.Engine`; see [engine runtime usage and limits](engine-runtime.md). It implements transactional startup, adapter scoping, transport/frame/protocol ingress, one bounded actor and ordered bounded outbox per enabled simulator, immutable snapshots, reset generations, `TimeProvider` delayed sends, metadata-only bounded trace, and deterministic reverse-order cleanup. The profile document can be passed separately to the builder to seed initial state and variables. Rule/event semantics are owned by P05. P12 adds the common bounded outbound fault strategies; it does not add protocol-specific branches.

## Generic communication sessions
`CommunicationSessionCoordinator` in `SimuKit.Engine` supplies a bounded, clock-injected primitive for connection/correlation-scoped ACK/NAK waits, retransmission, connection reset, and cached response replay. Each active Simulator runtime owns one coordinator, limited to 1,024 concurrent exchanges and 1 MiB request buffers by default. `SimulatorInstance.SendWithAcknowledgmentAsync` accepts protocol-encoded bytes, applies the configured framer and queues the transport send. Profiles may list decoded protocol command names as ACK/NAK commands; the receive pipeline routes those outcomes to the oldest pending exchange on the same transport connection. When correlation is available, callers may use the explicit acknowledgment methods for exact matching. Reset and stop complete pending exchanges as reset. General handshake transitions and profile mapping of arbitrary ACK payloads remain unsupported.
