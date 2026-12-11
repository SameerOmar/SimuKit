# Implementation status

## P00 — Foundation

**Status:** Implemented and locally validated on Windows with .NET SDK 10.0.404. This repository did not contain Git metadata, so there is no commit identifier to report.

### Delivered

- P00 solution and project shells: portable `SimuKit.Engine`, Windows-only `SimuKit.Studio`, and `SimuKit.ArchitectureTests`.
- SDK pin (`global.json`), shared nullable/analyzer/documentation/deterministic build settings, central package versions, and `.editorconfig`.
- Full solution plus `SimuKit.Headless.slnf`, excluding the WPF Studio project.
- GitHub Actions workflow for Ubuntu/macOS headless validation and full Windows solution validation.
- Architecture tests asserting the engine's portable target and lack of project/plugin references, Studio's WPF isolation, and Studio exclusion from the headless filter.
- `LICENSE` records the proposed MIT choice only; it is not a grant of license pending maintainer/legal review.

### Architectural decisions

- At the P00 gate, the engine was a portable `net10.0` shell with no contracts, runtime behavior, WPF, package dependencies or concrete plugins. P01 has since connected it to the canonical contracts assembly.
- Studio is isolated in its own `net10.0-windows` WPF project. The headless filter contains only the engine and architecture tests.
- Test dependencies are limited to centrally versioned xUnit and the .NET test SDK. No runtime package dependencies were added.
- CI runs ordinary build/test jobs on unprivileged hosted runners. Hardware/provider tests do not exist in P00 and no privileged runners are configured.

### Validation evidence

All commands below were run from the repository root using SDK 10.0.404 on Windows 10. The initial architecture test run exposed that the engine target is inherited from `Directory.Build.props`; the test was corrected to assert that shared setting. The final runs succeeded.

| Command | Result |
|---|---|
| `dotnet restore SimuKit.sln` | Passed; Engine, Studio and ArchitectureTests restored. |
| `dotnet build SimuKit.sln -c Release --no-restore` | Passed; 0 warnings, 0 errors. Includes Windows-targeted WPF project build. |
| `dotnet test SimuKit.sln -c Release --no-build` | Passed; 3 passed, 0 failed, 0 skipped. |
| `dotnet restore SimuKit.Headless.slnf` | Passed; all projects up to date. |
| `dotnet build SimuKit.Headless.slnf -c Release --no-restore` | Passed; 0 warnings, 0 errors. |
| `dotnet test SimuKit.Headless.slnf -c Release --no-build` | Passed; 3 passed, 0 failed, 0 skipped. |

### Limitations and remaining issues

- GitHub Actions workflow syntax and hosted runner results have not been exercised by a remote CI run. The workflow pins setup-dotnet and actions to major tags (`@v4`); dependency/action update policy remains future maintenance work.
- The Studio project is only a WPF build shell; no UI is implemented in P00.
- At the P00 gate, product contracts, plugins, configuration loading, profile/schema validation, engine behavior and runtime integration were not implemented; P01 has since delivered the contract assembly, while the remaining items belong to later phases.
- The proposed MIT license, project/package naming, trademark clearance, and license inventory remain unresolved as documented in `docs/10-security-release.md`.
- Serial/virtual-port drivers, operating-system endpoint behavior, and hardware tests were not applicable and were not simulated.
- At the P00 gate, dependency checks covered only initial project shells; P01 expanded them to cover Abstractions, Engine and the external consumer.

### P00 acceptance

- [x] .NET 10 SDK pinned and project defaults centralized.
- [x] Full and cross-platform headless solutions established.
- [x] CI matrix configuration added.
- [x] WPF kept in the Windows Studio project and excluded from headless projects.
- [x] Architecture tests pass.
- [x] Implementation decisions and actual command results recorded.
- [ ] Remote CI execution and legal/name review remain outstanding; neither is claimed as completed.

P00 gate completed. P01 proceeded only after a separate request.

## P01 — Domain and public contracts

**Status:** Implemented and locally validated on Windows with .NET SDK 10.0.404.

### Prerequisite and P00 gate review

- P00's full and headless builds passed with zero warnings/errors, and all three P00 architecture tests passed on the prior phase run.
- SDK pin, central package versions, nullable/analyzer settings, full/headless solutions and Windows-only WPF separation remain present.
- The outstanding remote CI run, license/name clearance and absent hardware validation were P00 limitations, not prerequisites to P01. No P00 production runtime behavior existed to preserve.

### Delivered

- `src/Core/SimuKit.Abstractions`: canonical BCL-only `net10.0` assembly for immutable shared model snapshots, typed diagnostics, plugin/extension metadata, registry/factory/resolver contracts, transport/framing/protocol/behavior adapters, and virtual serial provider/lease contracts.
- Engine now references only the canonical Abstractions project; Abstractions has no project or package references.
- `tests/ContractConsumer`: separately compiled protocol extension registers and implements contracts while referencing only Abstractions.
- `tests/Unit/SimuKit.Abstractions.Tests`: ownership and model behavior tests. Architecture tests now enforce the contracts and consumer dependency boundaries.
- `docs/public-api/P01.md`: public API surface and compatibility baseline. Package remains prerelease 0.1.0-alpha.
- `codex/README.md` now reflects that the contracts are buildable while runtime implementation remains pending.
- Headless and full solutions include the new assembly and applicable tests.

### Architectural decisions

- Used the single canonical `SimuKit.Abstractions` assembly prescribed by `docs/02-architecture.md`; did not introduce a second Domain or SDK copy. The engine depends on that assembly, while the compile-only external consumer proves independent implementations use the same identities.
- IDs and capability names remain extensible strings; capability sets use ordinal names, and the core contracts add no transport/protocol-specific branching.
- `PluginSelection` and `DeviceSnapshot` clone JSON values; `TransportEnvelope` copies payload bytes. Runtime contracts use immutable collection types for shared snapshots.
- No architecture change requiring an ADR was made. API details refine the signature sketches from `docs/04-plugin-sdk.md` and are listed in the P01 public API baseline.

### Validation evidence

Commands ran from repository root on Windows with SDK 10.0.404. The first compile attempt found a missing diagnostics namespace import and nullable project-reference assertions; both were corrected before the recorded successful runs.

| Command | Result |
|---|---|
| `dotnet restore SimuKit.sln` | Passed; new contracts, engine, unit tests, and consumer restored. |
| `dotnet build SimuKit.sln -c Release --no-restore` | Passed; 0 warnings, 0 errors. Includes WPF shell build. |
| `dotnet test SimuKit.sln -c Release --no-build` | Passed; 9 passed, 0 failed, 0 skipped (5 architecture, 4 contract model tests). |
| `dotnet restore SimuKit.Headless.slnf` | Passed; all projects up to date. |
| `dotnet build SimuKit.Headless.slnf -c Release --no-restore` | Passed; 0 warnings, 0 errors. Builds the independent consumer. |
| `dotnet test SimuKit.Headless.slnf -c Release --no-build` | Passed; 9 passed, 0 failed, 0 skipped. |

### Limitations and remaining issues

- The external consumer is compiled against the project reference to prove interface compatibility; a packed NuGet consumer and separate-process plugin load are later-phase/release checks and were not performed.
- The API baseline is a reviewed inventory document plus compile-time consumer, not yet analyzer-enforced or generated from binary API compatibility tooling.
- At the P01 gate, registry implementation, manifest loading, configuration validation, runtime adapters, session API, and provider implementation remained for later phases; P02 has since implemented the plugin registry/loader only.
- No hardware/serial tests apply to this contracts-only phase. No tests were skipped.
- Remote CI, license/name clearance and the P00 release limitations remain open.

### P01 acceptance

- [x] Immutable shared models and typed diagnostics added.
- [x] Plugin and extension descriptors, extensible capabilities, factory and adapter contracts added.
- [x] Async virtual serial lease/provider contracts added.
- [x] Public API baseline documented.
- [x] External contract consumer compiles against Abstractions only.
- [x] No concrete plugin or WPF dependency in Abstractions, Engine, or consumer.
- [x] Full/headless build and test commands pass; results recorded.

P01 is complete. Stop here; do not begin P02 until separately requested.

## P02 — Plugin host

**Status:** Implemented and locally validated on Windows with .NET SDK 10.0.404.

### Prerequisite and P01 gate review

- P01's prior full/headless build and test evidence was present: the external contract consumer compiled, the API baseline was documented, and architecture tests enforced that Engine references only Abstractions.
- P02 preserved `SimuKit.Abstractions` public contracts. `SimuKit.PluginHost` references only Abstractions and the BCL; no concrete runtime/plugin dependency was added to Engine.

### Delivered

- Added `src/Core/SimuKit.PluginHost` with a frozen `PluginCatalog`, explicit static plugin registration, per-call extension factory creation, descriptor discovery, and typed `PluginHostException` diagnostics.
- Added transactional staging: a plugin's extension entries are committed only after its `Register` callback succeeds; duplicate plugin IDs and duplicate `(contract type, extension ID)` keys are rejected.
- Added opt-in manifest discovery at an explicitly trusted directory and its immediate children. Dynamic loading defaults off and requires both an allowlisted plugin ID and an exact allowlisted directory.
- Added contract range and platform checks before entry assembly loading, manifest/runtime descriptor matching, bounded/duplicate-key manifest parsing, relative entry path containment, and reparse-point checks.
- Added collectible `AssemblyLoadContext` and `AssemblyDependencyResolver` handling. The canonical `SimuKit.Abstractions` assembly is always shared from the default context. Private managed/native dependencies must resolve within the plugin directory; missing dependencies produce a typed diagnostic.
- Added a separately compiled host fixture plugin with a private dependency and real dynamic-load integration tests. The test verifies shared interface identity and the Engine assembly hash remains unchanged after loading.
- Added plugin host package README, [usage and trust documentation](/D:/MyProjects/SimuKit/docs/plugin-host.md), and [P02 public API baseline](/D:/MyProjects/SimuKit/docs/public-api/P02.md). Updated repository README and full/headless solution membership.

### Architectural decisions

- Implemented the plugin host as its own framework-independent project following the dependency graph in `docs/02-architecture.md`; it depends only on the canonical contracts and does not depend on Engine or concrete plugins.
- Kept all P01 public interfaces unchanged. P02 introduces host-side implementations and options; no profile schema change was needed because the existing plugin manifest schema already describes the fields used by this loader.
- Static plugins are executable because the composition root supplies the instance explicitly. Dynamic disk loading requires explicit host opt-in, ID allowlisting, and trusted directory allowlisting. `AssemblyLoadContext` is used for dependency identity/isolation and unload requests only; it is not a security boundary.
- Registration staging guarantees registry atomicity, not rollback of arbitrary side effects performed by trusted plugin code. The catalog does not own instances returned by factories. Disposing the catalog requests collectible context unload; outstanding plugin type/instance references can delay unload.
- Discovery is intentionally limited to `plugin.json` at the configured root and one directory level. Numeric `System.Version` ranges follow the already-published P01 contract and do not parse SemVer prerelease labels.
- No architecture change required an ADR. These choices implement the existing documented registry/loading design.

### Validation evidence

Commands ran from repository root on Windows with SDK 10.0.404. Final full and headless runs completed successfully. One earlier Windows test attempt found that loaded plugin files could not be removed while the test retained plugin type references; test scope was revised to release references and collect the unloadable context before cleanup.

| Command | Result |
|---|---|
| `dotnet restore SimuKit.sln` | Passed; all 10 solution projects restored or were up to date. |
| `dotnet build SimuKit.sln -c Release --no-restore` | Passed; 0 warnings, 0 errors. Includes the Windows-targeted Studio shell. |
| `dotnet test SimuKit.sln -c Release --no-build` | Passed; 22 passed, 0 failed, 0 skipped (6 architecture, 4 Abstractions, 12 PluginHost). |
| `dotnet restore SimuKit.Headless.slnf` | Passed; all headless projects up to date. |
| `dotnet build SimuKit.Headless.slnf -c Release --no-restore` | Passed; 0 warnings, 0 errors. |
| `dotnet test SimuKit.Headless.slnf -c Release --no-build` | Passed; 22 passed, 0 failed, 0 skipped. |

### Limitations and remaining issues

- Plugin manifest parsing covers the loader's identity, version, entry assembly/type, and supported-platform fields. `externalDependencies` is not interpreted as a separate manifest-level package policy; compiled assembly dependencies are resolved from the entry assembly `.deps.json` and plugin directory.
- The test fixture proves a separate assembly can register and resolve with stable contract identity and unchanged Engine binary. It is not a packed NuGet consumer, published host, or production plugin package test.
- Dynamic plugins execute in-process with host permissions. The allowlist is an explicit trust decision, not a sandbox or code-signing verification. No signature verification, process isolation, hot reload, or adversarial plugin safety is claimed.
- Collectible load contexts can remain alive while returned extension instances, delegates, or types are referenced. The host requests unload but cannot guarantee immediate collection.
- Registry registration is transactional; arbitrary plugin initialization side effects cannot be rolled back. No concrete product plugin was implemented in P02.
- CI was not run remotely. License/name clearance and hardware support remain open. No hardware tests applied or were skipped.

### P02 acceptance

- [x] Frozen registry and explicit static registration implemented.
- [x] Per-resolution factory creation and extension descriptors implemented.
- [x] Manifest discovery, dependency resolution, compatibility checks, trust allowlist, and staged registration implemented.
- [x] Separate DLL integration test loads/registers against unchanged Engine binary.
- [x] Duplicate, missing dependency, and shared contract identity tests pass.
- [x] Full/headless builds and tests pass; actual results recorded.

P02 is complete. P03 proceeded only after a separate request.

## P03 — JSON configuration

**Status:** Implemented and locally validated on Windows with .NET SDK 10.0.404.

### Prerequisite and P02 gate review

- P02's prior full/headless builds passed with zero warnings/errors; its 22 tests passed, including separate-DLL plugin registration, duplicate handling, dependency resolution, and contract identity.
- The canonical contracts and public API remain unchanged. Configuration depends on Abstractions, not Engine, Studio, or concrete plugin implementations. P02's trusted plugin-loading policy remains independent; P03 manifest validation never loads an assembly.

### Delivered

- Added framework-independent `SimuKit.Configuration` with bounded asynchronous JSON reads; duplicate property detection; embedded Draft 2020-12 validation for workspace, device, and plugin manifest schemas; schema version and semantic checks; immutable JSON snapshots; and typed diagnostics.
- Added workspace/device profile loading, explicit deep object overlays (arrays replace, `null` is a value), profile enabled overrides, state/reference and ID checks, optional resolver-based plugin availability/platform/capability checks, and host-supplied plugin settings schemas.
- Added workspace/trusted-root path containment, traversal and reparse-point rejection, plus plugin manifest version and entry-assembly containment checks. Manifest validation treats entry assemblies as data and does not load or execute them.
- Aligned plugin selector and manifest schema IDs with P02's canonical lowercase ID rule. Added [ADR-012](adr/ADR-012-configuration-validation-boundary.md), [the loader guide](configuration-loader.md), and updated the configuration architecture and repository README.
- Added six configuration acceptance tests and extended architecture dependency checks. Added the new project and tests to full and headless solutions.

### Architectural decisions

- Configuration schema evaluation is isolated from the BCL-only contracts assembly. The schema validator uses embedded schemas and a local schema registry; it does not perform implicit network fetching.
- A host may provide its frozen resolver and approved local plugin settings schemas. If no resolver is supplied, plugin availability and plugin-owned settings validation are deferred to composition/startup. Configuration loading never creates plugins.
- Common plugin IDs are lowercase in schemas to match the existing P02 host validator. No public contract changed. Detailed rationale and consequences are in ADR-012.
- The loader returns immutable typed selections and retains cloned JSON documents for later phases; it does not interpret later-phase runtime behavior or allocate runtime resources.

### Validation evidence

Commands ran from repository root on Windows with SDK 10.0.404. A first schema-validator compile/test iteration exposed an API location type mismatch and schema registry URI collision; both were corrected before the final runs. The final test runs include shipped profile fixture validation, syntax/duplicate/reference/traversal rejection, override immutability, plugin settings schema rejection, manifest metadata validation, and all previous phase tests.

| Command | Result |
|---|---|
| `dotnet restore SimuKit.sln` | Passed; all 12 solution projects restored or were up to date. |
| `dotnet build SimuKit.sln -c Release --no-restore` | Passed; 0 warnings, 0 errors. Includes Windows-targeted Studio build. |
| `dotnet test SimuKit.sln -c Release --no-build` | Passed; 29 passed, 0 failed, 0 skipped (7 architecture, 4 Abstractions, 12 PluginHost, 6 Configuration). |
| `dotnet restore SimuKit.Headless.slnf` | Passed; all headless projects restored or were up to date. |
| `dotnet build SimuKit.Headless.slnf -c Release --no-restore` | Passed; 0 warnings, 0 errors; Studio excluded. |
| `dotnet test SimuKit.Headless.slnf -c Release --no-build` | Passed; 29 passed, 0 failed, 0 skipped. |

### Limitations and remaining issues

- Plugin settings schemas are accepted as trusted local JSON input from the host; there is no automatic schema discovery or remote resolution. Hosts must supply them when plugin-owned settings checks are required.
- Without an `IExtensionResolver`, plugin existence/platform/capability checks are deferred. A host must complete those checks before startup.
- Generic profile fields owned by later phases are preserved as JSON but their execution semantics are not implemented here. This phase does not start a session or allocate transports.
- Manifest validation checks metadata and entry-path containment only. It does not duplicate P02 trust authorization, load plugins, or prove an assembly is a valid plugin; callers must use P02 host policy before loading.
- Tests ran on Windows only. Headless project/test filtering passed on Windows; Linux/macOS runtime validation and remote GitHub Actions execution remain outstanding. No hardware tests applied and no tests were skipped.
- License/name clearance and P00 release issues remain open.

### P03 acceptance

- [x] Versioned workspace, device profile, and plugin manifest loader implemented.
- [x] Shipped workspace and device profile fixtures structurally and semantically validate.
- [x] Malformed JSON, duplicate keys, missing profile references, and path traversal are rejected before startup/resource allocation.
- [x] Plugin settings schema validation, immutable override merge, bounded diagnostics, and path containment are covered by implementation/tests.
- [x] Full/headless builds and tests pass with actual results recorded.

P03 is complete. P04 proceeded only after a separate request.

## P04 — Simulation engine

**Status:** Implemented and locally validated on Windows with .NET SDK 10.0.404.

### Prerequisite and P03 gate review

- P03's recorded full/headless gates passed with 29 tests each, including shipped workspace/device fixture validation, malformed JSON and duplicate-key rejection, invalid reference/traversal rejection, plugin settings schema checks, and immutable overrides.
- Engine continues to reference only `SimuKit.Abstractions`; it does not reference WPF, Configuration, PluginHost, or a concrete plugin. The caller composes the configuration loader and plugin resolver with the Engine.
- P01 public contracts and P03 schemas were preserved. No Abstractions contract change was needed for this runtime slice.

### Delivered

- Added a single-use `SimulationBuilder`, ready `SimulationSession`, session-scoped `SimulationDevice` handles, lifecycle values, typed engine exceptions, and `SimulationEngineOptions` with validated finite device, queue, frame, aggregate stream buffer, connection and trace bounds plus injected `TimeProvider`.
- Added transactional session startup: validates duplicate IDs before allocating adapters; creates per-device transport/framing/protocol/behavior instances; starts all transports, initializes all behaviors, starts actor/outbox workers and receive loops, and only then returns a ready session. Startup failure/cancellation rolls back in reverse acquisition order.
- Added bounded single-reader device mailboxes, per-device receive tasks, bounded per-connection stream frame accumulation/validation, protocol decoding, serialized behavior event/message calls, immutable snapshot commits, reset state generations, ordered bounded outboxes, delayed sends retaining correlation, and a bounded metadata-only trace/diagnostic buffer.
- Added deterministic session/device stop and disposal. Cleanup cancels ingress, stops transports, observes workers, disposes behavior then transport adapters, and continues to other devices if cleanup reports failures.
- Added six engine unit tests and thirteen fake-adapter integration tests covering resource bounds, readiness, actor serialization and command cancellation, reset generation, per-device and parallel-session state isolation, fragment framing, commit-before-send ordering, rollback, startup cancellation, bounded trace, unexpected transport completion, and reverse-order deterministic disposal.
- Added [engine runtime guidance](engine-runtime.md), documented the P04 implementation boundary in [the engine architecture](03-engine.md), updated the README, and included new tests in full/headless solutions.

### Architectural decisions

- Kept orchestration in the existing portable Engine and left contracts, Configuration, and PluginHost independent. `SimulationBuilder` consumes the canonical `SimulationDefinition`, resolver, and optional cloned full device-profile documents for state/variables not represented in common contracts.
- Mailbox actor owns behavior state changes; transport receive and outbound send I/O run on separate workers. State snapshots commit before responses enter the outbox. No engine lock is held during adapter calls.
- Each device owns isolated adapter instances, queues, cancellation lifetime, reset generation, and immutable snapshot. Session history uses a bounded metadata-only ring to avoid retaining payloads or secret configuration values.
- No architecture change required an ADR. P04 adds Engine APIs without changing public Abstractions contracts or schemas.

### Validation evidence

Commands ran from repository root on Windows with SDK 10.0.404. Final full and headless builds completed with zero warnings and errors. The headless filter excludes Studio; both test suites report the same framework-independent test set.

| Command | Result |
|---|---|
| `dotnet restore SimuKit.sln` | Passed; all 14 solution projects restored or were up to date. |
| `dotnet build SimuKit.sln -c Release --no-restore` | Passed; 0 warnings, 0 errors. Includes Windows-targeted Studio build. |
| `dotnet test SimuKit.sln -c Release --no-build` | Passed; 48 passed, 0 failed, 0 skipped (7 architecture, 4 Abstractions, 12 PluginHost, 6 Configuration, 6 Engine unit, 13 Engine integration). |
| `dotnet restore SimuKit.Headless.slnf` | Passed; all headless projects restored or were up to date. |
| `dotnet build SimuKit.Headless.slnf -c Release --no-restore` | Passed; 0 warnings, 0 errors; Studio excluded. |
| `dotnet test SimuKit.Headless.slnf -c Release --no-build` | Passed; 48 passed, 0 failed, 0 skipped. |

### Limitations and remaining issues

- P04 does not implement the generic behavior interpreter, rules, variable type validation, profile event declarations, scheduled events/faults, response templates, or semantic validation of `DeviceActionPlan`; these remain later-phase work.
- The caller must pass validated definitions and, when needed, cloned full profile documents to the engine builder. Engine does not directly depend on Configuration or supply a one-call workspace-to-session composition API.
- Only fake adapters were exercised. No concrete transport, real Kestrel endpoint, serial provider, OS-level port, hardware, Linux/macOS runtime, or remote CI run was applicable or executed. No tests were skipped.
- Reset suppresses queued delayed sends by generation. A send already in its transport call cannot be withdrawn. Adapter implementations are trusted in-process code and must honor cancellation; a permanently blocked adapter may delay shutdown.
- An unexpected receive-loop close or exception faults the session; automatic retry, partial device restart, and configurable per-device versus session fault policy are not implemented.
- State and diagnostic history are bounded metadata snapshots; no payload history, wait/subscription API, or history truncation cursor is implemented in P04.
- License/name clearance and earlier-phase release limitations remain open.

### P04 acceptance

- [x] Builder, session/device handles, lifecycle, actor mailbox, framing/protocol ingress, scheduler/outbox, snapshots, bounded trace and cancellation implemented.
- [x] Readiness barrier and startup rollback covered by fake adapters.
- [x] Ordering, reset generation, device/session isolation and deterministic reverse cleanup covered by integration tests.
- [x] Full/headless builds and tests pass; actual results and limitations recorded.

P04 was complete at its prior gate. P05 proceeded only after a separate request.

## P05 — Generic behavior plugin

**Status:** Implemented and locally validated on Windows with .NET SDK 10.0.404.

### Prerequisite and P04 gate review

- P04's recorded gate passed with 48 full/headless tests and clean Release builds. Existing engine tests cover readiness, actor ordering, reset generation, isolation, rollback, bounded trace and cleanup.
- The new plugin project references only `SimuKit.Abstractions`; the Engine still references only Abstractions and has no WPF, Configuration, PluginHost, or concrete plugin dependency.

### Delivered

- Added `SimuKit.Behavior.Generic`, registering `behavior.generic` as a portable behavior adapter.
- Added pre-transport profile semantic validation through optional `IDeviceProfileValidator`; startup rejects invalid states, duplicate events, unsupported actions, unknown variables and invalid event state references before any transport starts.
- Implemented first-match priority/declaration order, hex/ascii and method/path/body matchers, state and variable conditions, typed event parameters with allowed values, increment/set variable/set state/send actions, response templates, default responses, seeded UUID/random, TimeProvider-based UTC, sequence and `hex8`.
- Variable/action evaluation uses a per-command working copy; errors produce no plan and no partial state commit. Response templates render against action results and proposed state. Engine routes response envelopes, preserves request correlation, serializes framing access, and passes delay metadata to the bounded scheduler.
- Added behavior unit tests, engine startup integration coverage, and an architecture check that the plugin references only Abstractions. Tightened action schema shape for supported P05 action types.
- Added [generic behavior guidance](generic-behavior.md), [ADR-013](adr/ADR-013-generic-behavior-preflight-and-egress.md), and updated the public API baseline and configuration semantics.

### Architectural decisions

- Added the optional validator interface rather than exposing full profile JSON in existing adapter contexts or adding Engine dependencies to Configuration/plugin code. This is additive for existing adapters and documented in ADR-013.
- Behavior egress uses protocol-agnostic envelope metadata. Engine interprets framing, correlation, endpoint routing and delay generically; HTTP response metadata is ready for a future HTTP transport. Engine does not inspect plugin IDs or implement HTTP behavior.
- No external package was added. The evaluator is a bounded built-in expression subset; profiles cannot invoke code, reflection, filesystem, process, or network APIs.

### Validation evidence

Commands ran from repository root on Windows with .NET SDK 10.0.404. Full solution build includes the Windows-targeted Studio project. The headless filter excludes Studio. No tests were skipped.

| Command | Result |
|---|---|
| `dotnet restore SimuKit.sln` | Passed; all 17 solution projects restored or were up to date. |
| `dotnet build SimuKit.sln -c Release --no-restore` | Passed; 0 warnings, 0 errors. Includes Studio. |
| `dotnet test SimuKit.sln -c Release --no-build` | Passed; 57 passed, 0 failed, 0 skipped (8 architecture, 4 Abstractions, 12 PluginHost, 6 Configuration, 6 Engine unit, 13 Engine integration, 7 generic behavior unit, 1 generic behavior integration). |
| `dotnet restore SimuKit.Headless.slnf` | Passed; all headless projects restored or were up to date. |
| `dotnet build SimuKit.Headless.slnf -c Release --no-restore` | Passed; 0 warnings, 0 errors; Studio excluded. |
| `dotnet test SimuKit.Headless.slnf -c Release --no-build` | Passed; 57 passed, 0 failed, 0 skipped. |

### Limitations and remaining issues

- The supported expression subset has no arithmetic operators, nested expressions, array-index JSONPath, regular expressions, wildcards, request fields/headers, rule occurrence counters, or CRC functions. Unsupported action forms, including schedule/callback/fault actions, are not active in P05.
- HTTP-shaped response bodies/status/headers are carried as metadata for a future transport; P05 includes no concrete HTTP server or client path. No concrete serial/transport plugin is present.
- P05 integration uses fake adapters to verify preflight ordering. No hardware, real Kestrel, serial driver, Linux/macOS runner, or remote GitHub Actions execution was run; no tests were skipped.
- Plugin code remains trusted in-process code. The expression evaluator is restricted but is not a security boundary for executable plugins.
- Earlier license/name, driver compatibility, and remote CI release items remain open.

### P05 acceptance

- [x] First-match rule ordering, state/variable constraints, and typed event parameters implemented and tested.
- [x] Type errors and failed action plans do not partially update state.
- [x] Deterministic seeded UUID behavior and unmatched/default response behavior tested.
- [x] Engine preflight rejects invalid profiles before transport startup.
- [x] Generic behavior dependency boundary validated by architecture test.
- [x] Full/headless restore, Release build and test gates pass with actual results recorded.

P05 was complete at its prior gate. P06 proceeded only after a separate request.

## P06 — In-memory and reference plugins

**Status:** Implemented and locally validated on Windows with .NET SDK 10.0.404.

### Prerequisite and P05 gate review

- P05's recorded full/headless gate passed with 57 tests, no failures/skips, and clean Release builds. Its acceptance covers first-match rules, typed events, type/atomicity errors, deterministic UUID, unmatched response, startup preflight, and the portable plugin dependency check.
- P06 adds three concrete portable plugin/composition projects. Engine and Abstractions remain free of references to these plugins; only the composition package joins them.

### Delivered

- Added `SimuKit.Transport.InMemory`: two bounded channel directions, explicit client hub, unique `memory://` endpoints, per-envelope payload bounds, cancellable backpressure, split chunk writes, and deterministic endpoint cleanup.
- Added `SimuKit.Reference`: binary Base64/raw-byte and strict ASCII codecs plus pass-through, fixed-length, and incremental delimiter framers with bounded sizes and framing validation.
- Added `SimuKit.Defaults` as an initial static-only composition package registering P05 generic behavior with the memory transport and reference protocol/framing adapters.
- Added local settings schemas for the memory and fixed/delimiter framing extensions. Descriptors use matching URN schema identifiers; there is no network schema lookup.
- Added four adapter unit tests, an end-to-end shipped cash profile integration test, and architecture checks for portable plugin and composition boundaries. The cash profile test explicitly overrides transport selection to memory, exercises split/coalesced frames and a fake-clock event, and runs two concurrent sessions with isolated state.
- Added [reference plugin guidance](reference-plugins.md), updated transport/configuration guidance and solution membership.

### Architectural decisions

- No public Abstractions contract changed. The in-memory client API belongs to the transport plugin assembly; the default composition package references concrete plugins, while Engine stays plugin-agnostic.
- The memory endpoint uses a unique runtime address, rather than a process-global device ID, so identical device IDs in concurrent sessions do not collide. Client APIs connect to the endpoint returned by the session.
- `transport.memory` is an explicit definition override. It does not install drivers or impersonate OS serial endpoints. The local plugin schemas use URNs and are supplied by a host to the existing local schema registry when desired.
- The reference codecs normalize bytes and ASCII only; they do not implement vendor protocols. The generic behavior plugin continues to own matchers and response templates.

### Validation evidence

Commands ran from the repository root on Windows with .NET SDK 10.0.404. Full solution build includes the Windows-targeted Studio project; the headless solution filter excludes Studio. No tests were skipped.

| Command | Result |
|---|---|
| `dotnet restore SimuKit.sln` | Passed; all 22 solution projects restored or were up to date. |
| `dotnet build SimuKit.sln -c Release --no-restore` | Passed; 0 warnings, 0 errors. Includes Studio. |
| `dotnet test SimuKit.sln -c Release --no-build` | Passed; 64 passed, 0 failed, 0 skipped (10 architecture, 4 Abstractions, 12 PluginHost, 6 Configuration, 6 Engine unit, 13 Engine integration, 7 behavior unit, 1 behavior integration, 4 reference plugin unit, 1 in-memory integration). |
| `dotnet restore SimuKit.Headless.slnf` | Passed; all headless projects restored or were up to date. |
| `dotnet build SimuKit.Headless.slnf -c Release --no-restore` | Passed; 0 warnings, 0 errors; Studio excluded. |
| `dotnet test SimuKit.Headless.slnf -c Release --no-build` | Passed; 64 passed, 0 failed, 0 skipped. |

### Limitations and remaining issues

- Memory transport is in-process only, has one client per endpoint at a time, and does not satisfy serial/OS-level transport tests.
- Delimiter framing has no escaping/quoting. Fixed framing accepts a fixed positive length. Pass-through treats each transport envelope as a complete frame. Time-gap, length-prefix, checksums, and packet-field codecs remain later work.
- Binary normalized payload uses Base64 JSON strings. ASCII is strict seven-bit. These reference codecs are generic building blocks, not vendor protocol emulation.
- Only Windows/.NET 10 was executed. No real serial driver, Kestrel, Linux/macOS runner, or remote CI was tested; none applies to the in-memory P06 acceptance. No tests were skipped.
- Existing expression, generic action, and remote CI/license limitations from earlier phases remain open.

### P06 acceptance

- [x] Bounded duplex in-memory transport and explicit endpoint client implemented.
- [x] Binary/ASCII codecs and delimiter/fixed/pass-through framing implemented and unit tested.
- [x] Default static composition package registers the initial plugin set.
- [x] Shipped cash profile runs through the explicit memory override with split/coalesced input and fake-time event behavior.
- [x] Concurrent sessions with matching device IDs retain independent endpoint and state.
- [x] Full/headless restore, Release build, and test gates pass with actual results recorded.

P06 was complete at its prior gate. P07 proceeded only after a separate request.

## P07 — Serial transport

**Status:** Implemented and locally validated on Windows with .NET SDK 10.0.404.

### Prerequisite and P06 gate review

- P06's recorded full/headless gates passed with 64 tests, no failures/skips, and clean Release builds.
- The existing contracts already define `ITransportAdapter`, `IVirtualSerialPortProvider`, and owned `IVirtualSerialPortLease`; P07 added no public contract changes and no provider implementation.
- Architecture tests confirm the serial project references only Abstractions and `System.IO.Ports`, and has no concrete provider reference. Engine remains free of transport, WPF, and provider dependencies.

### Delivered

- Added `SimuKit.Transport.Serial`, registering `transport.serial` for physical or virtual serial operation using the pinned `System.IO.Ports` 10.0.15 package.
- Implemented bounded binary reads and outbound writes, single-reader serialized writes, configurable serial line settings, millisecond timeout handling, cancellation, and close/dispose cleanup. Receive buffers are copied into immutable transport envelopes.
- Virtual mode resolves explicit or `auto` providers through the existing extension resolver, checks availability and required capabilities, acquires an OS-endpoint lease, opens the simulator-facing port, and publishes the client-facing endpoint with provider/lease metadata. No provider is available in default composition yet; there is no in-memory fallback.
- Added the serial settings schema and included serial in `SimuKit.Defaults` as a statically registered transport. Physical mode can therefore be selected wherever a supported OS serial port exists.
- Corrected configuration normalization so sibling `transport.virtualPort` selection validated by P03 is copied into the opaque transport settings passed to the serial factory. The immutable profile source snapshot keeps the authored sibling structure. This change is recorded in [ADR-014](adr/ADR-014-serial-transport-settings-normalization.md).
- Added fake-port unit/contract tests for binary integrity and buffer ownership, physical/virtual endpoint selection, provider lease cleanup order, cancellation, timeout defaults, and invalid settings. Added config-schema fixture validation and architecture dependency/schema checks.
- Added an OS-level serial integration test explicitly skipped until P08 supplies a real provider and supported OS-visible loopback configuration.
- Updated [transport architecture guidance](06-transports.md), README phase capability table, solution membership, and headless solution filter.

### Architectural decisions

- The authored virtual provider selection remains at `transport.virtualPort` so provider-aware configuration validation is independent of serial settings validation. Loader normalization copies it into transport plugin settings only in the immutable runtime definition; the original JSON is not modified.
- The serial plugin owns the acquired provider instance, lease, and port handle. It closes/disposes the serial handle before releasing the lease and provider. This preserves the provider contract and avoids adding provider-specific behavior to Engine or Abstractions.
- `System.IO.Ports` is isolated to the serial plugin and pinned centrally to version 10.0.15. Zero timeout maps to the serial API's infinite timeout while adapter-managed timeout cancellation remains active where configured.
- No ADR changed public contracts. ADR-014 records the configuration normalization and ownership decision.

### Validation evidence

Commands ran from the repository root on Windows with .NET SDK 10.0.404. Full solution build includes Windows-targeted Studio; headless build excludes Studio. The serial hardware test is explicitly skipped because a P08 provider/OS-visible loopback environment is not yet implemented.

| Command | Result |
|---|---|
| `dotnet restore SimuKit.sln` | Passed; all 25 solution projects restored or were up to date. |
| `dotnet build SimuKit.sln -c Release --no-restore` | Passed; 0 warnings, 0 errors; includes Studio. |
| `dotnet test SimuKit.sln -c Release --no-build` | Passed; 74 passed, 0 failed, 1 skipped (12 architecture, 4 Abstractions, 12 PluginHost, 7 Configuration, 6 Engine unit, 13 Engine integration, 7 behavior unit, 1 behavior integration, 4 reference plugin unit, 1 in-memory integration, 7 serial unit; 1 serial OS integration skipped). |
| `dotnet restore SimuKit.Headless.slnf` | Passed; all filtered projects restored or were up to date. |
| `dotnet build SimuKit.Headless.slnf -c Release --no-restore` | Passed; 0 warnings, 0 errors; Studio excluded. |
| `dotnet test SimuKit.Headless.slnf -c Release --no-build` | Passed; 74 passed, 0 failed, 1 skipped. |

### Limitations and remaining issues

- No virtual-port provider is included. Virtual mode requires an independently composed provider plugin; the default composition package only registers the serial transport.
- No physical serial hardware or OS-visible virtual pair was exercised. The explicitly skipped OS integration test is the P08 gate; POC integrity, multi-lease, conflict/preservation, cancellation, restart/orphan and supported OS claims remain open.
- SerialPort.Open is synchronous in `System.IO.Ports`; cancellation is checked before and after opening, but cannot interrupt the platform open call while it is blocked.
- Read operations emit each OS read chunk; stream packet boundaries still depend on a selected framing adapter. The adapter applies bounded read buffers and outbound payload limits but does not claim line-level behavior fidelity across all drivers.
- Only Windows/.NET 10 was executed; Linux/macOS runtime behavior and remote GitHub Actions remain unverified. Earlier license/name and release-readiness items remain open.

### P07 acceptance

- [x] Physical and virtual `System.IO.Ports` modes, endpoint metadata, timeout and cancellation behavior, binary ownership, and deterministic cleanup implemented.
- [x] Virtual providers resolve through the provider contract only; serial project has no concrete provider dependency or fallback.
- [x] Fake-port contract tests and serial configuration schema validation pass.
- [x] OS-level serial test is explicitly skipped with the P08 provider/environment reason.
- [x] Full/headless restore, Release build and tests pass; actual outcomes, skips and limitations recorded.

P07 was accepted before P08 work began.

## P08 — Virtual port plugins

### Implementation

- Added the optional `SimuKit.VirtualPort.Providers` plugin package. It registers `virtualport.existing`, `virtualport.serialloom` and `virtualport.socat` providers through the existing `IVirtualSerialPortProvider` contract. The framework-independent contracts and Engine remain free of concrete provider dependencies.
- The Existing provider leases two distinct preconfigured OS-visible endpoint names, rejects deletion requests, reserves endpoints against concurrent in-process leases and never removes endpoints on disposal.
- Added the Windows SerialLoom candidate and Unix socat PTY candidate behind the same provider contract. Process launch uses an absolute executable path and argument lists (no shell), bounded output capture, operation timeout and process-tree cleanup. Provider settings have local schemas and are separate from common virtual-port lease settings.
- Process-backed provider descriptors originally withheld `parallelSessions` pending real endpoint evidence. After the Windows SerialLoom and Ubuntu WSL socat POCs passed, both descriptors were updated to advertise parallel sessions. They remain opt-in and are not included in the default plugin set. The default composition registers only the Existing provider, which does not install or create OS resources.
- Loader normalization copies workspace provider preferences into immutable runtime transport settings; authored profile JSON remains unchanged. Provider selection validates candidate-specific settings and capability/platform constraints before lease allocation.
- Evaluated com0com, SerialLoom and socat. SerialLoom was selected as the Windows candidate because its CLI offers explicit pair creation/deletion; socat remains a Unix candidate. com0com was not implemented because its driver signing and installation model is unsuitable for unattended framework setup. See [ADR-015](adr/ADR-015-virtual-port-provider-isolation-and-POC-policy.md).
- Added provider unit tests, architecture boundary/schema tests, and opt-in OS POC tests for byte integrity in both directions, multiple leases, cancellation cleanup and Existing endpoint preservation. POC tests require explicit environment opt-in and preinstalled OS tools/pairs.

### Validation evidence

Commands ran from the repository root on Windows 11 with .NET SDK 10.0.404. The host exposed `COM1`; no preconfigured pair, `serialloom-cli`, or `socat` executable was available. No driver or external tool was installed.

| Command | Result |
|---|---|
| `dotnet restore SimuKit.sln` | Passed; all projects up to date. |
| `dotnet build SimuKit.sln -c Release --no-restore` | Passed; 0 warnings, 0 errors; includes Windows-targeted Studio. |
| `dotnet test SimuKit.sln -c Release --no-build` | Passed; 85 passed, 0 failed, 4 skipped. Skips: the existing serial hardware test (no operator-provisioned pair); SerialLoom POC (explicit opt-in/tool absent); Existing-pair POC (pair environment variables/endpoints absent); socat POC (Unix-only and executable absent). |
| `dotnet restore SimuKit.Headless.slnf` | Passed; all filtered projects up to date. |
| `dotnet build SimuKit.Headless.slnf -c Release --no-restore` | Passed; 0 warnings, 0 errors; Studio excluded. |
| `dotnet test SimuKit.Headless.slnf -c Release --no-build` | Passed; 85 passed, 0 failed, 4 skipped (same reasons as full solution). |

### Acceptance gate, limitations and remaining issues

- [x] Provider contract implementations, isolated registration, owned/non-owned lease behavior, schemas, diagnostics, unit tests and architecture dependency validation are implemented and pass.
- [x] Real endpoint byte integrity, ten parallel leases, cancellation cleanup, and Existing-provider preservation have been demonstrated by Windows and Linux POCs below.
- [x] SerialLoom and socat report the `parallelSessions` capability after their parallel lease POCs passed. Existing provider continues to make no parallel-session claim.
- Restart/orphan recovery and macOS behavior remain unverified. macOS validation was explicitly excluded by the operator.
- No physical serial hardware was exercised. Third-party providers remain explicit opt-in; they are not installed or launched by default composition. External provider code/processes remain trusted executable code.

P08 implementation and its required real OS POC acceptance gate are complete for Windows SerialLoom, Linux socat, and Windows Existing-provider preservation. No macOS or physical serial support claim is made.

### P08 follow-up — Linux WSL POC

After the Linux POC was requested, Ubuntu WSL 2 was provisioned with `socat` from the Ubuntu repository and the repository-pinned .NET SDK 10.0.404. macOS validation was explicitly excluded by the operator. The test ran against the checked-out workspace mounted at `/mnt/d/MyProjects/SimuKit`.

| Command | Result |
|---|---|
| `SIMUKIT_RUN_SOCAT_POC=1 SIMUKIT_SOCAT_PATH=/usr/bin/socat dotnet test tests/Integration/SimuKit.VirtualPort.PocTests/SimuKit.VirtualPort.PocTests.csproj -c Release --filter FullyQualifiedName~SocatCreatesParallelPtysTransfersBytesAndCleansOwnedLinks` (Ubuntu WSL 2, SDK 10.0.404) | Passed; 1 passed, 0 failed, 0 skipped. Real PTYs transferred all 256 byte values in both directions, ten concurrent leases produced 20 unique endpoints, and cancellation/owned-link cleanup checks passed. |
| Same POC project without a filter, with socat opt-in enabled | Passed; 1 passed, 0 failed, 2 skipped. SerialLoom was skipped because this is not Windows; Existing-pair was skipped because WSL's serial-port enumerator does not expose temporary PTY aliases as configured serial endpoints. |
| Existing-pair POC with a temporary socat PTY pair aliased under `/dev/ttyS98` and `/dev/ttyS99` | Skipped before test execution; `SerialPort.GetPortNames()` did not recognize the aliases. The temporary aliases and socat process were removed by the command cleanup trap. This is not evidence of Existing-provider preservation. |

This establishes the socat provider POC on Linux only. The Windows and Existing-provider evidence follows.

### P08 follow-up — Windows SerialLoom and Existing provider

Installed the official SerialLoom v0.5.0 release on Windows after verifying the GitHub release asset digest (`SHA-256 db061f1060c5f0cc469dd7e6f4749c40093f6fd3153c132f0eade6cf0349d545`). The installation added the virtual USB serial controller and SerialLoom Helper. The app's local automation API was enabled for the same Windows user as the tests; the vendor documents that this API is not network reachable. SerialLoom reported its virtual USB serial driver ready, and `serialloom-cli status` returned success.

| Command | Result |
|---|---|
| `SIMUKIT_RUN_SERIALLOOM_POC=1 SIMUKIT_SERIALLOOM_CLI="C:\\Program Files\\SerialLoom\\serialloom-cli.exe" dotnet test tests/Integration/SimuKit.VirtualPort.PocTests/SimuKit.VirtualPort.PocTests.csproj -c Release --filter FullyQualifiedName~SerialLoomCreatesParallelPairsTransfersBytesAndRollsBackCancellation` | Passed; 1 passed, 0 failed, 0 skipped on Windows 11 / .NET SDK 10.0.404. Transfers all 256 byte values both ways; allocates ten simultaneous pairs; cancellation rollback passes. |
| Existing-provider POC using a separate CLI-created SerialLoom COM3/COM4 pair | Passed; 1 passed, 0 failed, 0 skipped. Both endpoints remained OS-visible after non-owned lease disposal. The pair was then removed using `serialloom-cli delete COM3`. |
| `dotnet restore SimuKit.sln`; `dotnet build SimuKit.sln -c Release --no-restore`; `dotnet test SimuKit.sln -c Release --no-build` (SerialLoom opt-in enabled) | Restore passed; build passed with 0 warnings/errors; tests 116 passed, 0 failed, 3 skipped. Skips: physical serial test remains explicitly skipped pending operator-provisioned physical/serial integration configuration; Existing-pair and socat POCs are platform/environment gated in this full Windows run, but Existing and socat POCs passed in their separate runs above. |
| `dotnet restore SimuKit.Headless.slnf`; `dotnet build SimuKit.Headless.slnf -c Release --no-restore`; `dotnet test SimuKit.Headless.slnf -c Release --no-build` (SerialLoom opt-in enabled) | Restore passed; build passed with 0 warnings/errors; tests 116 passed, 0 failed, 3 skipped (same reasons as full solution). |

The Windows installer added the helper service and an OS-level device driver. SerialLoom's installer is unsigned according to vendor installation docs; this release was verified against its published GitHub SHA-256 digest before launch. The external installation is machine state, not a repository file. Future clean runners need a trusted, explicitly provisioned SerialLoom environment to rerun this POC.

## P09 — HTTP plugins

### Prerequisite review

- P06's recorded acceptance gate passed for the in-memory transport, reference adapters, profile execution and parallel sessions.
- P09 declares P06 as its prerequisite. P08's required OS serial POC remains incomplete, but P08 is not a declared P09 dependency; the open serial support blocker is retained above and no provider support claim is made here.
- Existing transport/protocol contracts carry the correlation, byte payload and metadata needed for this implementation. No public contract or Engine HTTP-specific branch was added.

### Delivered

- Added separate SimuKit.Transport.Http and SimuKit.Protocol.Http plugin projects. The transport uses the .NET 10 ASP.NET Core shared framework (no NuGet dependency) and starts one Kestrel listener per device on an explicit loopback IP, using port zero by default. The published address comes from the running server.
- The HTTP transport has bounded connections, request ingress, pending correlations, callback queue, request/response body sizes and wall-clock request deadlines. It copies raw body bytes into owned envelopes, records a unique correlation ID, preserves method/path/query/header arrays/content type, and correlates exactly one response with each live request. Cancellation, request timeout and shutdown release pending entries; late/duplicate replies are diagnosed. Ingress overload returns 503, oversized bodies return 413, and request deadlines return 504.
- Response status, content type and headers are validated; CR/LF and Kestrel-managed framing headers are rejected. Kestrel owns content length and wire framing. HEAD, 204, 205 and 304 do not write an entity body. HTTP TLS listeners and custom certificates are not implemented.
- protocol.http normalizes JSON request bodies and leaves non-JSON bodies available as strings while retaining the raw bytes. Generic behavior matches method, path segments with route captures, query/header values, media type and the supported JSON body comparisons. Response templates can read route, query and header values.
- Added a generic callback action that emits a symbolic target ID and rendered JSON payload. The transport sends only IDs in callbackAllowlist, on a separate bounded worker, with redirects and proxy use disabled. It permits POST/PUT/PATCH only, uses platform TLS validation, bounds the body, reports outcomes without payload logging, requires an explicit private/loopback opt-in, and accepts IP literal targets only to avoid DNS rebinding.
- Updated the payment profile to the implemented loopback HTTP settings. Added transport/protocol settings schemas, HTTP plugin registration in default composition, unit/integration tests, architecture boundary assertions and ADR-016.
- P09 exposed that the payment profile's lastTransactionId null must be able to receive its first concrete type. Generic behavior now allows null-as-uninitialized assignment, treats true/false as the same JSON boolean type, and enforces type stability after initialization. This behavior refinement and callback action schema change are documented in ADR-016 and covered by tests.

### Validation evidence

Commands ran from the repository root on Windows 11 with .NET SDK 10.0.404. HTTP integration tests used real loopback Kestrel and HttpClient; callback integration used a second real loopback Kestrel listener. No external network target, certificate override, driver, or external tool was used.

| Command | Result |
|---|---|
| dotnet restore SimuKit.sln | Passed; 32 projects restored or up to date. |
| dotnet build SimuKit.sln -c Release --no-restore | Passed; 0 warnings, 0 errors; includes Windows-targeted Studio. |
| dotnet test SimuKit.sln -c Release --no-build | Passed; 99 passed, 0 failed, 4 skipped. The skips are the serial OS test (no operator-provisioned pair), SerialLoom POC (not opted in and CLI absent), Existing-pair POC (pair variables/endpoints absent), and socat POC (requires Unix and installed socat). |
| dotnet restore SimuKit.Headless.slnf | Passed; all filtered projects up to date. |
| dotnet build SimuKit.Headless.slnf -c Release --no-restore | Passed; 0 warnings, 0 errors; Studio excluded. |
| dotnet test SimuKit.Headless.slnf -c Release --no-build | Passed; 99 passed, 0 failed, 4 skipped (same serial environment reasons as full solution). |
| Targeted architecture, generic behavior, HTTP unit and HTTP integration tests | Passed: 15 architecture, 8 behavior unit, 8 HTTP unit, 4 HTTP integration tests; zero failures/skips. |

### Limitations and remaining issues

- The listener is HTTP only. TLS listener certificates, custom client-certificate policy, streaming request/response bodies and duplicate HTTP response semantics are unsupported.
- Callback targets must use IP literal hosts; DNS targets are rejected because P09 does not perform connect-time DNS/IP pinning. Private and loopback targets require explicit transport-setting opt-in. Callback responses are not used by behavior; only outcome/status diagnostics are recorded.
- Generic behavior's supported HTTP JSON matcher is intentionally bounded and is not full JSONPath. Request bodies outside JSON are exposed as strings. The transport has no protocol-specific route table; route templates are evaluated by generic behavior.
- Unmatched behavior returns the configured profile default response (404 in payment-terminal.json). With no response produced, the bounded request deadline returns 504.
- P08's independent OS serial provider POC remains skipped on this runner (see the P08 record). P09 itself used loopback HTTP and completed its local acceptance checks.

### P09 acceptance

- [x] Kestrel binds to loopback with a dynamic port and publishes the actual address.
- [x] Payment profile runs through real HttpClient with status, payment, invalid-payment, and state-event behavior.
- [x] Concurrent request correlation, client cancellation, request/body bounds, response status/headers, and listener cleanup are exercised.
- [x] Route captures, query/header matching, and controlled callback allow/deny policy pass using real local Kestrel endpoints.
- [x] Full and headless restore, Release build, tests, schemas and architecture boundaries pass; results, skips and limitations are recorded below.

P09 is complete. Stop here; do not begin P10 until separately requested.

## P10 — Framing and configurable protocols

### Prerequisite review

- P07's serial transport acceptance record is complete. P09's full and headless HTTP gates passed, including real Kestrel integration tests.
- The P08 OS serial provider POC remains unverified as documented above; P10 depends on P07 and P09, so that independent platform support gate did not block this work.
- Existing adapter contracts remain plugin based. P10 adds optional receive timestamp/chunk fields to the BCL-only `FramingContext`; the original two-argument construction remains valid. ADR-017 records the change and time-gap behavior.

### Delivered

- Registered `framing.length-prefix`, `framing.time-gap`, `framing.escaped-delimiter`, and `protocol.packet` in the existing `SimuKit.Reference` plugin and default composition. No protocol-specific branch was added to the plugin host or behavior engine.
- Length-prefix framing supports 1, 2, or 4 byte fields, configurable offset, byte order, prefix-included length semantics, and bounded frames. Escaped delimiter framing supports start/end/escape bytes and XOR escaping. Invalid/oversized prefixes return progress-making results.
- Time-gap framing uses a transport timestamp when present and falls back to the engine `TimeProvider`. It separates previously buffered bytes from the latest input chunk, and Engine also races pending stream reads against the framer's generic idle timeout so a terminal frame flushes after the configured gap.
- `protocol.packet` supports bounded fixed-offset fields: signed/unsigned 8/16/32-bit values, fixed-width hex, Base64 byte sequences, and strict ASCII. It rejects duplicate names, overlapping/out-of-range fields, unsupported types, invalid byte order, and mismatched packet lengths.
- Checksums include sum8, xor8, CRC-16/MODBUS, CRC-32/ISO-HDLC and a parameterized CRC with width, polynomial, initial value, input/output reflection, xor-out, byte order, and optional coverage range. CRC-16/MODBUS and CRC-32/ISO-HDLC use standard reflected definitions.
- Added four local settings schemas, loader validation tests for packet and length-prefix profiles, deterministic malformed-input fuzz coverage, standard checksum vectors, packet encode/decode/corruption checks, and an in-memory integration test through transport ingress, framing, protocol decode, generic behavior, and response egress.
- ADR-017 records the optional `FramingContext` data and supported P10 profile behavior. Updated transport guidance and README phase status.

### Architectural decisions and limitations

- Time-gap framing uses the default idle-timeout hook on `IFramingAdapter`; Engine races the next receive against the pending frame deadline using its `TimeProvider` and flushes idle frames without requiring another input chunk.
- Packet layouts use fixed offsets and lengths and are bounded to 1 MiB. Variable-length expressions, BCD, bit fields, enum constraints, and protocol-specific command semantics are not implemented. These profiles must use a custom adapter when needed.
- CRC presets are fixed standard definitions; the `crc` option provides generic 8/16/32-bit polynomial parameters. CRC settings are validated to fit width; checksum coverage excludes the checksum bytes themselves.
- Schema documents are local and P03's host-supplied plugin-schema mechanism remains unchanged. Hosts must pass the new schema documents to the configuration loader for structural preflight. The reference adapter performs semantic layout validation during adapter creation, before transport startup.
- P08's unverified OS serial POC remains an independent support limitation. P10 did not run a physical serial endpoint test.

### Validation evidence

Commands ran on Windows 11 with .NET SDK 10.0.404. The focused P10 end-to-end path used the real Engine pipeline with the in-memory transport and deterministic transport timestamps. All P10 tests ran without skips.

| Command | Result |
|---|---|
| `dotnet restore SimuKit.sln` | Passed; all projects restored or up to date. |
| `dotnet build SimuKit.sln -c Release --no-restore` | Passed; 0 warnings, 0 errors; includes Windows-targeted Studio. |
| `dotnet test SimuKit.sln -c Release --no-build` | Passed; 115 passed, 0 failed, 4 skipped. Skips are the existing serial OS test and three P08 provider POC tests (operator endpoints/tools/opt-in unavailable, and socat requires Unix). |
| `dotnet restore SimuKit.Headless.slnf` | Passed; all filtered projects restored or up to date. |
| `dotnet build SimuKit.Headless.slnf -c Release --no-restore` | Passed; 0 warnings, 0 errors; excludes Studio. |
| `dotnet test SimuKit.Headless.slnf -c Release --no-build` | Passed; 115 passed, 0 failed, 4 skipped (same serial environment reasons). |
| Focused reference plugin tests | Passed; 17 passed, 0 failed, 0 skipped, including seeded malformed-frame sequences, encoding boundaries and checksum vectors. |
| Focused configuration loader tests | Passed; 9 passed, 0 failed, 0 skipped, including packet and length-prefix schema fixtures. |
| Focused architecture tests | Passed; 16 passed, 0 failed, 0 skipped. |
| Focused in-memory integration tests | Passed; 2 passed, 0 failed, 0 skipped. |

### P10 acceptance

- [x] Length-prefix, idle-timed and observed time-gap, escaped delimiter framing, configurable packet fields and checksums implemented as plugins.
- [x] Packet protocol and length-prefix framing schemas validate through the local plugin-schema loader path; semantic packet layout checks run before transport startup.
- [x] Standard checksum vectors, malformed-input bounds/progress, packet encode/decode, corruption detection, and end-to-end framed behavior are tested.
- [x] Full and headless restore/build/test gates pass; actual skips, limitations and independent P08 blocker are recorded.

P10 is complete. Stop here; do not begin P11 until separately requested.

## P11 — Testing SDK

**Status:** Implemented. Prerequisites P08, P09 and P10 have recorded acceptance evidence above.

### Delivered

- Added framework-neutral `SimuKit.Testing` host, validated workspace/device loading, immutable test overrides, device handles, async waits, state/variable/rule checks, sequence assertions, truncation detection, trace access and sanitized reports.
- Added separate optional `SimuKit.Testing.Defaults` and `SimuKit.Testing.Xunit` packages. Engine, contracts and base testing package have no WPF or concrete plugin dependency.
- Added real Kestrel HTTP sessions, 20-way independent sessions, one-device profile startup, history truncation and Windows SerialLoom + HTTP same-session integration coverage.
- Corrected xUnit fixture disposal to match xUnit v2's `Task` contract. Set a consistent default prerelease version so project-reference packages can be consumed from a local package feed.
- Added `docs/testing-sdk.md`, P11 API baseline, and architecture tests for testing/composition dependency separation.

### Validation evidence

| Command | Result |
|---|---|
| `dotnet restore SimuKit.sln` | Passed. |
| `dotnet build SimuKit.sln -c Release --no-restore` | Passed; 0 warnings, 0 errors. |
| `dotnet test SimuKit.sln -c Release --no-build` with SerialLoom opt-in | Passed; all test projects except the xUnit support library completed. The initial run incorrectly attempted to execute the support library and reported a missing testhost dependency; `IsTestProject=false` was added and the final P12 full run below confirms the corrected behavior. One physical serial integration test was skipped as operator-provisioned hardware is not configured. Provider POC opt-in tests were skipped in that run but were separately passed as documented in P08. |
| `dotnet pack SimuKit.sln -c Release --no-restore -o D:\Temp\SimuKitP11Packages` | Passed after package versions were aligned; generated local packages for the runtime, composition and testing SDKs. |
| Clean external package consumer `dotnet run --project D:\Temp\SimuKitP11Consumer\Consumer.csproj -c Release` | Passed; restored `SimuKit.Testing.Defaults` and transitive packages from a clean project and started the configured real HTTP endpoint without a project reference or WPF. |
| Serial + HTTP SDK test with SerialLoom v0.5.0 | Passed; 1 passed, 0 failed, 0 skipped (see P08 Windows environment details). |
| Testing SDK integration tests | Passed; 5 passed, 0 failed, including 20 independent HTTP sessions, history truncation and single-device profile startup. |

### Limitations

- The SDK's optional default composition is built-in plugin convenience; third-party plugins remain explicitly trusted and are supplied by the application.
- The package consumer used a local package feed built from this checkout, not a public NuGet feed. No package was published.
- OS physical serial hardware and macOS were not validated. macOS testing was explicitly excluded.

P11 acceptance is complete.

## P12 — Faults and diagnostics

**Status:** Implemented with documented limitations; MVP gates G1–G10 were reviewed using the completed P08–P11 evidence and current test runs below.

### Delivered and decisions

- Added a bounded per-device outbound fault pipeline after behavior state commit. It supports seeded probability, per-rule occurrence, scheduler-based delay, response drop/timeout, byte corruption and ordered fragmentation. Fault counters and seeded selection reset with device reset.
- Unsupported disconnect faults are capability checked and diagnosed; no transport currently advertises or implements disconnect. Fault selection and built-in strategy dispatch are documented in ADR-019; custom fault plugin strategies and receive-side faults remain future work.
- Added sanitized `SimulationRunReport` counts for retained trace kinds, dropped trace records and diagnostic codes. Reports do not include payload bytes.
- Updated device schema for fault trigger rule, occurrence and probability values. Added deterministic integration coverage proving state commit is retained when response bytes are corrupted.

### Validation evidence

Commands ran on Windows 11 with .NET SDK 10.0.404. Windows SerialLoom tests used the explicitly installed SerialLoom v0.5.0 and local automation configuration recorded in P08. The package consumer used a temporary clean project and local packages from this checkout.

| Command | Result |
|---|---|
| `dotnet restore SimuKit.sln` | Passed; all projects restored or up to date. |
| `dotnet build SimuKit.sln -c Release --no-restore -m:1` | Passed; 0 warnings, 0 errors; includes Windows Studio. |
| `SIMUKIT_RUN_SERIALLOOM_POC=1 SIMUKIT_SERIALLOOM_CLI="C:\Program Files\SerialLoom\serialloom-cli.exe" dotnet test SimuKit.sln -c Release --no-build --logger trx --results-directory D:\Temp\SimuKitP12Final4Full` | Passed; 129 passed, 0 failed, 3 skipped. Skips: physical serial integration requires a separately operator-provisioned physical pair; Existing-provider POC requires pair variables; socat POC requires Unix. SerialLoom provider POC and serial+HTTP Testing SDK integration ran and passed. |
| `dotnet restore SimuKit.Headless.slnf` | Passed; all filtered projects restored or up to date. |
| `dotnet build SimuKit.Headless.slnf -c Release --no-restore` | Passed; 0 warnings, 0 errors; Studio excluded. |
| `SIMUKIT_RUN_SERIALLOOM_POC=1 SIMUKIT_SERIALLOOM_CLI="C:\Program Files\SerialLoom\serialloom-cli.exe" dotnet test SimuKit.Headless.slnf -c Release --no-build --logger trx --results-directory D:\Temp\SimuKitP12Final4Headless` | Passed; 129 passed, 0 failed, 3 skipped (same stated environment reasons). |
| Focused in-memory fault tests `dotnet test tests/Integration/SimuKit.InMemory.IntegrationTests/SimuKit.InMemory.IntegrationTests.csproj -c Release --filter FullyQualifiedName~Configured` | Passed; 4 passed, 0 failed, 0 skipped. Confirms state commit before fault, corrupted output bytes, dropped reply, multi-chunk ordered fragmentation, fake-time delay and report/trace visibility. |
| `dotnet pack SimuKit.sln -c Release --no-restore -o D:\Temp\SimuKitP11Packages` | Passed; runtime and testing packages produced. |
| Clean package consumer `dotnet run --project D:\Temp\SimuKitP11Consumer\Consumer.csproj -c Release` | Passed; package-only dependency restore and real configured HTTP endpoint startup without WPF or source project references. |
| WSL Ubuntu socat POC (P08 follow-up) | Passed separately; 1 passed, 0 failed, 0 skipped for real byte integrity, ten parallel leases, cancellation and owned endpoint cleanup. macOS was explicitly excluded by the operator. |

### G1–G10 MVP gate review

| Gate | Evidence and result |
|---|---|
| G1 serial profile/provider | Passed by real SerialLoom SerialPort exchange in the same-session SDK test and the dedicated P08 SerialLoom POC. |
| G2 HTTP JSON endpoint | Passed by real Kestrel/HttpClient payment integration tests. |
| G3 serial + HTTP same session | Passed by `SerialAndHttpEndpointsRunInOneSession` using real COM endpoints and Kestrel in one host. |
| G4 20 parallel HTTP sessions | Passed by the Testing SDK integration test with isolated endpoints/state. |
| G5 isolated serial leases | Passed in the P08 Windows SerialLoom and Ubuntu WSL socat POCs (ten simultaneous pairs/leases each). |
| G6 deterministic timing and state/event behavior | Passed by engine fake-time scheduling/time-gap tests and behavior event/state integration tests. No engine-controlled real sleep was introduced for faults. |
| G7 cancellation/startup cleanup | Passed by engine rollback, HTTP cancellation, SerialLoom cancellation rollback and socat lease cleanup tests. |
| G8 external plugin contract | Passed by separately compiled contract/plugin fixture and plugin host identity/registration tests. |
| G9 target results | Windows full and headless Release validations passed; Linux provider POC passed in WSL. macOS was explicitly excluded. No remote GitHub Actions run is claimed. |
| G10 clean consumer without WPF | Passed by the package-only consumer run above. |

### Limitations and unresolved work

- Faults currently affect outbound behavior responses. Receive-side faults remain unsupported. Third-party fault strategies use the public `IFaultInjectionStrategy` contract and registry resolver; built-ins are registered by `ReferencePlugins`.
- Disconnect is capability checked and diagnosed, but no current transport implements disconnect. A requested unsupported action is never reported as completed.
- The report summarizes only retained bounded trace records; dropped-record count indicates that older event detail is unavailable.
- The shipped cash profile's `status` command contains the configured delimiter byte inside its frame. The P12 fragmentation test uses an unframed test override to exercise multi-chunk delivery; the profile command issue is not changed in this phase.
- Physical serial hardware, macOS provider behavior, and remote hosted CI were not exercised. macOS testing was explicitly excluded by the operator; no physical pair was provisioned.
- Earlier failed attempts were corrected: package packing exposed mixed stable/prerelease defaults; an initial fragmentation test through the sample's delimiter framer hit the status command delimiter conflict and was replaced by an unframed test override; a fault corruption test initially targeted the initialization rule; and the first full suite exposed duplicate match diagnostics. These are not counted as passes; the final successful pack, focused tests and full suites are recorded above.

### P12 acceptance

- [x] Seeded probability and occurrence selection, scheduled delay, drop/timeout, corruption and ordered fragmentation are implemented for bounded outbound envelopes.
- [x] State commits precede fault effects; reset restores the fault sequence and deterministic random seed. Engine timing uses `TimeProvider` scheduling, not sleep.
- [x] Unsupported disconnect is capability checked; trace and sanitized report surfaces expose applied fault kinds and diagnostic codes without response payloads.
- [x] Full/headless Release builds and test suites pass; P08 real endpoint evidence, P11 clean package consumer, G1–G10 evidence, skips and limitations are recorded.

P12 is complete. P13 was requested separately and its implementation record follows.

## P13 — Network transports

**Status:** Implemented and validated on Windows with .NET SDK 10.0.404.

### Delivered

- Added `SimuKit.Transport.Network`, registering `transport.tcp`, `transport.udp`, and `transport.websocket` through the established transport contract. Default composition includes these registrations; profiles still choose transport IDs explicitly.
- TCP binds an explicit loopback address, uses a dynamic port by default, accepts a configured maximum number of clients, emits copied stream chunks tagged with per-connection and correlation IDs, and serializes sends per client. Framing remains the Engine's per-connection responsibility.
- UDP preserves each datagram as one envelope, keeps a bounded peer-token table, and sends replies only to the endpoint captured for that token. Datagrams over configured maximum are dropped with a safe diagnostic.
- WebSocket binds loopback with dynamic port by default, validates path and optional Origin allowlist, assembles fragments into bounded messages, records text/binary metadata, and bounds inbound and outbound message sizes and active connections.
- Added three settings schemas, unit tests for registration and invalid bounds, real loopback TCP/UDP/WebSocket integration tests, and an architecture test checking dependency isolation and stable schema IDs.
- No contracts or core projects changed; no ADR was required.

### Architectural decisions and limitations

- Network listeners accept only explicit IPv4/IPv6 loopback literals. TLS and non-loopback binding are deliberately unsupported in P13.
- UDP has no connection lifecycle. Peer tokens are bounded for one adapter lifetime and are not expired, so new peers are dropped once the configured table is full until the adapter restarts.
- WebSocket clients without an Origin header are accepted for native clients. When Origin is present, it must exactly match one configured HTTP(S) origin; the default empty list denies browser origins.
- TCP stream reads are chunks, not packets. Device framing is isolated by the existing envelope connection ID. Generic behavior response routing is carried by the stable correlation token without changes to Core.

### Validation evidence

Commands ran on Windows 11 with .NET SDK 10.0.404. Network integration used real loopback TCP, UDP and Kestrel WebSocket clients. No external interfaces, drivers or installations were used by P13 tests.

| Command | Result |
|---|---|
| `dotnet restore SimuKit.sln` | Passed; 40 projects restored or up to date. |
| `dotnet build SimuKit.sln -c Release --no-restore` | Passed; 0 warnings, 0 errors; includes the Windows-targeted Studio project. |
| `dotnet test SimuKit.sln -c Release --no-build` | Passed; 140 passed, 0 failed, 5 skipped. The skips are operator-provisioned physical serial pair, Existing provider pair, opt-in SerialLoom POC and same-session serial+HTTP test, and Unix-only socat POC. |
| `dotnet restore SimuKit.Headless.slnf` | Passed; all filtered projects up to date. |
| `dotnet build SimuKit.Headless.slnf -c Release --no-restore` | Passed; 0 warnings, 0 errors; Studio excluded. |
| `dotnet test SimuKit.Headless.slnf -c Release --no-build --logger trx --results-directory D:\Temp\SimuKitP13HeadlessFinal` | Passed; 140 passed, 0 failed, 5 skipped (same environment-dependent serial/provider tests). |
| `dotnet test tests/Unit/SimuKit.Network.Tests/SimuKit.Network.Tests.csproj -c Release` | Passed; 8 passed, 0 failed, 0 skipped. |
| `dotnet test tests/Integration/SimuKit.Network.IntegrationTests/SimuKit.Network.IntegrationTests.csproj -c Release` | Passed; 4 passed, 0 failed, 0 skipped. |
| Architecture boundary test within full/headless suites | Passed; 18 tests, including P13 plugin isolation, schema IDs and no Engine dependency. |

All 5 skipped tests were reported as skipped and not simulated. An early redundant full-solution run with TRX logging was manually interrupted while investigating a long-running WebSocket shutdown with an active client. The WebSocket receive loop was linked to adapter shutdown; the final full and headless standard runs and the complete headless TRX run then passed. The complete headless TRX run recorded 145 total cases (140 passed and 5 skipped).

### P13 acceptance

- [x] TCP, UDP and WebSocket are registered as isolated plugins and included in default composition.
- [x] Real loopback clients exercise concurrent TCP connections, TCP reply routing and disconnect cleanup; UDP datagram preservation and captured-peer reply routing; WebSocket fragmentation, message type, malformed HTTP upgrade rejection and Origin policy.
- [x] Network settings and resource bounds are represented by versioned JSON Schemas and tested; architecture tests enforce the plugin dependency boundary and no Engine network dependency.
- [x] Full/headless Release validation and final result recording.

P13 is complete. Stop here; do not begin P14 until separately requested.

## P14 — Scenario engine

**Status:** Implemented and validated on Windows with .NET SDK 10.0.404. The P12 prerequisite and P13 acceptance evidence were present before P14 work began.

### Delivered

- Added the framework-neutral `SimuKit.Scenarios` feature project, public action registry/action context, immutable versioned definitions, bounded JSON loader, and scenario runner.
- Added `schemas/scenario.schema.json` and a cash/payment example. The loader enforces a one MiB file limit, maximum JSON depth, duplicate-key rejection, JSON Schema validation, workspace containment, and rejection of symlink/reparse traversal.
- Added built-in actions for state/rule waits, event triggering, scenario/device variable control, profile-declared fault enable/disable, delay, state/variable assertions, bounded loops, parallel branches, and conditions. Every action tree is preflighted before execution; scenario documents cannot load assemblies or run scripts.
- Parallel branches use isolated scenario-variable snapshots. Optional `lastWriterWins` merge is deterministic in branch order. A bounded step budget, scenario/step deadlines, cancellation, injected `TimeProvider`, fail-fast branch cancellation, and sanitized step/trace reports are implemented.
- Added additive actor-queued `SimulationDevice` and Testing SDK controls for declared device variables and declared profile faults. Device variables retain their JSON kind, initial null values can be initialized, reset restores initial fault settings, and trace records contain metadata rather than variable values.
- Added unit and integration coverage including real loopback HTTP payment traffic coordinated with a cash device event and parallel wait for the payment rule, cancellation, timeout, variable isolation, schema rejection, and report metadata. Added an architecture dependency/schema fixture test.

### Architectural decisions and limitations

- ADR-020 records the additive actor control APIs, action trust boundary, parallel variable merge semantics, and `TimeProvider` use. Scenarios use the public Testing SDK and do not reference Engine directly, WPF, or concrete plugins.
- Custom actions are in-process trusted code and must be explicitly registered by the host. Scenario JSON stays data-only. Built-in HTTP request authoring is not provided; integrations use registered actions or the existing device APIs.
- Scenario reports are returned in memory and bounded by the configured step budget. Persistence and replay remain outside P14.
- Scenario file loading is workspace-rooted and rejects reparse-point traversal. Callers that already hold a `ScenarioDefinition` may run it directly; callers loading documents should use `ScenarioDocumentLoader` first.

### Validation evidence

Commands ran on Windows with .NET SDK 10.0.404. An initial parallel solution test invocation stalled after an existing network integration test host stopped reporting; that run was interrupted. The affected network integration project passed all four tests when run alone. Full and headless suites then completed serially with `-m:1`.

| Command | Result |
|---|---|
| `dotnet restore SimuKit.sln` | Passed; all 43 solution projects restored or up to date. |
| `dotnet build SimuKit.sln -c Release --no-restore` | Passed; 0 warnings, 0 errors; includes Windows Studio. |
| `dotnet test tests/Unit/SimuKit.Scenarios.Tests/SimuKit.Scenarios.Tests.csproj -c Release` | Passed; 9 passed, 0 failed, 0 skipped, including shipped fixture and workspace path restriction. |
| `dotnet test tests/Integration/SimuKit.Scenarios.IntegrationTests/SimuKit.Scenarios.IntegrationTests.csproj -c Release --no-build` | Passed; 4 passed, 0 failed, 0 skipped, including real loopback HTTP and device event workflow. |
| `dotnet test SimuKit.sln -c Release --no-build -m:1` | Passed; 154 passed, 0 failed, 5 skipped (159 total). |
| `dotnet restore SimuKit.Headless.slnf` | Passed; projects restored or up to date. |
| `dotnet build SimuKit.Headless.slnf -c Release --no-restore -m:1` | Passed; 0 warnings, 0 errors; Studio excluded. |
| `dotnet test SimuKit.Headless.slnf -c Release --no-build -m:1` | Passed; 154 passed, 0 failed, 5 skipped (159 total). |
| Architecture suite within full/headless runs | Passed; 19 tests, including scenario SDK dependency boundary and schema/example identifiers. |

The five skipped cases are the operator-provisioned physical serial pair, same-session serial plus HTTP test, SerialLoom provider pair, Existing provider pair, and Unix-only socat PTY test. All were explicitly marked skipped; none were simulated. No macOS validation was requested or run.

### P14 acceptance

- [x] Versioned scenario JSON schema, immutable definitions, bounded loading, duplicate-key checks, workspace file restriction, and shipped fixture validation.
- [x] Explicit action registry, built-in waits/events/controls/assertions, bounded loops, parallel branches with isolated variables and optional deterministic merge.
- [x] Overall and per-step timeout, cancellation, injected time, bounded execution, and sanitized reports with step outcomes and trace sequence bounds.
- [x] Real multi-device cash and HTTP workflow, timeout/cancellation, parallel isolation, full/headless Release build and test validation.
- [x] Implementation status and ADR documentation updated.

P14 is complete. Stop here; do not begin P15 until separately requested.

## P15 — Recording and replay

**Status:** Implemented and validated on Windows with .NET SDK 10.0.404. P13 network transport and P14 scenario acceptance evidence were present before P15 work began.

### Delivered

- Added the framework independent `SimuKit.Recording` feature, depending only on `SimuKit.Abstractions`; Engine, WPF, and concrete plugins do not reference it.
- Added an explicitly configured TCP proxy with loopback-only listen addresses, remote upstream opt-in, bounded connections and buffers, bidirectional async forwarding, and safe operational diagnostics.
- Added versioned JSONL header/records/footer, default sanitized payload mode, explicit raw capture opt-in, monotonic per-record timing deltas, payload/record bounds, checksum footer, and incomplete-segment marking on a bound failure.
- Added a bounded importer that checks strict UTF-8, JSON depth, duplicate keys, schema version, record order and bounds, payload base64/length, redaction consistency, completeness, record counts and checksum before returning immutable data.
- Added exact-sequence and unique request-matched replay, response bytes, captured response delay, and explicit stable diagnostics for redacted, missing, ambiguous, and out-of-order requests.
- Added a checked-in replay fixture (`profiles/recordings/replay-smoke.jsonl`), a real loopback TCP proxy integration test, seven unit tests, architecture dependency/schema validation, and JSONL format documentation. ADR-021 records the boundary and limitations.

### Architectural decisions and limitations

- ADR-021 keeps recording outside Engine and default composition. The proxy is opt-in and requires the caller to name the upstream.
- TCP records preserve observed read chunks; no protocol framing or message boundaries are inferred. Replay groups client bytes until the upstream response and returns captured response bytes as one sequence, delayed to the first response observation. P15 does not implement stateful rule approximation.
- Each writer creates one bounded segment. Automatic rotation is not implemented; callers close a segment and start another. SHA-256 detects accidental corruption but is not a signature or authentication mechanism.
- Payload redaction is default-off raw capture (raw is explicit opt-in); the feature does not scan for secrets if raw capture is enabled. Hosts remain responsible for access control, encryption, retention, and safe handling of raw captures.
- Import accepts a caller-provided stream and does not open paths itself; hosts that resolve a file must apply their workspace/path policy.

### Validation evidence

Commands ran on Windows with .NET SDK 10.0.404. Full solution validation includes the Windows-targeted Studio build. Headless validation excludes Studio. No macOS validation was requested or run.

| Command | Result |
|---|---|
| `dotnet restore SimuKit.sln` | Passed; all 46 solution projects were already restored or up to date. |
| `dotnet build SimuKit.sln -c Release --no-restore` | Passed; 0 warnings, 0 errors; includes Studio. |
| `dotnet test SimuKit.sln -c Release --no-build -m:1` | Passed; 163 passed, 0 failed, 5 skipped (168 total). |
| `dotnet restore SimuKit.Headless.slnf` | Passed; filtered projects restored or up to date. |
| `dotnet build SimuKit.Headless.slnf -c Release --no-restore -m:1` | Passed; 0 warnings, 0 errors; Studio excluded. |
| `dotnet test SimuKit.Headless.slnf -c Release --no-build -m:1` | Passed; 163 passed, 0 failed, 5 skipped (168 total). |
| `dotnet test tests/Unit/SimuKit.Recording.Tests/SimuKit.Recording.Tests.csproj -c Release --no-build` | Passed; 7 passed, 0 failed, 0 skipped. |
| `dotnet test tests/Integration/SimuKit.Recording.IntegrationTests/SimuKit.Recording.IntegrationTests.csproj -c Release --no-build` | Passed; 1 passed, 0 failed, 0 skipped using real loopback TCP. |
| Architecture boundary and schema tests | Passed; architecture suite has 20 tests, including the recording dependency boundary and schema identifier. |
| `git diff --check` | Passed after final documentation cleanup. |

The five explicitly skipped tests are the physical serial pair, same-session serial plus HTTP workflow, SerialLoom pair, Existing provider pair, and Unix-only socat PTY test. They were reported as skipped and were not simulated.

### P15 acceptance

- [x] Bounded explicit TCP proxy forwards bidirectionally and is covered with real loopback clients.
- [x] Sanitized-by-default, versioned JSONL capture includes ordered records, monotonic deltas, bounds, checksum, and strict import validation.
- [x] Exact and request-matched replay return captured bytes with the recorded response delay; missing, ambiguous, invalid, and redacted cases are explicit.
- [x] Acceptance fixture verifies byte sequence and timing; redaction and invalid/incomplete capture tests pass.
- [x] Architecture boundary, docs, ADR, full/headless Release builds and test results recorded.

P15 is complete. P16 was implemented only after its separate phase request.

## P16 — Scripting and reference protocols

**Status:** Implemented and validated on Windows with .NET SDK 10.0.404. Prerequisite P10 and P12 records were present, and P15 was complete and pushed at `58a6c79` before implementation.

### Delivered

- Added opt-in bounded JavaScript expression assignment to `behavior.generic`, centrally pinned Jint 4.18.2, with per-evaluation engines, JSON-only simulator context, explicit profile opt-in, cancellation token, statement/time/memory/recursion/array limits, bounded input/output, and declared variable type checks.
- Added `protocol.modbus-rtu` for RTU CRC-16/MODBUS, function 03 read holding registers (maximum 125), function 06 single-register writes, and matching exception responses; added `protocol.cctalk` standard checksum packets with ACK/simple-poll and numeric headers; added the fixed command subset for `protocol.escpos`.
- Added strict empty settings schemas and static catalog registrations for the three extensions; core contracts and engine were not changed.
- Added `SimuKit.SamplePlugin`, an independent length-prefixed echo extension referencing only `SimuKit.Abstractions`, and a temporary external consumer test script that packs the abstractions NuGet, compiles a separate `PackageReference` project, and runs its registration check.
- Added known-vector, malformed-frame, registration, sample-composition, scripting opt-in and resource-bound tests, architecture checks, protocol feature matrix, security guidance, and ADR-022.

### Architectural decisions, limitations, and remaining issues

- ADR-022 records that scripts execute opt-in inside the process. Jint resource limits are cooperative engine controls, not a security boundary against hostile content. CLR host objects and I/O are not exposed, but JavaScript built-ins remain available; script wall-clock and `Math.random` values are not deterministic. Use scripts only from trusted profile sources until a restricted process runner exists.
- Modbus RTU operates on complete frames and does not provide serial timing, retries, broadcast policy, or function codes outside 03/06. ccTalk requires caller-provided frame boundaries and does not include a device command database. ESC/POS support is limited to five fixed command families; support varies by printer model. The [reference matrix](reference-protocols.md) lists supported behavior and primary specification sources.
- The external package test uses an isolated temporary local feed and does not publish packages to a public feed. No changes to public contracts were necessary.
- No additional unresolved P16 issues were found. Physical serial and OS virtual-port tests remain explicitly skipped as recorded in the P15 environment notes; P16 itself uses no hardware.

### Validation evidence

Commands ran on Windows with .NET SDK 10.0.404. The full solution includes the Windows-targeted Studio build; headless validation was run as the cross-platform project filter. The external consumer validation built the actual packed prerelease abstraction package from an isolated temporary local NuGet feed.

| Command | Result |
|---|---|
| `dotnet restore SimuKit.sln` | Passed; all 47 solution projects restored or were up to date. |
| `dotnet build SimuKit.sln -c Release --no-restore -m:1` | Passed; 0 warnings, 0 errors; includes Studio and sample plugin. |
| `dotnet test SimuKit.sln -c Release --no-build -m:1` | Passed; 172 passed, 0 failed, 5 skipped (177 total). |
| `dotnet restore SimuKit.Headless.slnf` | Passed; filtered projects restored or were up to date. |
| `dotnet build SimuKit.Headless.slnf -c Release --no-restore -m:1` | Passed; 0 warnings, 0 errors; Studio excluded. |
| `dotnet test SimuKit.Headless.slnf -c Release --no-build -m:1` | Passed; 172 passed, 0 failed, 5 skipped (177 total). |
| `dotnet test tests/Unit/SimuKit.ReferencePlugins.Tests/SimuKit.ReferencePlugins.Tests.csproj -c Release` | Passed; 22 passed, including P16 protocol vectors. |
| `pwsh -NoProfile -File eng/validate-external-plugin-package.ps1` | Passed; packed `SimuKit.Abstractions.0.1.0-alpha.nupkg`, restored and built a separate consumer with 0 warnings/errors, then ran its plugin registration check successfully. |

The five skipped tests are unchanged: physical serial pair; same-session serial plus HTTP; SerialLoom pair; existing provider pair; and Unix-only socat PTY test. None were simulated. macOS was not part of validation.

### P16 acceptance

- [x] Opt-in bounded scripting with explicit trust and sandbox limitations documented.
- [x] Verified known protocol vectors and documented Modbus RTU, ccTalk, and ESC/POS feature matrix.
- [x] Independent sample plugin uses the public abstractions package; isolated package consumer validation passes.
- [x] Architecture checks, full and headless Windows Release builds/tests, and implementation record updated.

P16 is complete. Stop here; do not begin P17 until separately requested.

## P17 — CLI

**Status:** Implemented and validated on Windows with .NET SDK 10.0.404. P14 and P15 acceptance records were present and complete before implementation; P16 was also complete.

### Delivered

- Added `SimuKit.Cli` as a .NET 10 executable composition root for workspace validation and runtime, plugin and provider inspection, scenarios, recording, and replay. The CLI composes existing APIs and leaves Engine and public contracts unchanged.
- Added structured output, readiness records with session/device endpoints, and documented command exit codes. Ctrl+C is translated into orderly cancellation; redirected processes can use `--stdin-cancel` with byte `0x03`.
- Plugin manifest validation checks metadata and entry-file presence without executing assemblies. Provider doctor reports registered and available providers without installing drivers.
- Recording requires an explicit upstream, binds the listener to loopback, and captures payload bytes only with `--include-payload`. Replay imports and validates a capture and responds to a supplied request without opening a listener.
- Added six process-level integration tests covering success, configuration error, missing provider, scenario assertion failure, interrupt/cleanup, and real loopback record/replay. Added an architecture boundary test and user documentation in `docs/09-advanced.md` and `src/Apps/SimuKit.Cli/README.md`.

### Architectural decisions, limitations, and remaining issues

- The CLI is the composition root and references the existing defaults, configuration, engine, scenario, recording, testing, and virtual-port provider projects. No public contract, configuration schema, or plugin contract changed, so no ADR was required.
- `run` is a foreground session and ends when interrupted. Provider availability checks do not install missing tools or drivers. Dynamic plugin manifests are inspected but not loaded by these commands.
- `record` currently exposes the P15 single-segment TCP proxy workflow; `replay` handles one request/response exchange per invocation. These are explicit current feature limits, not hidden protocol framing.
- The CLI has no global session manager or remote-control endpoint; those belong to later server functionality. Physical serial and OS virtual-port coverage remains subject to the existing five environment skips.

### Validation evidence

Commands ran on Windows with .NET SDK 10.0.404. Full solution validation includes the Windows-targeted Studio build; the headless solution filter excludes Studio. No macOS validation was requested or run.

| Command | Result |
|---|---|
| `dotnet test tests/Integration/SimuKit.Cli.IntegrationTests/SimuKit.Cli.IntegrationTests.csproj -c Release` | Passed; 6 passed, 0 failed, 0 skipped. |
| `dotnet restore SimuKit.sln` | Passed; all projects up to date. |
| `dotnet build SimuKit.sln -c Release --no-restore -m:1` | Passed; 0 warnings, 0 errors; includes Studio. |
| `dotnet test SimuKit.sln -c Release --no-build -m:1` | Passed; 179 passed, 0 failed, 5 skipped (184 total). |
| `dotnet restore SimuKit.Headless.slnf` | Passed; all filtered projects up to date. |
| `dotnet build SimuKit.Headless.slnf -c Release --no-restore -m:1` | Passed; 0 warnings, 0 errors; Studio excluded. |
| `dotnet test SimuKit.Headless.slnf -c Release --no-build -m:1` | Passed; 179 passed, 0 failed, 5 skipped (184 total). |
| `git diff --check` | Passed after the final documentation update. |

The five skipped tests are the physical serial pair, same-session serial plus HTTP workflow, SerialLoom pair, existing provider pair, and Unix-only socat PTY test. Each reports an explicit skip reason; none was simulated.

### P17 acceptance

- [x] `run`, `validate`, `plugins`, `providers`, `scenario`, `record`, and `replay` commands are implemented.
- [x] Readiness, structured diagnostics, documented exit codes, and orderly interrupt behavior are covered by process tests.
- [x] Process tests cover success, configuration error, missing provider, assertion failure, interrupt, and real loopback capture/replay.
- [x] Architecture boundaries, full and headless Windows Release builds/tests, limitations, and results are documented.

P17 is complete. Stop here; do not begin P18 until separately requested.

## P18 — Simulation server

**Status:** Implemented and validated on Windows with .NET SDK 10.0.404. P14 and P17 acceptance records were present and complete before implementation.

### Delivered

- Added a versioned `/api/v1` ASP.NET Core management plane, BCL-only wire contracts, and a BCL HTTP/SignalR JSON WebSocket remote client. APIs create, inspect and stop sessions; control declared device events, variables and faults; return bounded trace metadata and plugin/extension descriptors; and report management bind and advertised addresses separately.
- Added server-owned workspace catalog selection. Callers cannot provide profile paths or plugin code. Each created session belongs to its bearer identity; cross-owner access is hidden as 404. Missing-session deletion is idempotent, while the remote client preserves cross-owner 404 errors.
- Added loopback defaults, explicit TLS and remote-binding requirements, constant-time API-key verification, request/event/value/session/stream bounds, absolute and idle TTL cleanup, sanitized endpoint metadata, trace cursor gaps, and subscription cancellation cleanup.
- Added a multi-stage .NET 10 Docker image, least-privilege runtime user, HTTP-only approved demo workspace, and a real image smoke test using a temporary TLS certificate. Added operational guidance and [ADR-023](adr/ADR-023-server-control-plane-boundaries.md). No existing engine, plugin, or configuration contract changed.
- Added architecture checks confirming the wire contracts and client stay framework-independent and the server remains an application composition root. The full solution and headless filter include the new projects.
- Added server unit tests for loopback configuration, explicit remote-binding opt-in, remote HTTPS advertisement, trusted workspace containment, and unique owner identities.

### Architectural decisions, limitations, and remaining issues

- The server composes existing configuration, Engine, DefaultPlugins and Testing SDK APIs. `SimuKit.Server.Contracts` is BCL-only; `SimuKit.Server.Client` depends only on those contracts and BCL HTTP/WebSocket APIs. The server uses a host-configured trusted workspace catalog and does not load arbitrary assemblies from requests.
- API keys are static operator configuration mapped to stable owner IDs; OAuth, a user database, dynamic plugin installation and key rotation workflows are outside P18. Operators must store and rotate credentials securely and use HTTPS for remote access.
- The bundled demo uses HTTP and is intended for local/container smoke use. Network transports inside a container need deployment-specific port mapping to be reachable by clients. Serial devices and drivers are not installed by the server or image.
- Diagnostics report bounded trace metadata without payloads. Reconnect uses a caller-supplied sequence; overwritten history produces a gap notification. The remote client does not implement transparent reconnect or action retries.
- The first attempt to build the full and headless filters concurrently collided on shared `obj` files. Both required builds were rerun sequentially and passed. This was a local validation invocation race, not a source failure.

### Validation evidence

Commands ran on Windows with .NET SDK 10.0.404 and Docker Desktop available. The full solution included the Windows-targeted Studio build; the headless filter excluded Studio. No macOS validation was requested or run.

| Command | Result |
|---|---|
| `dotnet test tests/Integration/SimuKit.Server.IntegrationTests/SimuKit.Server.IntegrationTests.csproj -c Release` | Passed; 6 passed, 0 failed, 0 skipped, including the real Docker image TLS/API smoke test. |
| `dotnet test tests/Unit/SimuKit.Server.Tests/SimuKit.Server.Tests.csproj -c Release` | Passed; 5 passed, 0 failed, 0 skipped. |
| `dotnet restore SimuKit.sln` | Passed; all projects up to date. |
| `dotnet build SimuKit.sln -c Release --no-restore -m:1` | Passed; 0 warnings, 0 errors; includes Studio. |
| `dotnet test SimuKit.sln -c Release --no-build -m:1` | Passed; 192 passed, 0 failed, 5 skipped (197 total). |
| `dotnet restore SimuKit.Headless.slnf` | Passed; all filtered projects up to date. |
| `dotnet build SimuKit.Headless.slnf -c Release --no-restore -m:1` | Passed; 0 warnings, 0 errors; Studio excluded. |
| `dotnet test SimuKit.Headless.slnf -c Release --no-build -m:1` | Passed; 192 passed, 0 failed, 5 skipped (197 total). |
| `pwsh -NoProfile -File eng/test-server-container.ps1 -Port 18989` | Passed; authenticated HTTPS plugin and session API checks completed against the built container. |
| `git diff --check` | Passed after final edits. |

The five skipped tests are the physical serial pair, same-session serial plus HTTP workflow, SerialLoom pair, existing provider pair, and Unix-only socat PTY test. Each reports an explicit environment/provider skip; none was simulated. The P18 Docker smoke test was not skipped.

### P18 acceptance

- [x] Versioned session API and remote client work over authenticated HTTP and SignalR JSON WebSocket diagnostics.
- [x] Cross-session authorization, session quota, TTL cleanup, cancellation/resource release, separate management/device endpoints, and container smoke are covered by passing integration tests.
- [x] Docker image runs the server with an explicit unprivileged user and does not install serial drivers.
- [x] Architecture checks, full and headless Windows Release builds/tests, security decisions, limitations, skips, and actual results are documented.

P18 is complete. Stop here; do not begin P19 until separately requested.

## P19 — WPF Studio

**Status:** Implemented and validated on Windows with .NET SDK 10.0.404. P12, P14 and P15 are recorded as complete above, and P18 acceptance was complete before this phase began.

### Delivered

- Added Windows-only WPF application composition and navigation, portable `SimuKit.Studio.Core` and `SimuKit.Studio.ViewModels` projects, and centrally managed CommunityToolkit.Mvvm and Hosting dependencies.
- Added workspace create/open/save/export, bounded profile JSON handling, canonical preflight validation, real runtime session start/stop, dashboard snapshots, live event/variable/fault controls, and a bounded/filterable/pausable payload-free trace view.
- Added schema-derived settings controls for supported JSON Schema scalar types, required/default/enum/description/minimum/maximum fields, masked secret inputs and redacted JSON previews; in-memory settings JSON is available only through the trusted ViewModel API. Unknown or nested values are preserved. Plugin manifests are inspected as data; external code loads only after an explicit trust confirmation while the runtime is stopped.
- Added provider availability checks, scenario validation/run, sanitized reports and portable-folder publishing. Core and ViewModels have no WPF or concrete plugin references; only the WPF composition root composes default and explicitly trusted plugins.
- Added ViewModel/workspace unit tests and a real Engine runtime controller smoke test, plus architecture checks for portable Studio layers and accessible XAML affordances.
- No public runtime contract or profile schema changed; no ADR was needed.

### Architectural decisions, limitations, and remaining issues

- The device, serial, HTTP, protocol and rule screens use the canonical JSON profile editor. Specialized visual route/rule/protocol designers and a graphical state editor are deferred under the documented scope revision in `docs/08-studio.md`; existing profile fields remain editable and are validated by the canonical loader.
- P19.18 prepares a portable folder. A signed installer remains in P21 release packaging. The application does not install drivers, elevate privileges or change system configuration.
- Dynamic settings forms render supported scalar schema properties and preserve unsupported nested properties in JSON. The core configuration loader remains the authority for complete schema and semantic validation.
- Automated checks cover WPF isolation, keyboard bindings and automation names, but an interactive Windows visual/accessibility review was not executed in this environment.
- Profile references are constrained to the workspace and reject traversal through symbolic links/reparse points. Document sizes are bounded to 4 MiB.

### Validation evidence

Commands ran on Windows with .NET SDK 10.0.404. The full solution includes WPF; the headless filter excludes all Studio projects. The real runtime smoke test uses the sample HTTP device on loopback and does not require a physical serial provider.

| Command | Result |
|---|---|
| `dotnet restore SimuKit.sln` | Passed; all 58 projects restored/up to date. |
| `dotnet build SimuKit.sln -c Release --no-restore -m:1` | Passed; 0 warnings, 0 errors; includes WPF Studio. |
| `dotnet test SimuKit.sln -c Release --no-build -m:1` | Passed; 202 passed, 0 failed, 5 skipped (207 total). |
| `dotnet restore SimuKit.Headless.slnf` | Passed; all filtered projects restored/up to date. |
| `dotnet build SimuKit.Headless.slnf -c Release --no-restore -m:1` | Passed; 0 warnings, 0 errors; Studio excluded. |
| `dotnet test SimuKit.Headless.slnf -c Release --no-build -m:1` | Passed; 194 passed, 0 failed, 5 skipped (199 total). |
| `dotnet test tests/Unit/SimuKit.Studio.Tests/SimuKit.Studio.Tests.csproj -c Release` | Passed; 7 passed, 0 failed, 0 skipped. |
| `dotnet test tests/Integration/SimuKit.Studio.IntegrationTests/SimuKit.Studio.IntegrationTests.csproj -c Release` | Passed; 1 passed, 0 failed, 0 skipped. |
| Hidden WPF launch smoke (3 seconds) | Passed; Studio remained active after startup and was then stopped. |
| `git diff --check` | Passed after final edits. |

Five unrelated hardware/provider tests retain their explicit environment skips: physical serial pair, same-session serial plus HTTP, SerialLoom provider, Existing provider pair, and Unix-only socat PTY. None was simulated. The WPF process startup check and automated XAML accessibility/keyboard assertions ran, but an interactive screen-reader/high-contrast visual review remains for release acceptance.

### P19 acceptance

- [x] P12, P14 and P15 prerequisites and prior phase records verified before work.
- [x] WPF shell, portable MVVM/core separation, workspace JSON, real runtime controls/traffic, plugin/provider managers, scenarios, reports and export/publish screens implemented.
- [x] Schema-driven settings form and explicit dynamic plugin trust flow implemented.
- [x] Studio unit, real-runtime integration and architecture tests added.
- [x] Full Windows and headless Release builds/tests, architecture boundaries, schema-driven settings, real runtime smoke, results, skips and limitations recorded.
- [x] XAML accessibility names, live status text and keyboard bindings are present and asserted; interactive screen-reader/high-contrast review is recorded as a release limitation.

P19 is complete. P20 documentation and ecosystem work is recorded below.

## P20 — Documentation and ecosystem

**Status:** Implemented and validated on Windows with .NET SDK 10.0.404. The P16–P19 prerequisite records and the P19 acceptance checklist were reviewed before implementation. No runtime/public contract or schema changed, so no ADR was required.

### Delivered

- Replaced the roadmap-only README with current project capabilities, prerelease status, working quickstart commands, platform-specific build instructions, and security/license links.
- Added provider-free runnable HTTP and explicit in-memory console quickstarts. The HTTP sample runs the shipped payment profile on a real loopback Kestrel listener; the in-memory sample composes the shipped cash profile behavior/protocol/framing with an explicitly selected memory transport.
- Added getting-started, implemented API index, schema reference, external plugin guide, virtual serial provider guide, and contribution workflow. The serial workflow describes external provider prerequisites, availability checks, workspace validation, launch and cancellation; it explicitly says SimuKit does not install tools/drivers or silently simulate OS serial.
- Updated the plugin SDK architecture page to point at the implemented contract/API references rather than stale P01 TODO language.
- Added `eng/validate-docs.ps1` to check the P20 Markdown links and parse every schema and profile JSON fixture. Added both samples to the solution and headless filter, and wired sample runs plus documentation validation into Windows and headless CI.

### Architectural decisions, limitations, and remaining issues

- The quickstarts use project references because P21 packaging/publication is not implemented. No stable NuGet feed or versioned hosted API site is claimed.
- The serial workflow depends on an installed/configured OS provider. In this environment SerialLoom was available: provider doctor succeeded, and `profiles/simulator.json` reached the ready barrier with an owned SerialLoom pair (`COM3`/`COM4`) and loopback HTTP endpoint; stdin cancellation stopped the session. This smoke exercised pair allocation/startup and disposal, but did not transfer bytes through the OS pair. Provider POC byte-transfer tests remain separately opt-in.
- Current code is licensed by the repository's Apache-2.0 `LICENSE`; the security/release architecture page still has a historical “MIT proposed” planning note that should be reconciled during P21 license/release review. No dedicated Code of Conduct, security contact, or response SLA is published.
- Plugin APIs remain prerelease (`0.1.0-alpha`). Documentation indexes the implemented surface; the authoritative member-level reference remains source XML documentation, and there is no published package/API browser site.

### Validation evidence

Commands ran on Windows with .NET SDK 10.0.404. The full solution includes WPF Studio; the headless filter excludes it. Builds were run sequentially to avoid shared intermediate-file contention.

| Command | Result |
|---|---|
| `dotnet run --project samples/SimuKit.Quickstart.Http` | Passed; real loopback request returned an approved fictitious payment response. |
| `dotnet run --project samples/SimuKit.Quickstart.InMemory` | Passed; explicit in-memory binary exchange returned `06`. |
| `pwsh -NoProfile -File eng/validate-docs.ps1` | Passed; 9 P20 Markdown files checked and all `schemas/*.json` plus `profiles/**/*.json` parsed. |
| `dotnet run --project src/Apps/SimuKit.Cli -- providers list --json` | Passed; Existing, SerialLoom, and socat providers listed. |
| `dotnet run --project src/Apps/SimuKit.Cli -- providers doctor virtualport.serialloom --json` | Passed; SerialLoom CLI available. |
| `dotnet run --project src/Apps/SimuKit.Cli -- validate profiles/simulator.json` | Passed; workspace validated with two devices. |
| `dotnet run --project src/Apps/SimuKit.Cli -- run profiles/simulator.json --stdin-cancel` | Passed; session reached ready state with COM3/COM4 and loopback HTTP, then stopped on stdin cancellation. |
| `dotnet restore SimuKit.sln` | Passed; all projects up to date. |
| `dotnet build SimuKit.sln -c Release --no-restore -m:1` | Passed; 0 warnings, 0 errors; includes WPF and both samples. |
| `dotnet test SimuKit.sln -c Release --no-build -m:1` | Passed; 202 passed, 0 failed, 5 skipped (207 total). |
| `dotnet restore SimuKit.Headless.slnf` | Passed; all filtered projects up to date. |
| `dotnet build SimuKit.Headless.slnf -c Release --no-restore -m:1` | Passed; 0 warnings, 0 errors; includes both samples, excludes Studio. |
| `dotnet test SimuKit.Headless.slnf -c Release --no-build -m:1` | Passed; 194 passed, 0 failed, 5 skipped (199 total). |
| `git diff --check` | Passed after final edits. |

The five skips are explicit: operator-provisioned serial loopback pair, same-session serial+HTTP integration (requires `SIMUKIT_RUN_SERIALLOOM_POC=1`), SerialLoom byte-transfer POC (same opt-in), Existing provider pair (requires configured endpoint environment variables), and Unix socat PTY POC (requires supported OS, installed socat and explicit opt-in). The P20 startup smoke is real provider-backed but does not replace those byte-transfer POCs. No macOS run was performed.

### P20 acceptance

- [x] P16–P19 prerequisites and recorded prior acceptance gates reviewed.
- [x] HTTP and in-memory quickstarts run using repository instructions and CI executes both.
- [x] Serial workflow documents provider/tool prerequisites, availability check, validation, launch and orderly stop; real SerialLoom allocation/startup/cleanup smoke passed here.
- [x] API, schema, plugin, provider, sample, and contribution references added and linked from README.
- [x] Documentation/schema fixture validation and full/headless Release builds/tests passed; actual results, skips and limitations recorded.

P20 is complete. Stop here; do not begin P21.

## P21 — Release readiness

**Status:** Implemented and validated on Windows with .NET SDK 10.0.404. P20 and its prerequisite records were reviewed before implementation. No runtime/public contract or configuration schema changed; packaging adds metadata and does not change runtime composition, so no ADR was needed.

### Delivered

- Added NuGet pack metadata and SourceLink-ready symbol package settings, Apache-2.0 expression, repository metadata, root README/license/third-party notices in packages, and explicit package/tool identities for 20 libraries plus the CLI tool.
- Added a local release pipeline that builds, checks public API against P20 commit `13c5459`, packs 21 `.nupkg` and 21 `.snupkg` artifacts, verifies dependency isolation and required package contents, restores/runs a package-only consumer from a local feed, installs/runs the packaged CLI, audits vulnerable packages, publishes Windows x64 Studio, creates a container image/archive, runs the server container smoke, creates/validates an SPDX 2.2 SBOM, and writes SHA-256 checksums.
- Added a per-user, unsigned NSIS Studio installer and an install/hash/uninstall smoke. The installer uses a dedicated fixed install directory and does not request elevation or install drivers.
- Added OCI title/version/revision/source/license labels to the existing non-root server image, a release validation workflow that can only be started manually and uploads local validation artifacts, and a BCL-only in-memory/loopback HTTP performance smoke harness.
- Added third-party license notices, prerelease notes and release-readiness guidance. Reconciled the historical MIT proposal with the actual repository Apache-2.0 license and documented the JsonSchema.Net binary's additional OSMFEULA terms.

### Architectural decisions, limitations, and remaining issues

- The package set follows the existing modular boundaries. `SimuKit.Engine` does not acquire serial/provider or WPF references; concrete packages remain opt-in and the default composition package remains explicit. The package graph validator asserts these boundaries. The CLI is a dotnet tool package.
- P21 compares 20 public library assemblies with the P20 baseline. The APICompat tool initially had unresolved third-party references; the checker now reads restored `project.assets.json` compile/runtime paths and the .NET 10 reference packs. The final comparison had zero unresolved references and reported no breaking changes.
- The generated Windows installer and portable ZIP target win-x64. The local server container is Linux and runs as unprivileged `app`. Linux/macOS evidence is headless CI only; no macOS run or ARM artifact/support claim was made.
- The vulnerability audit reported no vulnerable packages from the configured NuGet sources at run time. This is a point-in-time result, not an ongoing guarantee.
- Microsoft SBOM Tool printed a warning when its component detector encountered the manifest file being written, and noted that the local dotnet tool cache lock file is not a project lock file. Generation completed and SPDX validation reported all 3 manifested distribution files valid with no hash or missing-file errors. Review/update the SBOM tool invocation if a later tool version turns these warnings into incomplete component detection.
- The local smoke benchmark is a single uncontrolled run and is not a performance claim. Interactive accessibility, signing, provenance attestation, stable release support policy and commercial/legal review remain release tasks.
- `JsonSchema.Net` source is MIT-licensed, while the NuGet binary contains `OSMFEULA.txt` with a maintenance-fee agreement applicable to some commercial revenue. A maintainer/legal review for intended distribution must happen before publication. `THIRD-PARTY-NOTICES.md` records the package inventory; optional external utilities/providers are not bundled.
- Packages and release outputs were generated locally and not published or signed. The workflow does not publish. Public release still requires explicit human approval and credential/license/name review.

### Validation evidence

Commands ran on Windows with .NET SDK 10.0.404. Full solution includes WPF; the headless solution excludes it. Docker Desktop and an NSIS 3.13 compiler were available for final local artifact validation.

| Command/check | Result |
|---|---|
| `dotnet restore SimuKit.sln` | Passed; all projects up to date. |
| `dotnet build SimuKit.sln -c Release --no-restore -m:1` | Passed; 0 warnings, 0 errors; includes WPF. |
| `dotnet test SimuKit.sln -c Release --no-build -m:1` | Passed; 202 passed, 0 failed, 5 skipped (207 total). |
| `dotnet restore SimuKit.Headless.slnf` | Passed; all filtered projects up to date. |
| `dotnet build SimuKit.Headless.slnf -c Release --no-restore -m:1` | Passed; 0 warnings, 0 errors; WPF excluded. |
| `dotnet test SimuKit.Headless.slnf -c Release --no-build -m:1` | Passed; 194 passed, 0 failed, 5 skipped (199 total). |
| `pwsh -NoProfile -File eng/validate-docs.ps1` | Passed after P21 docs were added; Markdown links and schema/profile JSON fixtures validate. |
| `pwsh -NoProfile -File eng/check-api-compat.ps1 -BaselineRef 13c5459` | Passed; 20 public assemblies, no breaking changes and no unresolved assembly references. |
| `pwsh -NoProfile -File eng/pack-release.ps1 -Version 0.1.0-alpha` | Passed end-to-end; package-only consumer returned approved fictitious payment response, local tool validated `profiles/simulator.json`, installer install/uninstall passed, container API smoke passed, SPDX SBOM validated, hashes emitted. No publish/sign step ran. |
| Dependency vulnerability audit (`dotnet list SimuKit.sln package --vulnerable --include-transitive`) | Passed; current sources reported no vulnerable packages. |
| Release smoke benchmark (50 warmups + 1,000 requests per transport) | Passed. In this run memory: ~28,706 req/s, p50 0.028 ms, p95 0.074 ms, p99 0.112 ms; loopback HTTP: ~4,103 req/s, p50 0.230 ms, p95 0.320 ms, p99 0.486 ms. These are not controlled performance results. |
| Docker image inspect and `eng/test-server-container.ps1` | Passed; `Config.User=app`, authenticated HTTPS/plugin/session API smoke passed. |
| SPDX 2.2 SBOM validation | Passed; 3 distribution artifacts validated without hash/missing-file errors. |
| `git diff --check` | Passed; Git emitted only line-ending normalization warnings for existing CRLF-configured files. |

Five tests retain explicit hardware/provider skips: physical serial pair; same-session serial plus HTTP; SerialLoom byte-transfer; Existing provider pair; Unix socat PTY. Each skip has its environment/provider reason and none was simulated. WPF interactive accessibility review was not performed. macOS was not run locally; CI remains the available headless macOS evidence.

### P21 acceptance

- [x] P20 prerequisite and prior acceptance records verified.
- [x] NuGet libraries/tool, Windows Studio portable/installer artifacts and Linux container archive generated and locally verified.
- [x] Public API compatibility, package graph isolation, package consumer, dependency advisory scan, SBOM/license inventory, checksums, benchmark smoke, OS matrix and prerelease notes documented.
- [x] Full Windows and headless restore/build/test passed with actual skips and limitations recorded.
- [x] No packages/images were published or signed; the repository requires human review/approval before any publication.

P21 is complete. Stop here; do not begin another phase without a separate request.

## Production Studio UI replacement — first milestone

**Status:** Implemented in the canonical `src/Apps/SimuKit.Studio` project. This is a scoped presentation follow-up to the existing P19 Studio, not a new roadmap phase. The shell and Dashboard were migrated in the first milestone; the remaining screens were migrated in the approved follow-up below.

- Replaced the production MainWindow shell with the supplied custom title bar, native menu, actual module navigation, recent workspace profiles, workspace area and runtime status bar. Existing WPF window lifetime, DI, shell ViewModel, menu commands, shortcuts and module routes remain active.
- Copied the supplied dark theme into production `Resources/StudioTheme.xaml` and merged it from the actual application resources.
- Added production `Views/DashboardView.xaml` and code-behind. The reference's device/traffic and control/fault composition is adapted to production runtime/profile collections and real WorkspaceViewModel commands. Device/session values and traffic are not hardcoded.
- Recorded exact production paths, startup mapping, existing route mapping, baseline results, unavailable UI operations and screenshot evidence in `docs/studio/ui-implementation-status.md`.
- Added the single-canonical-Studio/reference-only-design policy to root `AGENTS.md`. The design directory remained unchanged.
- A pre-change screenshot was not captured. The actual post-change production window screenshot is `docs/studio/screenshots/dashboard-actual.png`; it shows the shipped workspace profile without starting the simulation. No Clear or Export command exists for the Dashboard monitor, and per-field event controls are unavailable because the event contract has no UI schema.

Baseline before editing on Windows: Studio Debug build succeeded with 0 warnings/errors; Studio unit tests passed 7/7; Studio integration test passed 1/1.

### Post-change validation evidence

| Command | Result |
|---|---|
| `dotnet clean src/Apps/SimuKit.Studio/SimuKit.Studio.csproj` | Passed, 0 warnings/errors. |
| `dotnet restore SimuKit.sln` | Passed; 60 projects restored or already up to date. |
| `dotnet build SimuKit.sln -c Release --no-restore` | Passed, 0 warnings/errors; includes the canonical WPF Studio. |
| `dotnet test tests/Architecture/SimuKit.ArchitectureTests.csproj -c Release` | Passed, 29 passed, 0 failed, 0 skipped. Assertions now recognize the production Dashboard UserControl and exclude the immutable design prototype from production WPF project discovery; they also verify the prototype is not in the solution. |
| `dotnet test tests/Unit/SimuKit.Studio.Tests/SimuKit.Studio.Tests.csproj -c Release --no-restore` | Passed, 7 passed, 0 failed, 0 skipped. |
| `dotnet test tests/Integration/SimuKit.Studio.IntegrationTests/SimuKit.Studio.IntegrationTests.csproj -c Release --no-restore` | Passed, 1 passed, 0 failed, 0 skipped. |
| `dotnet test SimuKit.sln -c Release --no-build` | Started; Studio tests passed in the run, but the overall run was manually interrupted after it remained active for over two minutes in `SimuKit.Network.IntegrationTests` (testhost role `client`, loopback endpoint `127.0.0.1:64396`). The suite did not report a failure or completion summary, so full-solution test status is incomplete. |
| Production WPF launch and screenshot | Passed; active window process path was under `src/Apps/SimuKit.Studio/bin/Debug/net10.0-windows/`. |
| `git diff --check` | Passed after removing an extra trailing blank line. |

The reference project was not built or launched. The design directory was not modified. The pre-existing staged Server launch-settings file was left untouched.

## Production Studio UI replacement — remaining screens

**Status:** Implemented in the canonical Studio project after approval of the first milestone. All 15 remaining design routes now have production UserControls, and Settings is explicitly marked unavailable where no persistence service exists.

- Replaced the remaining monolithic route panels in `MainWindow.xaml` with dedicated production Views for Devices, Profiles, Serial, HTTP, Protocol, Rules, States/Events, Live Controls, Fault Injection, Scenarios, Plugins, Virtual Ports, Test Sessions, Logs/Traces, and Settings.
- Mapped those Views to existing route IDs and ViewModels. Added `settings` to shell navigation. Kept JSON validation, workspace export, and portable publish routes reachable through the existing Tools menu.
- Kept canonical JSON editing for specialized visual designers the production framework does not implement. Unsupported serial connection/pair operations, HTTP preview, protocol/rule/state graph editors, fault add/clear, report import/export, log export/clear, and persistent preferences are not presented as working actions.
- Plugin settings remain schema-driven with password masking and the existing explicit external-code trust flow. Provider checks remain non-invasive and do not install tools or allocate leases.
- Added architecture assertions for all 15 route-to-View mappings and updated prior shell/Dashboard assertions for the new view locations.
- Captured production Dashboard and Settings screenshots plus all 19 route screenshots under `docs/studio/screenshots/`. UI Automation visited all 9 primary and 10 secondary routes and found their expected titles. The design directory remained unchanged and the production project has no reference to it.

### Follow-up validation

| Command/check | Result |
|---|---|
| `dotnet restore SimuKit.sln` | Passed; all projects up to date. |
| `dotnet build src/Apps/SimuKit.Studio/SimuKit.Studio.csproj -c Debug` | Passed, 0 warnings/errors. |
| `dotnet build SimuKit.sln -c Release --no-restore` | Passed, 0 warnings/errors. |
| `dotnet test tests/Architecture/SimuKit.ArchitectureTests.csproj -c Release` | Passed, 30 passed, 0 failed, 0 skipped. |
| `dotnet test tests/Unit/SimuKit.Studio.Tests/SimuKit.Studio.Tests.csproj -c Release` | Passed, 7 passed, 0 failed, 0 skipped. |
| `dotnet test tests/Integration/SimuKit.Studio.IntegrationTests/SimuKit.Studio.IntegrationTests.csproj -c Release` | Passed, 1 passed, 0 failed, 0 skipped. |
| `dotnet test SimuKit.sln -c Release --no-build` | Manually interrupted after 60 seconds while `SimuKit.Network.IntegrationTests` remained active in a loopback client test; no failure or final solution summary was reported. Studio and other project results emitted before interruption were passing. |
| Production WPF route smoke | Passed; all 19 actual navigation destinations were visited and displayed their expected titles. |
| `git diff --check` | Passed. |

### Additional Studio runtime visual check

- Opened the existing two-device `profiles/simulator.json` from the production Studio application and started both configured devices. The HTTP payment endpoint answered a status request (`Ready`) and a local payment request (`Approved`, amount 12.5).
- Captured the running production Dashboard at `docs/studio/screenshots/dashboard-simulator-workspace.png` (1934 × 1094), showing two live runtime devices and their trace records.
- Invoked Stop All, confirmed the HTTP listener was no longer present, and closed Studio. No repository profile or production code was modified for this check.

### Dashboard runtime layout refinement

The production Dashboard now disables unnecessary horizontal scrolling in the active device-card list and separates each card's metadata labels from its values. Rebuilt Studio Debug and the full solution Release configuration successfully (0 warnings/errors). Architecture tests passed 30/30, Studio unit tests 7/7, and Studio integration tests 1/1. Recaptured the actual two-device runtime Dashboard at `docs/studio/screenshots/dashboard-simulator-workspace.png`; its visible trace includes successful local HTTP status and payment interactions. Stop All released the runtime endpoint, and Studio was closed. `git diff --check` passed.

### Shared collection theme and Profiles route

A visual comparison with the supplied screen previews found a platform-white `ListBox` on Profiles and a crowded validation heading/status pair. Added shared dark `ListBox` and `ListBoxItem` styles (including selection and hover states), separated the Profiles validation heading and live status, and refreshed `docs/studio/screenshots/routes/profiles.png`. Studio Debug and full solution Release builds passed with 0 warnings/errors; architecture tests passed 30/30, Studio unit tests 7/7, and Studio integration tests 1/1. `git diff --check` passed.

## P19.22 — Visual fidelity and functional completion

**Status:** In progress. This corrective phase supersedes the earlier UI migration's completion wording. The earlier route and screenshot smoke checks do not satisfy P19.22's visual or feature acceptance criteria.

### P19.22.00 — Fresh visual baseline

- Launched the canonical production WPF project from `src/Apps/SimuKit.Studio/bin/Debug/net10.0-windows/SimuKit.Studio.exe`, outside Visual Studio's debugger, and freshly captured all 16 routes at 1536 × 1024 and 96 DPI. Captures are in `docs/studio/visual-audit/before/`.
- Used the built-in two-device `profiles/simulator.json` workspace (virtual serial cash-acceptor and HTTP payment terminal), started both devices, and exercised a status request and fictitious payment request before capturing. No real credential/card data was used.
- Inspected all 16 PNG/reference comparisons and produced side-by-side and difference-overlay images in `docs/studio/visual-audit/comparisons/`.
- Recorded per-screen layout, typography, color, spacing, controls and data-presentation differences with production XAML/ViewModel locations in `docs/studio/visual-audit/visual-gap-analysis.md`.
- Audit result: all screens fail visual acceptance at baseline; several pages are still JSON-first or contain explicit unavailable-feature messages. The document does not claim their current fidelity.

### P19.22.01 — Shared shell/theme pass (in progress)

- Removed duplicate window-scoped implicit control styles and moved shared DataGrid styles into `Resources/StudioTheme.xaml`; added semantic palette aliases and dark scrollbars and monospace editor surfaces.
- Reorganized all 16 routes into the three sidebar sections, added compact route labels, and fixed selected-route tracking for screens that previously lived only in the View menu.
- Hid the duplicate shell heading/action toolbar; screen views supply their own page heading, and Dashboard now has one. The menu still provides global simulation commands.
- Added tests for route ordering, group assignment and compact route labels in `StudioNavigationTests.cs`.
- Fresh Release runtime captures after this pass: `docs/studio/visual-audit/intermediate/shared-shell-dashboard.png` and `shared-shell-serial-editor.png`. These are intermediate diagnostics, not final acceptance screenshots. The app rendered both screens and correctly highlighted Serial editor.
- Status matrix: `docs/studio/functional-completion-status.md`.

### P19.22.01 validation evidence

Commands ran on Windows with .NET SDK 10.0.404. The final run after the shell/theme changes was:

| Command | Result |
|---|---|
| `dotnet build SimuKit.sln -c Release --no-restore` | Passed; 0 warnings, 0 errors. |
| `dotnet test tests/Architecture/SimuKit.ArchitectureTests.csproj -c Release --no-build` | Passed; 30 passed, 0 failed, 0 skipped. |
| `dotnet test tests/Unit/SimuKit.Studio.Tests/SimuKit.Studio.Tests.csproj -c Release --no-build` | Passed; 10 passed, 0 failed, 0 skipped. |
| `dotnet test tests/Integration/SimuKit.Studio.IntegrationTests/SimuKit.Studio.IntegrationTests.csproj -c Release --no-build` | Passed; 1 passed, 0 failed, 0 skipped. |
| Standalone Release WPF launch and runtime inspection | Passed for Dashboard and Serial Device Editor; app remained responsive and route selection was correct. This did not verify every control or route after the change. |

### P19.22.02 — Dashboard and first Protocol Designer slice

- Dashboard composition now has a live device inventory, bounded communication monitor, runtime event/message counts, active-device event controls, and profile-declared runtime fault toggles. Counts and rows are derived from the workspace and current simulator snapshots, not hardcoded sample devices. The current Dashboard comparison still needs review against its approved PNG after shared theme stabilization.
- Protocol Designer now has a graphical packet field table with editable name, byte offset, data type, length and byte order. Add/delete/reorder and registered adapter selection synchronize back into canonical JSON. Unknown profile fields and unrelated protocol settings are preserved; malformed raw JSON does not clear the last valid field model.
- Protocol and framing selectors are populated from the registered extension resolver. The Studio Core preview service calls the selected `IProtocolAdapter` for sample JSON encode/decode and HEX decode and presents HEX, printable ASCII and decoded JSON. The service rejects malformed HEX and caps input at 1 MiB.
- The Protocol Designer includes a horizontally scrollable graphical packet field strip with encoded byte-width tiles and offsets, alongside the editable field table. It remains incomplete: graphical framing/checksum settings, semantic pre-save validation, and a manual create/save/reload/use-in-simulation workflow remain outstanding.
- Added protocol view-model tests for JSON synchronization/unknown property retention, invalid JSON preservation, explicit adapter change, encoded field offsets, and adapter preview commands using the default plugin catalog. Preview service tests validate the packet codec CRC vector and malformed HEX rejection. Current Studio unit suite passes 19/19.
- Captured `docs/studio/visual-audit/intermediate/protocol-after.png` from the standalone Release WPF executable at a 1536 × 1024 window size. It confirms the new page renders, but is an intermediate implementation screenshot, not final visual acceptance evidence.

### P19.22.04 — Rules & Responses graphical editor (first slice)

- Replaced the Rules screen's JSON-only placeholder with a production graphical rule list and editor. Users can add, duplicate, delete, reorder, and edit rule IDs, priorities, generic HTTP/ASCII/HEX matchers, and response JSON; advanced profile JSON remains available.
- Added graphical state/variable condition rows, behavior action rows, and a transition target field. Existing action/condition extension properties and other rule fields are carried forward during edits and duplication. Malformed matcher/response edits report a validation status and do not overwrite the last valid profile JSON. JSON remains canonical.
- Restructured the production view to match the PNG composition more closely: ordered rule list above the editor in the left column, response builder in the right column, advanced profile JSON collapsed below it. A rendered capture revealed and led to correction of stretched DockPanel buttons.
- Added binary response builder controls for encoding, response bytes, delay, and framing. These edit the existing Generic Behavior response properties while preserving unrelated response JSON. HTTP or structured responses continue to use an object editor. The editor uses existing Generic Behavior matchers; it does not claim matcher plug-in discovery. Rule enable/disable is not offered because the current schema and runtime have no such behavior. Dynamic response template builder coverage, engine validation, and real dry-run remain incomplete.
- Added a view-model test for editing/duplicating conditions and actions, preserving extension properties, and synchronizing binary response builder settings.
- Launched the canonical Release executable and selected the Rules route via UI Automation; captured and inspected `docs/studio/visual-audit/intermediate/rules-graphical-runtime.png` at 1536 × 1024 on 2026-12-11. The executable loaded `server-demo.json` and `payment-terminal.json`. This verifies route rendering and current composition only; the screenshot is intermediate evidence, not final visual acceptance.

### P19.22.04 validation evidence

| Command | Result |
|---|---|
| `dotnet build src/Apps/SimuKit.Studio/SimuKit.Studio.csproj -c Release` | Passed; 0 warnings, 0 errors. |
| `dotnet test tests/Unit/SimuKit.Studio.Tests/SimuKit.Studio.Tests.csproj -c Release` | Passed; 20 passed, 0 failed, 0 skipped. |
| `dotnet build SimuKit.sln -c Release --no-restore` | Passed; 0 warnings, 0 errors, includes WPF XAML compilation. |
| `dotnet test SimuKit.sln -c Release --no-build --logger "trx;LogFileName=p19.22-rules-screen.trx"` | Passed; 219 passed, 0 failed, 5 environment-dependent skips (224 total across 29 test result files). |
| Standalone Release runtime screenshot | Captured and inspected at 1536 × 1024. Route rendered and loaded the selected profile data; not final visual acceptance. |

### P19.22.05 — State machines and events graphical editor (first slice)

- Replaced the JSON-only state/event placeholder with production WPF editing for states, initial-state selection, typed variables, event declarations, event parameters, and ordered `setVariable`/`setState` actions. Users can add/delete states, variables, events, and event actions; rename state IDs with profile references updated; and inspect rule/event transitions in a draggable state diagram and transition table.
- State, variable, and event edits synchronize to canonical profile JSON and preserve unrelated profile/event/action extension fields. Diagram positions are local view metadata and are not written into portable device profiles. Unguarded rule transitions are represented as transitions from each declared state.
- Added a Studio ViewModel test covering editor load/synchronization, rename reference updates, unknown property retention, variable creation, and transition creation.
- Runtime capture `docs/studio/visual-audit/intermediate/state-event-graph-runtime.png` was taken from the canonical Release WPF executable at 1536 × 1024 and visually inspected. It shows the default `payment-terminal.json` profile and real declared states, variables, and events. The visual result remains materially different from the approved reference and is intermediate evidence only.
- This slice is incomplete: event parameter definitions remain JSON, event actions are table-based, transition conditions are not graphically editable, scheduled events and zoom/pan are absent, and validation is limited to local reference checks rather than full configuration validation. Saving continues through the existing profile Save command; an end-to-end save/reload/simulation test remains outstanding.

### P19.22.05 validation evidence

| Command | Result |
|---|---|
| `dotnet build src/Apps/SimuKit.Studio/SimuKit.Studio.csproj -c Release` | Passed; 0 warnings, 0 errors. |
| `dotnet test tests/Unit/SimuKit.Studio.Tests/SimuKit.Studio.Tests.csproj -c Release` | Passed; 21 passed, 0 failed, 0 skipped. |
| `dotnet restore SimuKit.sln` | Passed. |
| `dotnet build SimuKit.sln -c Release --no-restore` | Passed; 0 warnings, 0 errors. |
| `dotnet test SimuKit.sln -c Release --no-build --logger "trx;LogFileName=p19.22-state-events.trx"` | Passed; 220 passed, 0 failed, 5 environment-dependent skips, 225 total across 29 result files. |
| Standalone Release WPF runtime capture | Captured and inspected at 1536 × 1024; route and production profile data rendered. Visual acceptance remains failed. |

### P19.22.06 — Serial connection diagnostics (partial)

- Added a Studio Core serial diagnostics service backed by the existing centrally managed `System.IO.Ports` package. Physical port enumeration is sorted, distinct and performed off the UI thread.
- Serial Device Editor now exposes physical/virtual mode, port, baud rate, data bits, parity, stop bits and handshake controls. Applying them updates the selected serial profile's canonical JSON while preserving other known and unknown settings.
- Added an explicitly confirmed temporary open/close test for physical endpoints. The command refuses to run while Studio has an active simulation, runs the open operation off the UI thread, releases the temporary handle, and supports cancellation. UI text distinguishes OS enumeration from open success and does not claim bidirectional communication.
- Runtime capture `docs/studio/visual-audit/intermediate/serial-diagnostics-runtime.png` was made from the Release WPF executable at 1536 × 1024. UI Automation refreshed the physical port list; this environment reported 7 ports. No port was opened during capture.
- Remaining: verify opening and bidirectional communication with an operator-provisioned paired endpoint; add provider selection and virtual-mode connection diagnostics; improve serial-specific semantic validation and the visual comparison; test cancellation/resource release during a real endpoint operation. The existing hardware integration test remains skipped because no operator-provisioned loopback pair was configured.

### P19.22.06 validation evidence

| Command | Result |
|---|---|
| `dotnet build src/Apps/SimuKit.Studio/SimuKit.Studio.csproj -c Release` | Passed; 0 warnings, 0 errors. |
| `dotnet test tests/Unit/SimuKit.Studio.Tests/SimuKit.Studio.Tests.csproj -c Release` | Passed; 24 passed, 0 failed, 0 skipped. |
| `dotnet restore SimuKit.sln` | Passed. |
| `dotnet build SimuKit.sln -c Release --no-restore` | Passed; 0 warnings, 0 errors. |
| `dotnet test SimuKit.sln -c Release --no-build --logger "trx;LogFileName=p19.22-final-check.trx"` | Passed; 223 passed, 0 failed, 5 environment-dependent skips, 228 total across 29 result files. |
| Standalone Release WPF runtime capture and OS port refresh | Passed; screen rendered and OS enumeration reported 7 ports. No serial connection test was run. |

### P19.22.02 validation evidence

| Command | Result |
|---|---|
| `dotnet build src/Apps/SimuKit.Studio/SimuKit.Studio.csproj -c Release` | Passed; 0 warnings, 0 errors. |
| `dotnet test tests/Unit/SimuKit.Studio.Tests/SimuKit.Studio.Tests.csproj -c Release` | Passed; 19 passed, 0 failed, 0 skipped. |
| `dotnet test tests/Integration/SimuKit.Studio.IntegrationTests/SimuKit.Studio.IntegrationTests.csproj -c Release` | Passed; 1 passed, 0 failed, 0 skipped. |
| `dotnet test tests/Architecture/SimuKit.ArchitectureTests.csproj -c Release` | Passed; 30 passed, 0 failed, 0 skipped. |
| Standalone Release WPF launch and Protocol Designer screenshot | Passed for route rendering, graphical field tiles, registered adapter choices, sample preview controls and shared dark theme. A full manual create/save/reload workflow remains outstanding. |

### P19.22.15 — Regression run and network test follow-up

- `dotnet restore SimuKit.sln` completed, followed by `dotnet build SimuKit.sln -c Release --no-restore` with 0 warnings and 0 errors.
- Earlier full-suite checkpoints passed 218/223, 219/224, and 220/225. The latest full-suite run after the first state/event and serial diagnostics slices completed with 223 passed, 0 failed, and 5 explicit environment skips (228 tests across 29 result files).
- The 5 skips are environment-dependent: the OS serial loopback requires an operator-provisioned pair; SerialLoom POC requires an explicit trusted-runner opt-in and installed provider; existing-pair POC requires both endpoint environment variables; socat POC requires Linux/macOS; same-session serial+HTTP requires SerialLoom installed and automation enabled. No missing driver test was simulated.
- The earlier interrupted run did not preserve the active test method name. Later runs identified a flaky TCP loopback test that assumed concurrent writes on separate TCP streams would map to exactly two receive envelopes and then selected the client for its reply using that assumption. TCP is a byte stream and may segment/coalesce writes. The test now keeps both connections active while exchanging one request/reply at a time, asserting each connection ID and routing. The focused network suite passed 4/4 and the corrected TCP test passed 12 consecutive focused runs.
- A repeated full run reproduced `RecordingProxyTests.ProxyForwardsBothDirectionsAndRecordsTheForwardedBytes` with an invalid footer checksum. Root cause: `TcpRecordingProxy` cancelled both stream-copy tasks when either side reached EOF, which could cancel the opposite task during a recording write. The proxy now propagates TCP half-close with `Socket.Shutdown(Send)` and waits for the other direction to finish; it cancels the peer only after an error or explicit shutdown. The integration test passed 15 consecutive focused executions.
- Latest `p19.22-final-check.trx` results were parsed from 29 test result files to verify 223 passes, 0 failures, and 5 explicit environment skips; the test command exited successfully.
- Current P19.22.09 registry work was followed by `dotnet build SimuKit.sln -c Release --no-restore` (0 warnings/errors) and a serialized full suite. The latest `p19.22-fault-registry.trx` results were parsed across 29 projects: 236 passed, 0 failed, 5 environment skips, 241 total. Earlier parallel attempts in the same session surfaced timing flakes in the recording proxy and reset trace observation; focused checks passed and the serialized full run passed. The network test investigation above remains valid.

### P19.22.07 — Virtual port pair management (partial)

- Added optional `IVirtualSerialPortManagementCapability` so providers can explicitly report support for pair enumeration, pair creation, reservation, owned deletion, and orphan detection without forcing administrative APIs on every plugin.
- Added Studio provider diagnostics and lifecycle management for OS-visible ports and Studio-acquired/reserved leases. External endpoints remain unowned and untouched on release. The UI confirms provider-owned cleanup and displays unsupported provider features.
- Reproduced a fatal provider refresh when the socat factory rejected its missing executable path. Provider construction and capability enumeration errors are now surfaced as diagnostics instead of escaping the refresh command; the production interaction was re-run successfully.
- Release runtime capture: `docs/studio/visual-audit/intermediate/virtual-port-manager-runtime.png`, 1536 × 1024. UI Automation selected Virtual Ports and refreshed; 3 providers and 7 OS endpoints were reported and Studio remained open. No pair was allocated or released because no configured pair provider was available.
- Remaining: create/reserve/release with a configured real provider, provider-wide pair enumeration and orphan detection only where supported, persisted provider preference, and reference-based visual correction.

| Command | Result |
|---|---|
| `dotnet build src/Apps/SimuKit.Studio/SimuKit.Studio.csproj -c Release --no-restore` | Passed; 0 warnings, 0 errors. |
| `dotnet test tests/Unit/SimuKit.Studio.Tests/SimuKit.Studio.Tests.csproj -c Release --no-build` | Passed; 28 passed, 0 failed, 0 skipped. |

### P19.22.08 — HTTP route request preview (partial)

- The HTTP editor now shows configured rules and the active endpoint, with method, path, request headers/body, response status/headers/body, and duration controls. Full rule conditions and response editing remain in the graphical Rules editor; JSON is retained as an advanced tab.
- Graphical HTTP loopback host/port controls update canonical transport settings, preserve other properties, and reject non-loopback bind addresses.
- `StudioHttpRequestService` sends actual requests only to the active loopback HTTP device in a running session. It bounds request and response bodies to 1 MiB, headers to 32 entries, and request time to 10 seconds. It does not evaluate rules offline or open a temporary endpoint.
- A Release UI Automation run started the real payment-terminal simulation, sent `GET /api/status`, and displayed `200 OK`, the response body/headers, and 54 ms duration. Latest capture: `docs/studio/visual-audit/intermediate/http-request-runtime.png` (1536 × 1024). The process and simulation were shut down afterward.
- Comparison with `design/SimuKit-Studio/Previews/HttpEditor.png` confirms visual fidelity is still failed: reference listener settings and routes occupy the left column; a selected-route inspector and endpoint preview occupy the right. The current production screen has a full-width endpoint row and route list/request-response split, and does not yet expose the selected route's conditions/response in that screen.
- Remaining: graphical route configuration, richer body/header/parameter matchers, route-match diagnostics, real-endpoint cancellation/failure tests, and reference-based visual correction.

| Command | Result |
|---|---|
| `dotnet build src/Apps/SimuKit.Studio/SimuKit.Studio.csproj -c Release --no-restore` | Passed; 0 warnings, 0 errors. |
| `dotnet test tests/Unit/SimuKit.Studio.Tests/SimuKit.Studio.Tests.csproj -c Release` | Passed; 34 passed, 0 failed, 0 skipped. |
| Production WPF request against active HTTP simulation | Passed; actual `GET /api/status` returned 200. |

### P19.22.09 — Runtime fault activation and history (partial)

- Added separate Activate and Clear runtime commands for existing profile-declared faults. They call the simulation controller and never change the saved profile definition. Fault-related session trace records appear in a virtualized, bounded history table.
- Production verification activated and cleared `slow-payment` in the running payment-terminal session, confirmed the persisted definition remained enabled in profile JSON, and displayed both `FaultEnabled` and `FaultDisabled` trace records. Capture: `docs/studio/visual-audit/intermediate/fault-runtime-runtime.png`.
- Added public `IFaultInjectionStrategy`, `FaultContext`, and `FaultDecision` contracts. Reference fault strategies are now registered through `ReferencePlugins`; the engine resolves them before creating transport adapters, runs deterministic trigger selection, applies delay through the existing scheduler, checks disconnect support, bounds returned envelope counts, and disposes strategy instances with the device runtime. Built-in setting validation occurs during strategy construction. Custom strategies follow the same registry contract.
- Added profile fault definition add/edit/delete with registry-backed strategy selection, saved enabled state, rule/occurrence/probability triggers, and typed settings for built-in delay/corrupt/fragment strategies. Canonical JSON synchronization validates edits and preserves unknown fault/action/trigger fields. Profile reload and deletion are covered by ViewModel tests. Runtime commands remain session-only. Advanced strategy settings JSON remains for custom plugin configuration until schema-driven forms are connected.
- Fresh Release capture: `docs/studio/visual-audit/intermediate/fault-profile-editor.png`, 1536 × 1024. Comparison with `design/SimuKit-Studio/Previews/FaultInjection.png` confirms a material composition/data-density difference; visual status remains Failed. Profile selection supplies the target device; cross-device target editing, custom schema forms, counter reset, and per-fault execution detail remain outstanding. Current disconnect support remains diagnostic only because no transport executes disconnect requests.

| Command | Result |
|---|---|
| `dotnet build src/Apps/SimuKit.Studio/SimuKit.Studio.csproj -c Release --no-restore` | Passed after current XAML and ViewModel changes; 0 warnings, 0 errors. |
| `dotnet test tests/Unit/SimuKit.Studio.Tests/SimuKit.Studio.Tests.csproj -c Release` | Passed; 36 passed, 0 failed, 0 skipped. |
| Production WPF runtime activation/clear | Passed; runtime fault was cleared and fault trace history updated. The unit test verifies clear does not modify profile JSON. |
| Production WPF profile fault editor | Route rendered and profile definition loaded at 1536 × 1024; screenshot `docs/studio/visual-audit/intermediate/fault-profile-editor.png`. Manual create/edit/delete through UI Automation was not performed; ViewModel tests cover profile sync, unknown-field preservation, validation, reload, and deletion. |
| `dotnet test tests/Unit/SimuKit.ReferencePlugins.Tests/SimuKit.ReferencePlugins.Tests.csproj -c Release` | Passed; 23 passed, 0 failed, 0 skipped. Includes registry resolution, strategy result, and invalid setting rejection. |
| `dotnet build SimuKit.sln -c Release` | Passed after fault strategy integration; 0 warnings, 0 errors. |
| `dotnet test SimuKit.sln -c Release --no-build -m:1 --logger 'trx;LogFileName=p19.22-fault-registry.trx'` | Passed across 29 result files; 236 passed, 0 failed, 5 environment-dependent skips, 241 total. Two earlier parallel runs exposed transient timing failures in the recording proxy and delayed-send trace assertion; focused reruns passed and the serialized full run completed cleanly. Aggregate TRX counts were parsed from the run's result files. |
| Latest `dotnet build SimuKit.sln -c Release --no-restore` | Passed after fault editor changes; 0 warnings, 0 errors. |
| Latest `dotnet test SimuKit.sln -c Release --no-build -m:1 --logger 'trx;LogFileName=p19.22-fault-editor-final.trx'` | Passed across 29 result files; 237 passed, 0 failed, 5 environment-dependent skips, 242 total. The aggregate was parsed from TRX counters. |

### P19.22.10 — Test report import and export (partial)

- Added `StudioTestReport` and `StudioReportService` in Studio Core. The adapter creates sanitized runtime reports, converts local scenario results without scenario variable values, imports versioned SimuKit JSON and JUnit XML as data, and exports JSON, HTML, and JUnit XML. It bounds imports to 10 MiB/20,000 cases, rejects duplicate JSON properties and XML DTDs, HTML-escapes imported content, and writes exports using a temporary sibling file followed by replacement.
- Test Sessions now offers report import/export, format selection, report provenance/outcome/device display, case search and a virtualized result table. The existing `Workspace.ReportJson` one-way binding is preserved. Runtime summary metadata refreshes with the selected session.
- Replaced the JSON-first layout with the reference hierarchy: derived pass/duration/message cards, test results and bounded execution timeline at left, assertion inspector and format-specific export at right, plus advanced JSON/diagnostics. Added truthful empty states, green/red result state styling, and only enable live-trace navigation when the current runtime report is selected. Unit tests cover selected-report KPI/filter updates and live-trace availability.
- No reporting framework/public plugin contract changed. The adapter is in Studio Core and uses existing engine/scenario report data.
- Fresh production Release captures are `docs/studio/visual-audit/intermediate/test-sessions-report-runtime.png` (empty) and `docs/studio/visual-audit/intermediate/test-sessions-imported-tests-runtime.png` (populated), each 1536 × 1024. The populated UIA run imported a JUnit file converted from the actual Studio test runner TRX (45 test results), displayed 45/45 passed, and exported the selected report through the production Save dialog; the JSON file parsed with all 45 cases. The UI explicitly reported that no tests were executed during import. The screenshots were inspected against `TestSessions.png`; remaining data/state differences are documented in `docs/studio/visual-audit/visual-gap-analysis.md`.

| Command | Result |
|---|---|
| `dotnet test tests/Unit/SimuKit.Studio.Tests/SimuKit.Studio.Tests.csproj -c Release` | Passed; 45 passed, 0 failed, 0 skipped. Report tests cover JSON round-trip/provenance, safe HTML, JUnit result mapping and DTD rejection, scenario conversion with variable-value omission, duplicate properties and size bounds, atomic UTF-8 replacement, WorkspaceViewModel JSON/HTML/JUnit export commands, selected-report KPI/filter state, and live-trace selection. |
| `dotnet build src/Apps/SimuKit.Studio/SimuKit.Studio.csproj -c Release` | Passed; 0 warnings, 0 errors. |
| `dotnet build SimuKit.sln -c Release` | Passed; 0 warnings, 0 errors. |
| `dotnet test SimuKit.sln -c Release --no-build -m:1 --logger 'trx;LogFileName=p19.22-test-sessions-verified.trx'` | Passed; 246 passed, 0 failed, 5 explicit environment/provider skips, 251 total across 29 project result files. TRX outcomes were parsed. Network and server integration projects completed in this serialized run. |
| Production Test Sessions UI Automation | Passed; imported genuine test-run outcomes as JUnit data, showed 45/45, exported JSON through the production dialog, and validated the 45-case file. No execution was triggered. |

### P19.22.11 — Communication trace management (partial)

- Reworked `Views/LogsTracesView.xaml` into a reference-based KPI and two-column layout with a virtualized trace table, metadata inspector, and capture settings. The screen includes session/device/direction/kind filters, metadata search, pause/resume, auto-scroll, JSON/CSV/plain-text export, and separate commands for clearing only the display or confirmed in-memory simulator trace history.
- Added `StudioTraceExportService` for metadata-only exports, with 20,000-row, 10 MiB output, and per-field length bounds; exports are written through an atomic temporary sibling. Added engine `SimulationSession.ClearTraceHistory()` that clears entries/drop count and keeps sequence IDs monotonic.
- Extended `IStudioSimulationController` with `ClearTraceHistory()` and `IStudioDialogs` with compatible default export/confirmation methods. This is a Studio-facing contract extension; it does not change plugin contracts. Persisted recording files are not managed or deleted by the screen.
- Studio trace data intentionally excludes payload bytes. Direction is inferred from trace kind strings; it is not a transport-level guarantee. HEX/ASCII payload representation, decoded protocol fields, raw-binary export, and recording file management remain unsupported because Studio does not retain/connect those payload-bearing captures. The UI states this limit.
- Fresh Release runtime screenshot: `docs/studio/visual-audit/intermediate/logs-traces-functional-runtime.png` (1536 × 1024); visual findings are recorded in `docs/studio/visual-audit/visual-gap-analysis.md`. On first runtime launch, WPF raised an unhandled two-way binding exception on the read-only inspector property. The binding was changed to one-way; the subsequent Release launch rendered and was captured. Trace action UI automation against a populated live session was not performed.
- The latest serialized full solution regression run was re-executed after the trace changes. TRX aggregation across 29 project results: 250 passed, 0 failed, and 5 NotExecuted environment/provider skips (255 total). The server integration project took 23 seconds and completed; the test run returned a final result.

| Command | Result |
|---|---|
| `dotnet build src/Apps/SimuKit.Studio/SimuKit.Studio.csproj -c Release` | Passed after WPF binding correction; 0 warnings, 0 errors. |
| `dotnet test tests/Unit/SimuKit.Studio.Tests/SimuKit.Studio.Tests.csproj -c Release` | Passed; 48 passed, 0 failed, 0 skipped. Added trace filtering/display-clear and export-format/atomic-write checks. |
| `dotnet test tests/Integration/SimuKit.Engine.IntegrationTests/SimuKit.Engine.IntegrationTests.csproj -c Release --filter FullyQualifiedName~ClearTraceHistoryRetainsMonotonicSequence` | Passed; 1 passed, 0 failed, 0 skipped. |
| `dotnet build SimuKit.sln -c Release --no-restore` | Passed; 0 warnings, 0 errors. |
| `dotnet test SimuKit.sln -c Release --no-build -m:1 --logger 'trx;LogFileName=p19.22-traces-verified.trx'` | Passed; 250 passed, 0 failed, 5 environment/provider skips, 255 total across 29 projects. Parsed individual TRX outcomes; skips were OS serial pair, opt-in SerialLoom, preconfigured existing pair, socat/Linux, and SerialLoom combined-session requirements. |
| Production WPF Release launch and trace screen capture | Passed after binding correction; 1536 × 1024 window. The empty trace route rendered with production controls. |

### Remaining P19.22 work

- Complete shared theme/shell review against the supplied title/menu/navigation and finish Dashboard visual corrections; correct remaining Rules screen differences including matcher discovery, dynamic response forms and dry-run.
- Complete graphical protocol framing/checksum parameter forms, packet structure offset visualization, and a manual create/save/reload/use-in-simulation workflow; complete the state/event graphical editor (scheduled events, typed parameter/action forms, editable transition conditions, full validation and save/reload/runtime checks); complete serial communication/provider tests and virtual-pair management; complete HTTP route editing/validation; finish fault schema-driven settings, counter reset and detailed history; exercise Test Sessions file dialogs against real report data and compare a populated run; complete any remaining reporting workflows; finish payload-bearing trace capture, decoded inspection and persisted recording management; and implement persistent settings.
- Correct and recapture all 16 production screens after final theme changes; final comparisons and user acceptance remain outstanding.
- Add feature tests for remaining capabilities and rerun regression after those changes. The current full-suite checkpoint is recorded above; the earlier network and recording test issues have been isolated and corrected.
