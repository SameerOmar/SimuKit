# 01 — Product requirements

## Vision and scope
SimuKit is an open-source, cross-platform, plugin-based .NET framework for system simulation, protocol emulation, and integration testing. Simulate hardware systems, APIs, external services, and communication endpoints using JSON configurations, extensible plugins, graphical editors, and a powerful testing SDK. Hardware simulation is not electrical certification or a substitute for hardware-in-loop testing.

Personas: application developer testing a kiosk or IoT client; QA engineer reproducing faults; protocol/plugin developer implementing proprietary wire formats; operator manually controlling simulated peripherals in Studio.

## Requirements and acceptance
| ID | Requirement | Acceptance |
|---|---|---|
| FR01 | Load and validate versioned JSON workspace/simulator profiles | Invalid settings produce file + JSON pointer diagnostics before endpoints open |
| FR02 | Default Serial transport | App using standard serial API exchanges binary and ASCII data via real or virtual ports |
| FR03 | Default HTTP transport | App using HttpClient reaches real Kestrel endpoint with configurable status, headers and body |
| FR04 | Generic rules, typed variables and state | A JSON-only profile matches commands, changes state and renders responses |
| FR05 | simulator events | Trigger banknote insertion, scan or other event through public API, with typed validated parameters |
| FR06 | Plugin extensibility | Separate external assembly adds protocol/provider, no engine rebuild |
| FR07 | Virtual serial providers | Explicit or automatic provider selection; owned leases cleaned; external ports preserved |
| FR08 | Test SDK | Load profile, override variables/settings, wait readiness, verify message/rule/state and dispose |
| FR09 | Isolation | Concurrent sessions with same simulator IDs have separate state, endpoints and logs |
| FR10 | Faults | Deterministic delay, drop, corruption and supported disconnects; trace decisions |
| FR11 | Framing | Fragmented/coalesced packets correctly handled; bounds and resynchronization |
| FR12 | Diagnostics | Bounded trace with correlation, rule ID, timestamps and errors; export sanitized reports |
| FR13 | Studio desktop | Workspace, editors, lifecycle, event controls, fault controls and traffic viewer |
| FR14 | Headless | CLI run/validate/scenario commands and meaningful exits |
| FR15 | Remote server | Authenticated session-scoped control and bounded streaming |
| FR16 | Advanced transport | TCP, UDP, WebSocket plugins |
| FR17 | Scenarios | Multi-simulator events, waits, conditions and assertions |
| FR18 | Recording/replay | Sanitized traffic capture and deterministic replay modes |
| FR19 | Plugin schema UI | External plugin settings editable without Studio rebuild for supported schema subset |
| FR20 | Open-source ecosystem | Source, samples, package docs and independent contract-test kit |

MVP P00–P12: FR01–FR12 including serial/HTTP/in-memory, profile-only simulation, independent Windows/Unix providers, SDK and basic faults. Later P13–P21: advanced network, scenario engine, recording, CLI/server, WPF, stable release. No custom kernel driver, electrical bus emulation, arbitrary native SDK interception, cloud marketplace, or AI importer in MVP.

## Proposed nonfunctional targets (benchmarks, not measured claims)
- Default 100 simulators/session configurable, 64 concurrent sessions per server subject to quotas; at least 20 isolated HTTP sessions in test benchmark.
- In-memory benchmark target 5,000 simple messages/s on documented reference machine; HTTP local p95 simulator overhead target <20 ms excluding intentional delays; measure rather than assume.
- Default inbound queue 256 items/simulator, max frame 64 KiB, HTTP request/response 1 MiB, trace 10,000 records/session and 16 MiB byte budget; enforce whichever bound comes first. Global resource budgets mandatory for server.
- Startup readiness only after endpoints bound and receive loops active. Shutdown target 5 s then cancel/close with explicit diagnostics; never delete another session's endpoints.
- Deterministic replay of engine timing and seeded random faults; OS timings not virtualized by fake clock.
- Accessibility: keyboard navigation, screen reader names, scalable fonts and high contrast; no color-only states.

## Example user journeys
1. Developer writes cash-acceptor JSON, starts SDK, obtains COM client endpoint, runs existing driver, triggers cash event, verifies command and total, disposes lease.
2. QA loads payment terminal JSON, flips approval variable or enables timeout fault, runs HTTP integration test, exports trace on failure.
3. Contributor implements protocol in separate repo against SDK, passes contract tests, loads manifest DLL in unchanged host and configures simulator.
4. Operator opens same workspace in Studio, edits plugin settings using schema form, starts simulators, triggers events and watches communication without writing code.
