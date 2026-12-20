# Implementation status

- Advanced generic protocol request — dynamic packet and composite framing slices (2026-12-20): extended backward-compatible `protocol.packet` with sequential, relative, end-relative and bounded final payload-sized fields; payload-derived length generation; checksum placement; and named request/response/bidirectional layouts selected by discriminators. Added `framing.composite` for bounded control bytes and delegated frame definitions with markers, priorities, partial input and recovery. Updated schemas, docs, ADRs and protocol editor controls/preview. Validation: Reference plugin tests 30/30, Configuration tests 11/11, canonical Studio Release build 0 warnings/errors, and `git diff --check` passed. The Protocol Designer production route capture was regenerated and inspected. Phase 1 remains incomplete: optional/conditional fields, general dependency expressions, dynamic checksum coverage and dedicated graphical named-layout/composite editors are missing. Phase 2 has optional machine-readable ownership declarations and pre-endpoint overlap validation for adapters that implement the contract; undeclared third-party adapters remain unverifiable. Phase 3 has per-connection ACK/NAK runtime and profile command routing, but lacks general transition graphs and payload-based correlation mapping. Generic SDK invocation contracts/runtime are implemented with injected fault strategies; native bridge generation and graphical SDK tools remain open. No CRT-288 header/spec or vendor ABI evidence was found in reviewed repository paths, so CRT-288 serial/USB compatibility and hardware validation remain blocked; no compatibility claim is made.
- Advanced generic protocol/native SDK request audit (2026-12-20): recorded baseline reusable packet, framing, Studio preview, handshake, SDK and CRT-288 evidence in [advanced-protocols-capability-audit.md](advanced-protocols-capability-audit.md). The audit now distinguishes baseline gaps from the packet/framing work completed above. Model-specific command values, wire variant, serial settings and native ABI cannot be verified without authoritative CRT-288 source materials.
- Advanced protocol regression verification (2026-12-20): focused validations passed (Reference 30/30, Configuration 11/11, Studio ViewModel 99/99, Protocol Designer route 1/1). Corrected the timing-sensitive trace test to assert monotonic sequence from the post-clear snapshot; Engine integration tests passed 18/18. `dotnet build SimuKit.Headless.slnf -c Release --no-restore -m:1 -v:q` passed with 0 warnings/errors. A complete `dotnet test SimuKit.Headless.slnf -c Release --no-build -m:1 -v:minimal` rerun passed all included suites with 0 failures; prerequisite skips were serial integration 1, Testing integration 1, virtual-port POC 3, and Docker container smoke 1. An earlier quiet invocation returned a nonzero exit despite no failure being reported in captured output; the verbose rerun completed successfully. Studio desktop suite passed 40/40. The Protocol Designer production route test was rerun after restoring other screenshot artifacts and passed 1/1.
- Generic communication-session runtime slice (2026-12-20): added `CommunicationSessionCoordinator` with connection/correlation-scoped ACK/NAK waits, bounded retransmission and timeout using injected `TimeProvider`, explicit cancellation, reset, and bounded cached response replay. Each active Simulator runtime owns a coordinator. `SimulatorInstance` sends protocol-encoded requests through configured framing and the transport outbox. Profiles specify decoded ACK/NAK commands, timeout, retry count and pending-exchange bounds; the receive path routes those outcomes to the oldest pending exchange on the same transport connection. Simulator reset and stop clear pending sessions. Engine unit tests passed 13/13; integration tests passed 19/19, including automatic ACK and NAK routing. Configuration tests passed 11/11 with settings load coverage. General transition graphs, payload-based correlation matching and graphical session editing remain open; Phase 3 is incomplete.
- Outbox generation reset wakeup (2026-12-20): fixed a race where delayed sends could remain asleep after Simulator reset if the fake clock advanced before the scheduler registered its timer. Generation changes now wake the scheduler, which drops stale-generation entries immediately. The focused reset integration test passed and the full Engine integration suite passed 19/19.
- Wire-byte ownership validation (2026-12-20): added optional `IWireByteOwnership` and `WireByteRole` contracts. Packet codec reports generated length and checksum bytes and accepts explicit header/marker field roles; reference length-prefix, escaped-delimiter and composite framers report their roles. Engine rejects overlaps before endpoint startup when both selected adapters declare ownership. Reference tests passed 30/30, Configuration tests 11/11 and Engine integration tests 20/20, including startup rejection before transport start. Third-party adapters without the optional declaration remain unverifiable.
- Generic SDK invocation contracts and runtime (2026-12-20): added portable typed SDK values, input/output arguments, function invocation correlation/timeout/logical handles, results/error codes, and optional `ISdkInvocationAdapter`/factory contracts. Bounds: 256 arguments, 16 MiB byte values, 1 MiB strings, 1,024 connection scopes by default and ten-minute timeout maximum. Engine `SdkInvocationRuntime` manages logical handles, serializes calls per connection, enforces `TimeProvider` timeouts, retains bounded metadata-only history and accepts up to 16 injected strategies for continue/delay/synthetic-error faults. Native pointers and ABI types are excluded. Added deterministic timeout/cancellation and fault strategy tests. Abstractions tests passed 7/7; Engine tests passed 14/14; canonical Studio Release build passed with 0 warnings/errors. Profile-driven fault selection and native bridge generation remain open.

- P19.23 canonical desktop project identity (2026-12-17): promoted the Avalonia desktop implementation to `src/Apps/SimuKit.Studio/SimuKit.Studio.csproj`, assembly `SimuKit.Studio`, and namespace root `SimuKit.Studio`; moved the former WPF app to the explicitly named `SimuKit.Studio.Wpf.Reference` project. Renamed Avalonia-specific Studio contract and desktop test assemblies/namespaces to framework-neutral Studio names, updated solution/filter and project references, and removed the toolkit name from the user-facing shell footer. Updated current architecture guidance while retaining toolkit names in technical migration records. `dotnet restore SimuKit.sln --disable-parallel` passed; full Release solution build passed with 0 warnings/errors; full solution tests passed with 0 failures and 5 existing hardware/provider prerequisite skips (Architecture 31/31; Studio desktop UI 35/35). The earlier rename test run exposed stale companion binaries and WPF-specific architecture checks at the canonical path; those were corrected and the full suite passed on rerun.
- HTTP receive cancellation shutdown fix (2026-12-17): the HTTP transport now completes its bounded ingress channel when the receiver token is canceled, and the iterator drains only until it observes cancellation before ending normally. This avoids `ChannelReader.ReadAllAsync(token)` throwing the expected `OperationCanceledException` on device/session stop, which could appear as a debugger break despite being handled by the engine. Added `HttpReceiveCancellationCompletesChannelWithoutThrowing`; focused HTTP test passed 1/1. Full Windows Release solution build passed with 0 warnings/errors; the full solution test run passed on rerun with 0 failures and 5 existing serial/virtual-port prerequisite skips. One earlier full run had a transient existing Fault Injection route assertion; that route passed focused and in the subsequent full run. Docs/JSON validation passed for 13 Markdown files; `git diff --check` found no whitespace errors (line-ending normalization warnings only).
- P19.23 device profile import to workspace (2026-12-17): added an Avalonia device-profile JSON picker and Devices route import command. The importer bounds file size, requires a JSON object with device ID and transport plugin, rejects duplicate IDs, selects a collision-free workspace filename without overwriting existing files, stages the copied profile and workspace reference, and explains that Save writes the copy. The external source remains unchanged. `ImportDeviceProfileCopiesIntoWorkspaceOnSave` passed with a preexisting filename collision; the Devices production route test verifies the visible command binding and refreshed 1536 × 1024 screenshot was inspected. Full Windows Release solution build passed with 0 warnings/errors; `dotnet test SimuKit.sln -c Release --no-build -m:1` completed with 0 failures and 5 existing serial/virtual-port prerequisite skips (85 Studio ViewModel tests, 35 Avalonia tests, Studio integration 2/2; Server integration 6/6). Documentation/JSON validation passed for 13 Markdown files and `git diff --check` reported no whitespace errors. Native file picker interaction and visual acceptance remain open; Devices reference comparisons are stale after the lifecycle and import controls.
- P19.23 per-device lifecycle controls (2026-12-17): added engine and Studio service operations to start/stop one enabled device inside a live session. A selected-device start can create a workspace session with only that device active; independent startup validates profiles before endpoint allocation, failures roll back the selected runtime, stopping releases its resources, and restarting creates fresh state while peers remain active. The production Devices route now binds Start selected device and Stop selected device to those services and shows active counts/endpoints from runtime snapshots. Engine integration tests passed 16/16; Studio integration tests passed 2/2; Studio ViewModel tests passed 84/84; Avalonia UI tests passed 35/35. Full Windows Release solution build passed with 0 warnings/errors; `dotnet test SimuKit.sln -c Release --no-build -m:1` completed with 0 failures and 5 existing serial/virtual-port prerequisite skips (including the real Server container smoke, 6/6 passed). After cancellation-path hardening, the headless Release build passed and Engine/Studio integration suites plus the Devices production route passed again. The fresh production Devices screenshot was visually inspected; reference comparison artifacts predate the new controls and are marked stale in `visual-review.md`. Native-window visual acceptance remains open.
- P19.23 active HTTP endpoint selection correction (2026-12-17): changing the selected HTTP profile now retargets the endpoint display and actual-request device to that profile's active runtime endpoint; switching to a non-HTTP profile clears the stale HTTP target. Session updates also prefer the selected HTTP profile. Added `SelectingHttpProfileUpdatesActiveEndpointTarget`, which reproduced the stale first-device endpoint before the fix and passed afterward. Studio ViewModel tests passed 84/84; `dotnet build SimuKit.Headless.slnf -c Release --no-restore -m:1 -v:q` passed with 0 warnings/errors. Avalonia screenshot was not refreshed because the visual layout did not change. Visual acceptance remains open; the later full-suite Server smoke passed 6/6 as recorded above.
- P19.23 scheduled behavior events and desktop startup (2026-12-16): implemented bounded delayed event scheduling through the serialized device actor, reset-generation suppression and deterministic disposal. The production State/Event editor exposes the schedule action; its rendered route test verifies event ID, parameter JSON and delay persist. Windows Avalonia Release launch exposed a responsive `SimuKit Studio` main window. Refreshed the State Designer production capture and reference comparisons after matching the subtitle to manual and scheduled events. `dotnet build SimuKit.Headless.slnf -c Release --no-restore -m:1 -v:q` passed with 0 warnings/errors; Avalonia tests passed 35/35; in-memory integration tests passed 8/8; the solution suite excluding `DockerContainerSmokeTests` passed 331 tests with 5 existing OS/virtual-port skips. An unfiltered solution test run stalled in `DockerContainerSmokeTests.PublishedContainerServesAuthenticatedManagementApi`; the 45-second hang collector aborted that host after collecting a dump, so the container smoke result is unresolved. Documentation/JSON validation passed for 13 Markdown files; `git diff --check` found no whitespace errors (line-ending notices only). Native runtime startup is verified; user visual acceptance remains open.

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
| `dotnet clean src/Apps/SimuKit.Studio.Wpf.Reference/SimuKit.Studio.Wpf.Reference.csproj` | Passed, 0 warnings/errors. |
| `dotnet restore SimuKit.sln` | Passed; 60 projects restored or already up to date. |
| `dotnet build SimuKit.sln -c Release --no-restore` | Passed, 0 warnings/errors; includes the canonical WPF Studio. |
| `dotnet test tests/Architecture/SimuKit.ArchitectureTests.csproj -c Release` | Passed, 29 passed, 0 failed, 0 skipped. Assertions now recognize the production Dashboard UserControl and exclude the immutable design prototype from production WPF project discovery; they also verify the prototype is not in the solution. |
| `dotnet test tests/Unit/SimuKit.Studio.Tests/SimuKit.Studio.Tests.csproj -c Release --no-restore` | Passed, 7 passed, 0 failed, 0 skipped. |
| `dotnet test tests/Integration/SimuKit.Studio.IntegrationTests/SimuKit.Studio.IntegrationTests.csproj -c Release --no-restore` | Passed, 1 passed, 0 failed, 0 skipped. |
| `dotnet test SimuKit.sln -c Release --no-build` | Started; Studio tests passed in the run, but the overall run was manually interrupted after it remained active for over two minutes in `SimuKit.Network.IntegrationTests` (testhost role `client`, loopback endpoint `127.0.0.1:64396`). The suite did not report a failure or completion summary, so full-solution test status is incomplete. |
| Production WPF launch and screenshot | Passed; active window process path was under `src/Apps/SimuKit.Studio.Wpf.Reference/bin/Debug/net10.0-windows/`. |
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
| `dotnet build src/Apps/SimuKit.Studio.Wpf.Reference/SimuKit.Studio.Wpf.Reference.csproj -c Debug` | Passed, 0 warnings/errors. |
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

- Launched the production WPF reference project from `src/Apps/SimuKit.Studio.Wpf.Reference/bin/Debug/net10.0-windows/SimuKit.Studio.Wpf.Reference.exe`, outside Visual Studio's debugger, and freshly captured all 16 routes at 1536 × 1024 and 96 DPI. Captures are in `docs/studio/visual-audit/before/`.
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
| `dotnet build src/Apps/SimuKit.Studio.Wpf.Reference/SimuKit.Studio.Wpf.Reference.csproj -c Release` | Passed; 0 warnings, 0 errors. |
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
| `dotnet build src/Apps/SimuKit.Studio.Wpf.Reference/SimuKit.Studio.Wpf.Reference.csproj -c Release` | Passed; 0 warnings, 0 errors. |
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
| `dotnet build src/Apps/SimuKit.Studio.Wpf.Reference/SimuKit.Studio.Wpf.Reference.csproj -c Release` | Passed; 0 warnings, 0 errors. |
| `dotnet test tests/Unit/SimuKit.Studio.Tests/SimuKit.Studio.Tests.csproj -c Release` | Passed; 24 passed, 0 failed, 0 skipped. |
| `dotnet restore SimuKit.sln` | Passed. |
| `dotnet build SimuKit.sln -c Release --no-restore` | Passed; 0 warnings, 0 errors. |
| `dotnet test SimuKit.sln -c Release --no-build --logger "trx;LogFileName=p19.22-final-check.trx"` | Passed; 223 passed, 0 failed, 5 environment-dependent skips, 228 total across 29 result files. |
| Standalone Release WPF runtime capture and OS port refresh | Passed; screen rendered and OS enumeration reported 7 ports. No serial connection test was run. |

### P19.22.02 validation evidence

| Command | Result |
|---|---|
| `dotnet build src/Apps/SimuKit.Studio.Wpf.Reference/SimuKit.Studio.Wpf.Reference.csproj -c Release` | Passed; 0 warnings, 0 errors. |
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
| `dotnet build src/Apps/SimuKit.Studio.Wpf.Reference/SimuKit.Studio.Wpf.Reference.csproj -c Release --no-restore` | Passed; 0 warnings, 0 errors. |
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
| `dotnet build src/Apps/SimuKit.Studio.Wpf.Reference/SimuKit.Studio.Wpf.Reference.csproj -c Release --no-restore` | Passed; 0 warnings, 0 errors. |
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
| `dotnet build src/Apps/SimuKit.Studio.Wpf.Reference/SimuKit.Studio.Wpf.Reference.csproj -c Release --no-restore` | Passed after current XAML and ViewModel changes; 0 warnings, 0 errors. |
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
| `dotnet build src/Apps/SimuKit.Studio.Wpf.Reference/SimuKit.Studio.Wpf.Reference.csproj -c Release` | Passed; 0 warnings, 0 errors. |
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
| `dotnet build src/Apps/SimuKit.Studio.Wpf.Reference/SimuKit.Studio.Wpf.Reference.csproj -c Release` | Passed after WPF binding correction; 0 warnings, 0 errors. |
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

## P19.23 — Avalonia and plugin-based UI transition

### Milestone 1 — Shell and Dashboard (implementation in progress; visual acceptance pending)

- Preserved the existing WPF application and its work while introducing the canonical Avalonia migration host in `src/Apps/SimuKit.Studio`. Extracted portable Studio plugin/publisher services into `src/Apps/SimuKit.Studio.Hosting`; shared ViewModels and production `Studio.Core` services remain the source of application state and actions.
- Added a portable Avalonia controls/theme project, custom title/menu shell, navigation rail, dashboard, KPI cards, workspace-driven device inventory, communication monitor, event control and runtime fault controls. Non-Dashboard destinations remain inactive until their migration milestones.
- Added an Avalonia headless render/runtime test that starts the actual demo HTTP simulation, issues `GET /api/status`, verifies the response and captures the production Dashboard.
- The native Windows launch opens `profiles/server-demo.json` without starting a session. This behavior was captured separately from the headless active-session rendering.
- Review evidence: `docs/studio/avalonia-migration/visual-review.md`; screenshots in `docs/studio/avalonia-migration/screenshots/`; reference/production comparison and overlay in `docs/studio/avalonia-migration/comparisons/`.
- Initial milestone 1 visual audit found a purple selected device row and a gray disabled event selector. Those shared-theme defects were corrected in the checkpoint below; layout and density differences remain. User visual acceptance is pending.
- Functional status: Dashboard's visible active simulation, event, and runtime fault actions bind to production ViewModel commands. Other navigation entries are future destinations and intentionally do not claim functional completion.
- Automated and runtime status at this checkpoint: the Avalonia project builds cleanly and its headless production runtime test passes. Final Release build succeeded with 0 warnings/errors. `dotnet test SimuKit.Headless.slnf -c Release --no-build -m:1` completed with 203 passed, 0 failed, and 5 explicit environment/provider skips (208 total, 28 project result files). The Windows `dotnet test SimuKit.sln -c Release --no-build -m:1` completed with 252 passed, 0 failed, and 5 explicit environment/provider skips (257 total, 30 project result files). The skip outcomes were parsed from the TRX files. WPF Studio's 48 tests passed; Avalonia's runtime rendering test passed. The network and server integration test projects both completed in this run.
- Build/test commands: `dotnet restore SimuKit.sln`; `dotnet build SimuKit.sln -c Release --no-restore`; `dotnet test SimuKit.Headless.slnf -c Release --no-build -m:1 --logger 'trx;LogFileName=p19.23-m1-headless.trx'`; `dotnet test SimuKit.sln -c Release --no-build -m:1 --logger 'trx;LogFileName=p19.23-m1-full.trx'`. TRX files are under each project's `TestResults` directory.
- Production launch command: `dotnet run --project src/Apps/SimuKit.Studio/SimuKit.Studio.csproj -c Release`.

#### Dashboard theme correction checkpoint (2026-12-11)

- Corrected Fluent theme selection to request the Dark variant with the approved blue `#1478F2` accent and Studio panel `#1B2431` region color. Removed the unavailable event selector from the no-event state and clarified its empty message. This replaces the earlier purple-selection/gray-disabled-selector observation above.
- Built and launched the production Avalonia executable again. Fresh native Windows screenshot: `docs/studio/avalonia-migration/screenshots/dashboard-windows-runtime.png` (1536 × 1024). The headless active-session screenshot was regenerated by the Avalonia test. Updated reference-left/production-right comparison and overlay are at `docs/studio/avalonia-migration/comparisons/`.
- The selected row and active input surfaces now use the dark blue/charcoal palette. The shell width and content inset were measured against the reference and corrected; the active communication panel now sizes to its displayed content rather than filling unused viewport height. Visual fidelity remains **In progress**: trace data density, one actual HTTP device versus the three reference samples, and inline quick runtime fault/device-state presentation remain. User visual acceptance is pending.
- `dotnet build SimuKit.sln -c Release --no-restore` passed with 0 warnings/errors after the theme changes. `dotnet test SimuKit.Headless.slnf -c Release --no-build -m:1 --logger 'trx;LogFileName=p19.23-m1-theme-headless.trx'` passed 203, failed 0, with 5 explicit hardware/provider skips (208 total, 28 project results). `dotnet test SimuKit.sln -c Release --no-build -m:1 --logger 'trx;LogFileName=p19.23-m1-theme-full.trx'` passed 252, failed 0, with 5 explicit hardware/provider skips (257 total, 30 project results). Both server/network integration results completed; Avalonia render test passed. TRX outcomes were parsed. `git diff --check` passed; Git emitted only existing LF-to-CRLF working-tree warnings.
- After the subsequent spacing and monitor-sizing correction, `dotnet build SimuKit.sln -c Release --no-restore` again passed with 0 warnings/errors. `dotnet test SimuKit.Headless.slnf -c Release --no-build -m:1 --logger 'trx;LogFileName=p19.23-m1-layout-headless.trx'` passed 203, failed 0, 5 explicit skips (208 total, 28 project result files). `dotnet test SimuKit.sln -c Release --no-build -m:1 --logger 'trx;LogFileName=p19.23-m1-layout-full.trx'` passed 252, failed 0, 5 explicit skips (257 total, 30 project result files). The serialized server/network integration projects completed. The native screenshot and side-by-side comparison were recaptured from the rebuilt Windows executable at 1536 × 1024.

The migration roadmap is in `docs/studio/avalonia-migration/roadmap.md`. The user directed work to proceed after the Dashboard comparison; that is permission to continue implementation, not final visual acceptance.

### Milestone 2 — UI extension infrastructure (in progress)

- Added the portable `SimuKit.Studio.Extensions` contracts for editor descriptors, contributions, validation, commit results and isolated document sessions. Added host-controlled JSON draft editing with size/root validation, JSON Pointer property updates, invalid-draft recovery, validation-before-commit and revision conflict handling.
- Added Avalonia-only presenter contracts and deterministic catalogs. Contribution ordering uses explicit order and ordinal stable IDs; duplicate IDs and orphan presenters are rejected. The presenter catalog now constructs either the registered graphical view or a working advanced JSON fallback for known editors without a presenter; unknown editor IDs fail explicitly.
- Added the optional `IStudioEditorSchemaContribution` contract. The Avalonia fallback creates controls recursively through object schemas for supported scalar properties (string, integer, number, boolean, enum), preserves enum JSON types, displays schema defaults without adding absent values until edited, enforces numeric min/max and string min/max length at edit time, and synchronizes them with advanced JSON through the same isolated session. String arrays have add/remove controls, min/max item count, item length and `uniqueItems` validation. Arrays of objects have add/remove rows with scalar child fields, defaults, enum typing, and scalar constraints. Complex nested item schemas and unsupported values remain in JSON and are preserved. JSON Pointer edits create missing object parents, traverse existing canonical array indices, and reject invalid indices or scalar parents. The fallback closes its session and detaches handlers when removed from the visual tree.
- Registered the built-in Serial contribution and activated the Avalonia Serial navigation route. It uses the production workspace ViewModel, serial diagnostics/provider services, actual loaded profile data, and a cancellable confirmation before temporarily opening a serial endpoint.
- The built-in Serial route is now resolved through the contribution and Avalonia presenter catalogs in both production DI and standalone/headless shell construction. The presenter receives a host-created, isolated document session; the view disposes it when detached and creates a replacement when profiles change. Pending graphical serial fields are applied to the JSON draft, host validation runs before commit, revision checks guard commits, and the existing workspace save service remains the atomic disk boundary. Invalid JSON stays visible and blocks commit without replacing the session's last valid draft. Settings are checked for supported port mode, baud/data bits and serial options while unknown fields are retained.
- Added a headless end-to-end test that saves a changed baud rate through the session and atomic WorkspaceStore path, verifies unknown root and transport settings survive, then verifies malformed JSON does not change the saved profile.
- Added a headless runtime render test loading `profiles/simulator.json`, selecting the actual `cash-acceptor.json` profile, navigating to Serial and capturing `docs/studio/avalonia-migration/screenshots/serial-editor-headless.png` at 1536 × 1024. Fresh comparison artifacts are `docs/studio/avalonia-migration/comparisons/serial-editor-side-by-side.png` (approved reference left, production right) and `serial-editor-overlay.png`. Inspection found substantial layout/content differences: the reference has transport settings and virtual endpoint/configuration previews in a two-column layout; the Avalonia route has a profile/provider summary and a wide endpoint settings panel, with substantial unused space. This is runtime evidence, not visual acceptance.
- Contract/session tests: `dotnet test tests/Unit/SimuKit.Studio.Tests/SimuKit.Studio.Tests.csproj -c Release --no-restore` passed 56/56, including cancellation during validation, serialized commit lifecycle and Serial draft validation. Latest Avalonia UI tests passed 5/5; the schema form test verifies graphical-to-JSON and JSON-to-graphical synchronization while retaining unknown properties. Production host build passed with 0 warnings/errors.
- Remaining milestone 2 work: third-party companion loading and lifecycle are covered by the trusted-manifest checkpoint below; independent external package-consumer compatibility is still unverified. The schema-driven fallback preserves but does not graphically edit nested arrays and unsupported schema constructs. Broader UI extensions and editor coverage remain incomplete. Milestone 2 is not complete.
- Latest validation after catalog-routed Serial presenter integration: `dotnet build src/Apps/SimuKit.Studio/SimuKit.Studio.csproj -c Release --no-restore` passed with 0 warnings/errors; desktop UI tests passed 4/4. `dotnet build SimuKit.sln -c Release --no-restore` passed with 0 warnings/errors. `dotnet test SimuKit.sln -c Release --no-build -m:1` finished successfully with no failures; Serial Hardware and four virtual-port/provider tests were explicitly skipped (5 total), while Server integration completed in 21 seconds. Previous parsed full-run totals were 263 passed and 5 skips across 30 projects; this latest run did not emit an aggregate TRX, so the total passed count is not asserted here. `git diff --check` passed apart from Git line-ending normalization warnings.
- Latest complete validation including the final schema guard: `dotnet restore SimuKit.sln`, `dotnet build SimuKit.sln -c Release --no-restore`, and `dotnet test SimuKit.sln -c Release --no-build -m:1 --logger 'trx;LogFileName=p19.23-m2-schema-fallback-final.trx'` all completed successfully. Build: 0 warnings/errors. Aggregated 30 TRX files: 264 passed, 0 failed; console output showed 5 explicit hardware/provider skips (269 total). The Server integration project completed in 15 seconds. `git diff --check` passed; Git reported line-ending normalization warnings only.
- Latest nested-schema verification: `dotnet build SimuKit.sln -c Release --no-restore` passed with 0 warnings/errors. `dotnet test SimuKit.sln -c Release --no-build -m:1 --logger 'trx;LogFileName=p19.23-m2-nested-schema-final.trx'` completed across 30 result files with 266 passed, 0 failed and 5 explicit hardware/provider skips (271 total). Server integration completed in 15 seconds. Studio tests passed 57/57, including JSON Pointer creation of missing object parents and rejection of scalar parents. Avalonia UI tests passed 6/6, including nested-field editing and JSON synchronization while retaining unknown nested properties. `git diff --check` passed apart from line-ending normalization warnings.
- String-array schema fallback completion: supported `items.type: string` arrays now render graphical item rows with Add/Remove actions, enforce item minimum/maximum lengths and array minimum/maximum counts, and synchronize with advanced JSON through the editor document session. The Avalonia UI interaction test exercises edits, boundary behavior, and JSON-to-graphical updates. Focused `JsonFallbackSchemaFields` test passed 1/1. Full Release build and serialized solution test completed: 30 TRX files, 266 passed, 0 failed, 271 total, with 5 explicit hardware/provider skips reported by the test runner. The documentation validator passed for 13 Markdown files and JSON fixtures. `git diff --check` reported no whitespace errors; Git emitted line-ending normalization warnings only. Complex arrays and unsupported schema constructs remain available in advanced JSON and are preserved, but are not graphically edited. This increment does not complete Milestone 2; presenter loading/lifecycle and broader extension/editor coverage remain open.
- String-array uniqueness: graphical add/edit operations now honor JSON Schema `uniqueItems` and reject duplicate string values without changing the isolated draft. The focused Avalonia interaction test covers a duplicate edit. Full Release solution build passed with 0 warnings/errors; serialized full tests passed across 30 TRX results with 266 passed, 0 failed and 5 explicit hardware/provider skips (271 total). Server integration completed in 17 seconds. `eng/validate-docs.ps1` passed (13 Markdown files plus JSON fixtures); `git diff --check` reported no whitespace errors, with line-ending normalization warnings only. This remains a partial Milestone 2 increment.
- JSON Pointer array traversal: `IStudioEditorDocumentSession.TrySetProperty` now updates a property through an existing array item using canonical non-negative numeric indices, while rejecting out-of-range, non-canonical, and scalar traversal. It does not insert/remove entries or alter array order. Added session tests verify nested updates, preservation of sibling data, and invalid indices. Release solution build passed with 0 warnings/errors; full serialized solution tests passed across 30 TRX results: 267 passed, 0 failed, 5 explicit hardware/provider skips (272 total). Server integration completed in 15 seconds. Documentation/fixture validation passed for 13 Markdown files; `git diff --check` found no whitespace errors (line-ending normalization warnings only). This is groundwork for future graphical editors; complex arrays are still not graphically edited and Milestone 2 remains in progress.
- Object-array fallback regression: added headless interaction coverage for scalar item edits, typed default insertion, max/min item bounds, and retaining unrelated document properties. The Avalonia UI test project passed 7/7. Release solution build passed with 0 warnings/errors; serialized full solution regression passed across 30 result files: 268 passed, 0 failed, and 5 explicit hardware/provider skips (273 total). The server integration project passed 6/6, including the real Docker container smoke test. `eng/validate-docs.ps1` passed for 13 Markdown files and JSON fixtures; `git diff --check` reported no whitespace errors (line-ending normalization warnings only).
- Docker context correction: the full run above exposed a 4.02 GB build context for `eng/test-server-container.ps1`, because generated outputs and Avalonia design/migration references were being sent to the Server image build. Updated `.dockerignore` to exclude nested `bin`, `obj`, and `TestResults` outputs plus artifacts, design, docs, tests, samples, and benchmarks, none of which are inputs to the Server Dockerfile. The real container smoke was rerun after the change and passed 1/1 in 14 seconds; its build context was 35.61 KB. This isolated smoke check is additional to the full run above.
- Primitive scalar-array schema fallback: the Avalonia graphical fallback now renders integer and number arrays with typed text editors and numeric item bounds, boolean arrays with checkboxes, and schema defaults when adding entries. Array minimum/maximum counts and `uniqueItems` are enforced, and updates flow through the isolated document session alongside advanced JSON edits. Focused interaction test `JsonFallbackScalarArraysEditTypedValuesAndRespectItemBounds` passed 1/1; the Avalonia UI project passed 8/8. Release solution build passed with 0 warnings/errors. The serialized full solution run completed across 30 TRX files: 269 passed, 0 failed, 5 explicitly skipped (hardware/provider requirements), 274 total. The network integration project completed 4/4, Server integration completed 6/6, and Studio tests completed 58/58. `eng/validate-docs.ps1` passed for 13 Markdown files and JSON fixtures; `git diff --check` found no whitespace errors (Git emitted line-ending normalization warnings). Nested object/array item schemas and unsupported constructs remain JSON-editable and preserved but are not graphically edited; Milestone 2 remains in progress.
- Recursive object-array fields: object-array rows now graphically render nested object properties recursively in addition to direct scalar fields. Document synchronization now traverses canonical array indices when refreshing controls from JSON, and nested edits route through the host document session, preserving unknown nested fields. The extended `JsonFallbackObjectArraysEditRowsAndRespectItemBounds` interaction test passed 1/1, including nested string/integer/boolean controls and JSON-to-graphical synchronization; the Avalonia UI project passed 8/8. Release solution build passed with 0 warnings/errors. Serialized solution tests passed across 30 TRX files: 269 passed, 0 failed, 5 explicit hardware/provider skips (274 total); Network integration passed 4/4, Server integration 6/6, and Studio unit tests 58/58. Documentation and JSON fixture validation passed for 13 Markdown files. `git diff --check` found no whitespace errors (line-ending normalization warnings only). Nested arrays and unsupported item constructs remain JSON-editable and preserved; Milestone 2 remains in progress.
- Avalonia view cleanup lifecycle: Serial editor save and session teardown no longer synchronously block on `IAsyncDisposable`. The Serial view tracks in-flight save and session cleanup tasks; the fallback view exposes idempotent async cleanup; and MainWindow awaits replaced/current async-disposable editor views before host shutdown. Save validation now captures the active document session after applying graphical settings, avoiding a stale-session race when profile snapshot updates replace the selected-profile object. The focused atomic-save test passed 1/1 and the Avalonia UI suite passed 8/8. Release solution build passed with 0 warnings/errors. Full solution tests completed across 30 TRX files: 269 passed, 0 failed, and 5 explicit hardware/provider skips (274 total). Documentation/fixture validation passed for 13 Markdown files; `git diff --check` found no whitespace errors (line-ending normalization warnings only). Dynamic third-party presenter loading and collectible context unload remain unimplemented; Milestone 2 is still in progress.
- Trusted Avalonia companion loading: added `studio-editor.json` schema v1, explicit `DynamicLoadingEnabled`, exact trusted directory and editor-ID allowlists, path/reparse-point checks, strict contribution/presenter pairing, shared Studio/Avalonia contract assemblies, collectible load contexts, and asynchronous instance cleanup on host shutdown. Studio startup reads `Studio:EditorExtensions:*` configuration; dynamic loading stays disabled by default. Loader and production-host tests verify default denial, untrusted directory/ID rejection, paired registration, disposal, and eventual collectible-context unload. Focused loader suite passed 4/4. `dotnet restore` and the Release solution build passed; the full solution test run completed across 30 TRX files with 273 passed, 0 failed, and 5 explicit hardware/provider skips (278 total). `eng/validate-docs.ps1` passed for 13 Markdown files and JSON fixtures; `git diff --check` found no whitespace errors (line-ending normalization warnings only). External consumer packaging and runtime operation without the Avalonia companion remain unverified; Milestone 2 remains in progress.
- Companion loader lifecycle hardening: manifest reads are asynchronous and cancellation-aware, bounded to 32 KiB, reject unknown keys and unsafe assembly paths, and failures await cleanup of already-instantiated companion objects. Production host startup now performs discovery through `IHostedService`; editor catalogs include the loaded companions only after startup completes, and host disposal awaits unloading/cleanup. Focused loader tests pass 5/5, including oversized, unknown-field, path-escape rejection and production host resolution/unload. `dotnet restore SimuKit.sln` and `dotnet build SimuKit.sln -c Release --no-restore` passed; build reported 0 warnings/errors. The serialized full regression command `dotnet test SimuKit.sln -c Release --no-build -m:1 --logger 'trx;LogFileName=p19.23-m2-trusted-editor-async-loading-final.trx'` completed across 30 project TRX files: 274 passed, 0 failed, 5 NotExecuted provider/hardware tests (279 total). The Server integration project completed 6/6 in 21 seconds. `eng/validate-docs.ps1` passed for 13 Markdown files and JSON fixtures; `git diff --check` found no whitespace errors (Git reported existing LF-to-CRLF normalization warnings). External consumer packaging and runtime operation without the Avalonia companion remain unverified; Milestone 2 remains in progress.
- Avalonia Serial editor transport settings: surfaced serial read/write timeout values already supported by the transport schema and runtime. Workspace loading reads both values; graphical apply writes them to the canonical profile JSON, validates each within 0–600,000 ms, and preserves unrelated fields. Added ViewModel coverage for loading/applying values and rejecting out-of-range input without changing the JSON draft. Fresh headless Release capture and Serial reference comparisons were regenerated and visually inspected; the timeout controls are present, while the substantial layout differences documented in `docs/studio/avalonia-migration/visual-review.md` remain. Focused ViewModel checks passed (2 tests); Avalonia UI tests passed 13/13. `dotnet build SimuKit.sln -c Release --no-restore` passed with 0 warnings/errors. Full serialized solution tests completed across 30 TRX files: 275 passed, 0 failed, 5 NotExecuted hardware/provider tests (280 total); Server integration passed 6/6 in 15 seconds. Documentation/fixture validation passed for 13 Markdown files; `git diff --check` found no whitespace errors, with existing LF-to-CRLF warnings. This is a partial Serial editor increment, not milestone completion.
- Remaining schema-defined Serial transport controls: added DTR, optional RTS (Auto/Enabled/Disabled), read-buffer size, maximum write size, and queue capacity. Profile parsing and graphical apply round-trip these settings with runtime-matching defaults and numeric bounds. Validation now checks all optional serial scalar settings and rejects explicit RTS where the selected handshake controls that line. Tests cover existing-value load, apply, Auto removing a saved RTS override, invalid range rejection, and handshake/RTS conflicts. The Avalonia production screenshot and reference comparisons were recaptured and visually checked; substantial composition differences remain. Release solution build passed with 0 warnings/errors; full serialized suite completed across 30 TRX files with 276 passed, 0 failed and 5 explicitly NotExecuted hardware/provider tests (281 total). Avalonia UI tests passed 13/13; Studio unit tests passed 60/60; docs validation passed for 13 Markdown files and JSON fixtures. `git diff --check` found no whitespace errors (line-ending normalization warnings only). Serial visual acceptance is pending and P19.23 Milestone 2 remains in progress.
- Initial Avalonia Protocol Designer route: activated Protocol Designer navigation and added a production page bound to the existing workspace ViewModel. Registered protocol/framing adapter IDs populate the selectors. The page displays a packet field representation and supports add/delete/reorder, editable name/type/offset/length/byte order, JSON synchronization, sample encode/decode with HEX/ASCII/decoded JSON output, profile validation/save, and advanced JSON access. This increment uses the existing registered packet codec; it does not yet provide checksum and adapter-specific framing forms, packet-length settings, the complete reference table layout, or full document-session workflow. Fixed fault-definition loading for an empty profile selection so the shell no longer displays a stale parse error when the selected profile is cleared. Added unit coverage for that empty state and a production Avalonia render/interaction test that adds a field through the visible command, edits its name in the form, confirms JSON synchronization, and round-trips byte `2A` as JSON value 42 through the registered packet adapter. Fresh screenshot `docs/studio/avalonia-migration/screenshots/protocol-designer-headless.png` and reference comparisons are recorded in `docs/studio/avalonia-migration/visual-review.md`; substantial visual gaps remain. `dotnet restore SimuKit.sln` and Release solution build passed (0 warnings/errors). The serialized full solution run completed across 30 TRX files: 278 passed, 0 failed, 5 NotExecuted provider/hardware tests (283 total); Server integration passed 6/6 in 21 seconds. Studio tests passed 61/61 and Avalonia UI tests passed 14/14. Documentation validation passed for 13 Markdown files and fixtures; `git diff --check` found no whitespace errors (Git emitted existing line-ending normalization warnings). P19.23 Milestone 3 has started but remains in progress; Milestones 2, 5, and final acceptance remain open.
- Protocol Designer checksum controls: added graphical controls for the existing packet codec schema's checksum algorithms, checksum offset and byte order, coverage range, and custom CRC parameters. Applying settings bounds-checks values and updates canonical profile JSON without discarding other packet settings; selecting `None` removes just the checksum definition. Added ViewModel coverage for apply/remove and invalid custom CRC rejection. The production Avalonia interaction test applies sum8 through the visible command, checks the encoded packet includes checksum bytes, and decodes that packet through the registered codec. Recaptured `docs/studio/avalonia-migration/screenshots/protocol-designer-headless.png` at 1536 × 1024 and refreshed the reference-left comparison/overlay; visual inspection confirms major remaining composition and table differences, documented in `docs/studio/avalonia-migration/visual-review.md`. `dotnet restore SimuKit.sln` passed; `dotnet build SimuKit.sln -c Release --no-restore` passed with 0 warnings/errors. Full serialized solution test run `dotnet test SimuKit.sln -c Release --no-build -m:1 --logger 'trx;LogFileName=p19.23-m3-protocol-checksum.trx'` completed across 30 project TRX files: 280 passed, 0 failed, 5 skipped (285 total). The serial OS-pair test, combined serial/HTTP endpoint test, and three virtual-port provider tests were skipped due to unavailable hardware/provider prerequisites; the Server integration project passed 6/6 in 21 seconds, Studio unit tests passed 63/63, and Avalonia UI tests passed 14/14. Protocol packet-length controls, detailed reference table, specific framing configuration, and the complete Protocol Designer workflow remain outstanding; Milestone 3 and visual acceptance remain in progress.
- Protocol Designer delimiter framing controls: added marker and maximum frame size fields for the registered delimiter adapter, HEX-byte normalization, range validation, and JSON synchronization that retains neighboring framing/profile settings. Studio ViewModel tests cover valid update and malformed marker rejection; the Avalonia runtime test changes these values through the visible Apply framing button and checks the canonical profile JSON. Fresh 1536 × 1024 capture and reference-left side-by-side/50% overlay have been regenerated and visually inspected. Other registered framing adapters still need schema-driven settings editors; packet-length controls, detailed reference table, and full Protocol Designer workflow remain outstanding. `dotnet restore SimuKit.sln` passed; `dotnet build SimuKit.sln -c Release --no-restore` passed with 0 warnings/errors. Full serialized solution test run `dotnet test SimuKit.sln -c Release --no-build -m:1 --logger 'trx;LogFileName=p19.23-m3-protocol-delimiter-framing.trx'` completed across 30 project TRX files: 281 passed, 0 failed, and 5 skipped (286 total). The skipped tests require an OS serial pair, combined serial/HTTP prerequisites, or virtual-port providers; Server integration passed 6/6 in 15 seconds, Studio unit tests passed 64/64, and Avalonia UI tests passed 14/14.
- Protocol Designer composition correction: restructured the production view into a wide packet/table/codec-preview column and a right editor/settings column; added field/type/offset/length headers and removed excess empty list space. Rebuilt the Release solution successfully with 0 warnings/errors, and all Avalonia UI tests passed 14/14. The production interaction test refreshed the screenshot at 1536 × 1024; reference-left and overlay comparisons were regenerated and inspected. The hierarchy now aligns more closely with the reference, but the pictured multi-field packet, complete framing/validation panel, and full field behavior remain unimplemented. `eng/validate-docs.ps1` passed for 13 Markdown files and JSON fixtures; `git diff --check` reported no whitespace errors (only existing LF-to-CRLF normalization warnings). The full solution regression count remains the immediately preceding checkpoint above; this last change was limited to Avalonia XAML composition and was verified by the full Avalonia UI test project.
- Protocol layout integrity: added the calculated packet byte count, checksum-aware field append offsets, field/checksum overlap checks, uniqueness/type/range validation before JSON writes, and checksum coverage checks against the encoded layout. Existing `packetLength` is synchronized when present, including when a checksum is removed. ViewModel tests verify size updates, append placement, and preservation of the valid JSON draft when an overlap is attempted; the Avalonia test asserts packet length in the production flow. `dotnet restore SimuKit.sln` passed; Release solution build passed with 0 warnings/errors; full serialized suite completed across 30 project TRX files with 282 passed, 0 failed, and 5 skipped (287 total). The server integration project passed 6/6 in 17 seconds, Studio tests passed 65/65, and Avalonia UI tests passed 14/14. Skips require OS serial/virtual-port resources. The screenshot and comparisons remain current from the previous composition checkpoint; packet length is visible in the refreshed capture. The full Protocol Designer and milestone remain in progress.
- Protocol Designer constant and calculated-length sources: extended the packet settings schema and reference packet codec with constant-valued fields and target-field length fields, including encode/decode validation and backwards-compatible payload defaults. Added graphical source/value/target controls, canonical JSON synchronization, preservation of unknown field properties, and pre-commit validation. Automated coverage exercises codec encode/decode, invalid layouts, ViewModel synchronization, and the visible Avalonia interaction. Fresh production capture and visual comparison were regenerated and inspected; substantial reference composition differences remain, so visual acceptance is pending. `dotnet restore SimuKit.sln` passed; `dotnet build SimuKit.sln -c Release --no-restore` passed with 0 warnings/errors. Full serialized solution command `dotnet test SimuKit.sln -c Release --no-build -m:1 --logger 'trx;LogFileName=p19.23-m3-protocol-constant-length-fields.trx'` completed across 30 TRX files: 286 passed, 0 failed, 5 NotExecuted (291 total). The five prerequisite-dependent skips cover OS serial/paired endpoint and virtual-port provider capabilities. Studio unit tests passed 66/66; Avalonia tests passed 14/14. The protocol designer, milestone 3, and P19.23 remain in progress.
- Protocol Designer length-prefix framing settings: added graphical controls for prefix offset, supported width, byte order, prefix-inclusion semantics and maximum frame size, with validation and JSON synchronization for the registered `framing.length-prefix` adapter. Changing to this adapter initializes the required width; tests verify loaded values, apply/preservation, invalid-width rejection, and the production Avalonia control. The fresh screenshot and reference comparisons were regenerated and visually inspected; the additional settings panel appears below checksum controls and increases the composition difference. `dotnet restore SimuKit.sln` passed; Release solution build passed with 0 warnings/errors. Full serialized run `dotnet test SimuKit.sln -c Release --no-build -m:1 --logger 'trx;LogFileName=p19.23-m3-length-prefix-framing.trx'` completed across 30 TRX files: 287 passed, 0 failed, 5 NotExecuted. The five skipped cases require OS serial or virtual-port provider prerequisites. Studio tests passed 67/67 and Avalonia tests passed 14/14; Protocol Designer and Milestone 3 remain in progress.
- Protocol Designer time-gap framing settings: added graphical controls for inter-byte gap and maximum frame size for the registered `framing.time-gap` adapter. Selecting it initializes the required gap; apply validates bounds and synchronizes to profile JSON. ViewModel and Avalonia production interaction tests cover settings load/apply, invalid-gap rejection, and the actual command binding. Fresh production screenshot and reference comparison were regenerated and visually inspected; the framing panel placement and viewport density still differ substantially from the reference. `dotnet restore SimuKit.sln` passed; `dotnet build SimuKit.sln -c Release --no-restore` passed with 0 warnings/errors. Full serialized solution run `dotnet test SimuKit.sln -c Release --no-build -m:1 --logger 'trx;LogFileName=p19.23-m3-time-gap-framing.trx'` completed across 30 TRX files: 288 passed, 0 failed, 5 NotExecuted. Skips require OS serial or virtual-port provider prerequisites; Server integration tests passed 6/6 (53 seconds). Studio tests passed 68/68 and Avalonia tests passed 14/14. Protocol Designer and Milestone 3 remain in progress.
- Protocol Designer fixed-length framing settings: added a graphical exact-frame-length control for the registered `framing.fixed` adapter, with default initialization when selected, range validation, and JSON synchronization. ViewModel and Avalonia tests cover stored value loading, unknown setting preservation, invalid values, and production command binding. Fresh screenshot and reference comparisons were regenerated and inspected; substantial settings layout and viewport density differences remain. Restore and Release solution build passed with 0 warnings/errors. Full serialized test run `dotnet test SimuKit.sln -c Release --no-build -m:1 --logger 'trx;LogFileName=p19.23-m3-fixed-length-framing.trx'` completed: 289 passed, 0 failed, 5 NotExecuted across 30 TRX files. Studio tests passed 69/69 and Avalonia tests passed 14/14; Protocol Designer and Milestone 3 remain in progress.
- Protocol Designer escaped-delimiter framing settings: added graphical start/end/escape HEX bytes, escape XOR and maximum frame size for the registered `framing.escaped-delimiter` adapter. Markers normalize to one byte and must differ; all bounds are checked before JSON synchronization. Adapter selection initializes required marker values. ViewModel and Avalonia tests cover round-trip, preservation, invalid markers, and the production command binding. Fresh screenshot and reference comparisons were regenerated and inspected; the panel arrangement and viewport density remain visibly different from the reference. Restore and Release solution build passed with 0 warnings/errors. Full serialized suite `dotnet test SimuKit.sln -c Release --no-build -m:1 --logger 'trx;LogFileName=p19.23-m3-escaped-delimiter-framing.trx'` completed across 30 TRX files: 290 passed, 0 failed, 5 NotExecuted. Studio tests passed 70/70 and Avalonia tests passed 14/14; Protocol Designer and Milestone 3 remain in progress.
- Protocol Designer toolbar density: reduced shell section spacing and profile/adapter selector card height while preserving all selector commands. Fresh production Avalonia capture and reference-left comparison were regenerated and inspected; the main editor begins about 28 px higher and more of the active framing editor is visible, though the extra selector row and lower viewport overflow remain. Focused production render/interaction test passed 1/1; Release solution build passed with 0 warnings/errors. This is a visual refinement only and does not change the preceding full-suite result (290 passed, 0 failed, 5 prerequisite skips). Visual acceptance and Milestone 3 remain in progress.
- Protocol Designer header integration: moved profile and registered adapter selectors alongside Validate/Save in the title header, removing the separate toolbar row. Fresh capture and reference comparison show the packet editor begins at y≈174, close to the reference y≈181. The production controls retain their real profile/adapter bindings; the main layout starts at the expected height, although card details and the lower viewport still differ. The full Avalonia test project passed 14/14; Release solution build passed with 0 warnings/errors. Documentation and JSON fixture validation passed for 13 Markdown files; `git diff --check` found no whitespace errors. Full visual acceptance and Milestone 3 remain in progress.
- Protocol field graphical value sources: packet preview tiles now show payload, constant value, or calculated-length target below field type and width. The production render test asserts the constant field summary is visible, and a fresh capture/comparison has been inspected. Full Avalonia test project passed 14/14 and Release solution build passed with 0 warnings/errors. This focused visual increment does not alter the most recent full solution result; reference visual acceptance and Milestone 3 remain in progress.
- Protocol diagram checksum segment: introduced a view-only segment projection that merges packet fields and configured checksum ranges by byte offset. The strip now reflects checksum algorithm and width without inserting synthetic checksum fields into portable profile JSON. ViewModel tests verify offset/width/order and the Avalonia render test verifies the visible checksum tile and summary. Full Avalonia tests passed 14/14; Release solution build passed with 0 warnings/errors. Fresh production screenshot and comparisons were regenerated and inspected. Full solution regression status remains the prior 290 passed, 0 failed, 5 prerequisite-dependent skips; visual acceptance and Milestone 3 remain in progress.
- Protocol Designer six-region runtime sample: expanded the production Avalonia interaction test to author STX, command, payload length, payload, checksum, and ETX through the graphical field controls; the sample encodes to `02100200011803` and decodes to the original values. The current production capture and reference-left comparison/overlay were regenerated and visually reviewed. Avalonia tests passed 14/14; `dotnet build SimuKit.sln -c Release --no-restore` passed with 0 warnings/errors. The most recent full solution regression remains 290 passed, 0 failed, 5 prerequisite-dependent skips from the earlier checkpoint; this slice did not rerun the full suite. Visual acceptance and Milestone 3 remain in progress.
- Rules & Responses Avalonia foundation: activated the route and added a graphical rule list/editor for rule CRUD/order, matcher fields, transitions, condition/action rows and canonical profile synchronization, using the existing portable ViewModels and command implementation. The production interaction test verifies bound Add rule, Add condition and Add action commands and persisted HTTP matcher, response, condition and action JSON. Fresh 1536 × 1024 screenshot, reference-left comparison and overlay were generated; the visible layout still differs from `Rules.png`, and plugin-schema-driven inputs, graphical response builder and dry-run remain follow-up work. Avalonia tests passed 15/15; `dotnet build SimuKit.sln -c Release --no-restore` passed with 0 warnings/errors. `eng/validate-docs.ps1` passed for 13 Markdown files; `git diff --check` reported no whitespace errors (only existing LF-to-CRLF warnings). P19.23 Milestone 3 remains in progress.
- Rules response editor modes: added separate JSON and binary editor modes. JSON response fields edit status code, content type, text body and delay; binary fields edit encoding, value, delay and framing. Controls hide when their mode is inactive; the advanced JSON expander remains available. The production interaction test verifies canonical JSON after edits in both modes and checks mode-specific control visibility, as well as matcher, condition and action synchronization. Fresh screenshot and reference comparisons were regenerated and inspected. Avalonia tests passed 15/15, Studio unit tests passed 70/70, and the Release solution build passed with 0 warnings/errors. `eng/validate-docs.ps1` passed for 13 Markdown files and `git diff --check` reported no whitespace errors (Git's line-ending warnings remain). The full solution suite has not been rerun in this slice; plugin-schema matchers/actions, dynamic response templates, dry-run and closer layout fidelity remain outstanding. P19.23 Milestone 3 remains in progress.
- Registered behavior dry run: added `StudioRulePreviewService` in Studio Core. It resolves the behavior plugin from the host registry, validates the full profile, builds a bounded sample message and initial state/variables, runs `HandleMessageAsync` in an isolated adapter instance and disposes it. It does not start a transport or execute returned outbound envelopes. The Avalonia Rules screen exposes method/path, JSON payload, optional raw HEX, initial state, content type, and header/query JSON as scalar or multi-value strings; these are size-limited and normalized to the registered adapter's request metadata. Production interaction coverage confirms a matching route returns the configured HEX response, a wrong header and wrong path are both reported as unmatched, and the matching request can be rerun. Layout places the dry-run result next to the response builder in the 1536 × 1024 capture. Avalonia tests passed 15/15, Studio unit tests passed 70/70, and `dotnet build SimuKit.sln -c Release --no-restore` passed with 0 warnings/errors. Fresh reference comparison/overlay were reviewed; plugin-driven matcher/action forms and closer reference layout remain outstanding. `eng/validate-docs.ps1` passed for 13 Markdown files; `git diff --check` found no whitespace errors (Git emitted only working-tree line-ending warnings). Full solution regression was not rerun; P19.23 Milestone 3 remains in progress.
- P19.23 Rules Designer incremental verification (2026-12-11): refreshed the Avalonia Rules route to use a rule list/editor on the left and response builder/dry run on the right; added a stable Add Rule control name and ensured collapsed condition/action controls are expanded by the production interaction test before use. The registered behavior adapter dry run now exercises HTTP header and query constraints and reports matched/unmatched results without transport traffic. Fresh 1536 × 1024 production screenshot and reference-left/overlay comparisons are in `docs/studio/avalonia-migration/`. Verification: focused Rules interaction test passed 1/1; Avalonia tests passed 15/15; Studio tests passed 70/70; `dotnet build SimuKit.sln -c Release --no-restore` passed with 0 warnings/errors; docs validator passed (13 Markdown files and JSON fixtures); `git diff --check` found no whitespace errors (Git emitted LF/CRLF normalization warnings). Full solution tests were not run in this increment. Visual differences remain documented in `docs/studio/avalonia-migration/visual-review.md`; no user visual acceptance is claimed.
- Rules Designer row removal (2026-12-11): condition and action rows now have individual remove controls bound to their view-model items; removing one row leaves adjacent entries intact. The production Avalonia interaction test removes the second of two rows of each type and verifies the first remains before checking canonical JSON. Focused interaction passed 1/1; Avalonia tests passed 15/15; Studio tests passed 70/70; Release solution build passed with 0 warnings/errors; documentation validation passed (13 Markdown files plus JSON fixtures). `git diff --check` found no whitespace errors, with LF/CRLF normalization warnings only. Fresh screenshot and reference comparison artifacts were regenerated. Visual acceptance and P19.23 remain in progress.
- P19.23 State/Event Avalonia route (2026-12-11): activated State Machines navigation and added a production graphical route using the existing WorkspaceViewModel. It renders profile states and rule/event-derived transitions in an interactive Canvas, supports node selection and drag positioning without serializing layout coordinates, and exposes existing state, variable, event, validation and save commands. A null/empty optional event required-state value discovered during add-state testing is now handled safely during profile synchronization. The production route test verifies existing states render, position metadata remains view-only, state/transition creation works, and model validation passes; focused test passed 1/1. Fresh screenshot and reference-left/overlay comparisons are in `docs/studio/avalonia-migration/`; inspection records remaining graph layout/connector-label density, event-panel density, shell and profile-data differences in `visual-review.md`. Final validation: Avalonia tests passed 16/16; Studio tests passed 70/70; full Release solution build passed with 0 warnings/errors; documentation validator passed for 13 Markdown files and JSON fixtures; `git diff --check` found no whitespace errors (Git emitted LF/CRLF normalization warnings). Full solution tests remain unrun. Visual acceptance remains pending.
- P19.23 State diagram visual refinement (2026-12-11): default state positions now place an initial node left of related states, then arrange subsequent states in a compact two-row pattern; profile JSON remains unchanged by these view coordinates. Transition drawing now connects to the node edges and suppresses duplicate labels for repeated any-state edges to the same destination while retaining each arrow. Production interaction test regenerated the screenshot and passed 1/1. Final validation passed: Avalonia 16/16, Studio 70/70, Release solution build with 0 warnings/errors, documentation validation for 13 Markdown files and JSON fixtures, and `git diff --check` with no whitespace errors (Git emitted LF/CRLF normalization warnings). Visual differences and the actual three-state profile data are documented in the migration visual review. User visual acceptance remains pending.
- P19.23 State/Event action row editing (2026-12-11): replaced the Avalonia event editor's ambiguous “Remove last” command with a per-action remove button bound to that row. The ViewModel command accepts an explicit row while retaining last-item behavior for older parameterless WPF callers. The production route test adds two event actions, removes the second using the row control, and confirms the original added action remains. Fresh screenshot and reference comparisons were regenerated. Final validation passed: Release solution build 0 warnings/errors; Avalonia tests 16/16; Studio tests 70/70; docs validator passed (13 Markdown files and JSON fixtures); `git diff --check` reported no whitespace errors (line-ending normalization warnings only). Full solution tests remain unrun; visual acceptance remains pending.
- P19.23 Graphical event parameter definitions (2026-12-11): added Avalonia rows to create, edit and delete event parameter names, primitive types and allowed-values arrays, while keeping raw JSON in an advanced expander. Graphical and JSON representations synchronize; invalid JSON leaves the last graphical model intact; unknown per-parameter fields are retained. An absent `allowedValues` remains absent, distinct from an explicit empty array, so an unrelated edit does not turn an unrestricted parameter into a parameter that rejects every value. Production route coverage verifies graphical updates, JSON synchronization, extension-field retention and add/remove controls. Studio model tests passed 2/2; Avalonia production route passed 1/1. Full validation passed: Avalonia 16/16, Studio 72/72, Release solution build 0 warnings/errors, docs validation (13 Markdown files plus JSON fixtures), and `git diff --check` with no whitespace errors (LF/CRLF normalization warnings only). Fresh State/Event screenshot and comparisons were regenerated and inspected. Full solution suite not run; visual acceptance pending.
- P19.23 HTTP Device Editor Avalonia route (2026-12-11): activated HTTP navigation and added a production route for selected HTTP profile endpoint settings, canonical behavior rules with graphical add/delete and ID/priority/method-path/response editing, request header/query/content-type/JSONPath-body conditions, response header rows, workspace validation/save, effective endpoint preview, separate offline route evaluation, and actual active-simulation request/response inspection. Offline preview parses request path/query, headers, body and media type into the registered behavior preview service; the live command uses `StudioHttpRequestService`. Response bodies retain JSON value vs string type, and invalid JSON blocks synchronization instead of silently saving stale graph data. Tests cover graphical route/matcher/response synchronization, matching offline preview without transport, actual `GET /api/status` to the real simulation (HTTP 200), and effective URL display. The final layout places endpoint and route definitions left and route inspector plus active endpoint preview right, closer to the reference hierarchy. Fresh 1536 × 1024 screenshot and reference-left/overlay comparisons are under `docs/studio/avalonia-migration/`. Remaining differences and lack of a dedicated route-validation summary are recorded in `visual-review.md`. HTTP functional and visual acceptance remain in progress.
- Validation after HTTP matcher controls: Avalonia tests passed 17/17; Studio tests passed 74/74 including two new `StudioHttpRuleViewModelTests`; `dotnet build SimuKit.sln -c Release --no-restore` passed with 0 warnings/errors; `eng/validate-docs.ps1` passed (13 Markdown files and JSON fixtures); `git diff --check` found no whitespace errors (Git's LF/CRLF normalization warnings remain). Full solution tests were not run.
 - P19.23 Live Device Controls Avalonia route (2026-12-11): activated the existing `events` navigation destination and added a production runtime page with lifecycle/state/endpoint summaries, snapshot-backed variables, typed event parameter inputs projected from the selected profile schema and allowed values, runtime fault toggles and clear, bounded payload-free recent activity, and session trace counts. The screen uses existing simulation/controller commands; event and variable operations refresh the selected device snapshot. Stable device option items preserve selection through the 250 ms immutable runtime snapshot refresh. The headless interaction uses a temporary copy of `cash-acceptor.json` with the registered bounded in-memory transport (initial state Enabled and counters 100/2), triggers the real `InsertBanknote(50)` event and verifies counters 150/3, sets the runtime variable, activates/clears its runtime fault, then captures a fresh 1536 × 1024 production PNG. Source profiles and PNG references are unchanged. Screenshot: `docs/studio/avalonia-migration/screenshots/live-controls-headless.png`; comparison/overlay: `docs/studio/avalonia-migration/comparisons/live-controls-side-by-side.png` and `live-controls-overlay.png`. Inspection found the KPI/two-column layout close in hierarchy, with remaining differences in shell labels/icons, panel density, memory endpoint/profile naming, the diagnostics card replacing the reference's illustrative outgoing HEX, and variable row ordering. These differences are recorded in `visual-review.md`; visual acceptance is pending. Verification: `dotnet build SimuKit.sln -c Release --no-restore` succeeded with 0 warnings/errors; Avalonia UI tests passed 19/19; Studio ViewModel tests passed 74/74; docs/JSON validation passed (13 Markdown files); `git diff --check` found no whitespace errors (Git emitted LF-to-CRLF normalization warnings). Full solution regression was not run in this increment. Milestone 4 has started; other remaining screens and P19.23 milestones remain open.

- P19.23 Live Controls verification refresh (2026-12-11): the production capture and its reference comparison were regenerated and inspected. The interaction test verifies active runtime commands and the configured primary action style while real event, variable, and fault commands operate against a temporary memory-backed device. The full Avalonia UI project passed 20/20 after the Profiles route was added; the focused Studio ViewModel project passed 74/74. The Release solution build passed with 0 warnings/errors, documentation and JSON validation passed (13 Markdown files), and git diff --check returned 0 with line-ending normalization warnings only. Full solution regression remains unrun; visual acceptance is pending.

- P19.23 Profiles & Workspace Avalonia route (2026-12-11): activated Profiles navigation with workspace Open/New/Save/Validate commands and native Avalonia async workspace file pickers. Additive async IStudioDialogs methods retain default fallbacks for existing desktop callers. The route lists referenced profiles, shows selected profile metadata from canonical JSON, supports advanced JSON editing/formatting, saves through WorkspaceStore, displays validation diagnostics, and navigates to Serial/HTTP/Protocol editors. A production headless test rendered 1536 × 1024, edited a copied profile in the bound JSON control, saved it, and verified persisted content. Screenshot and comparison images are under docs/studio/avalonia-migration. Visual gaps and unsupported profile clone/create and graphical metadata editing are documented in visual-review.md; actual native picker interaction was not exercised headlessly. Release solution build passed with 0 warnings/errors; Avalonia tests passed 20/20; Studio tests passed 74/74; documentation and JSON validation passed. Full solution regression and visual acceptance remain pending.

- P19.23 Devices Avalonia route (2026-12-11): activated the Devices navigation destination with a workspace-backed inventory and runtime inspector. Inventory rows use the existing profile snapshots and runtime device snapshots; counts distinguish Serial and HTTP transports; stable selection updates the selected profile/runtime device. Start All and Stop All are bound to the actual workspace session lifecycle commands, and Reset Selected is bound to the runtime reset command and available only for an active selected runtime device. The inspector displays snapshot state, endpoint, recent payload-free activity, and sorted runtime variables; editor links route to existing Serial/HTTP/Protocol/Live Controls screens. Production headless test loaded the existing two-profile workspace, asserted counts and command bindings, selected its HTTP profile, verified reset is unavailable without runtime, and captured a fresh 1536 × 1024 screenshot. Screenshot and comparisons are under docs/studio/avalonia-migration. Per-device start/stop, add/import/clone, and graphical transport/profile editing remain unimplemented and are documented in visual-review.md. dotnet build SimuKit.sln -c Release --no-restore passed with 0 warnings/errors; Avalonia tests passed 21/21; Studio tests passed 74/74; documentation validation passed (13 Markdown files and JSON fixtures). Full solution regression was not run; visual acceptance remains pending.

- P19.23 Scenario Designer initial Avalonia route (2026-12-11): activated Scenarios navigation and added a production workflow editor with graphical step CRUD/reordering, step/action edits, generic JSON-valued setting rows, timeout and step-budget editing, advanced canonical JSON, schema validation, native async Open/New pickers, workspace-contained safe loading, atomic save, and real-controller execution guarded by active session, valid saved content and no unsaved edits. Unknown root/step properties are retained and invalid JSON/numeric edits preserve the last valid document. The headless production test loads `cash-payment.json`, renders the route at 1536 × 1024, validates command bindings and run gating, edits a step and setting, verifies unknown-property retention and invalid-edit rollback, checks scalar synchronization and captures `docs/studio/avalonia-migration/screenshots/scenarios-headless.png`. Fresh reference-left and overlay comparisons are `comparisons/scenarios-side-by-side.png` and `comparisons/scenarios-overlay.png`. Remaining differences include generic rather than action-schema-driven setting editors, no real per-step run history yet, shell/layout density differences, and no OS picker/successful run interaction test. Scenario functional and visual acceptance remain in progress; full solution regression and user visual acceptance remain outstanding.
- Scenario route validation (2026-12-11): `dotnet restore SimuKit.sln` succeeded; `dotnet build SimuKit.sln -c Release --no-restore` succeeded with 0 warnings and 0 errors; `dotnet test tests/Unit/SimuKit.Studio.Desktop.Tests/SimuKit.Studio.Desktop.Tests.csproj -c Release --no-build` passed 22/22; `dotnet test tests/Unit/SimuKit.Studio.Tests/SimuKit.Studio.Tests.csproj -c Release --no-build` passed 74/74; `./eng/validate-docs.ps1` passed for 13 Markdown files and JSON fixtures; `git diff --check` passed with Git LF-to-CRLF normalization warnings only. The focused scenario capture test passed 1/1 after the final panel adjustment. The full solution test suite was not run; runtime scenario execution and native picker interaction were not verified in this slice.

- P19.23 Test Sessions Avalonia route (2026-12-13): activated Test Sessions navigation and connected native asynchronous Avalonia report pickers to the existing report ViewModel and `StudioReportService`. The production view supports inert JSON/JUnit import, source-aware report selection, case filtering/details, summary metrics, active-session payload-free timeline, and JSON/HTML/JUnit export through atomic file writes. The test imports a temporary JSON report, verifies source/no-execution status, case metrics and selected failure details, captures `test-sessions-headless.png`, exports JUnit XML and verifies suite counts and case data. Fresh reference-left and 50% overlay comparisons are stored in `docs/studio/avalonia-migration/comparisons`. Existing report service tests cover JSON, HTML escaping, JUnit import/export, DTD rejection, size limits and atomic output. The route does not invent assertions or imported per-record trace details absent from report data. Remaining visual gaps and untested native file picker interaction are documented in `visual-review.md`; visual and functional acceptance remain pending.
- Test Sessions route validation (2026-12-13): `dotnet restore SimuKit.sln` succeeded; `dotnet build SimuKit.sln -c Release --no-restore` succeeded with 0 warnings/errors; Avalonia UI tests passed 23/23; Studio ViewModel/report tests passed 74/74; `./eng/validate-docs.ps1` passed for 13 Markdown files plus JSON fixtures; `git diff --check` passed with Git LF-to-CRLF normalization warnings only. The focused Test Sessions capture/import/export test passed 1/1 and generated fresh screenshot and comparison images. Full solution tests and native OS picker interaction were not run.

- P19.23 Logs & Traces Avalonia route (2026-12-13): activated Logs & Traces navigation and added session/device/direction/kind filters, metadata search, payload-free selected-record inspection, display pause/resume and auto-scroll, dropped-record counts, sanitized JSON/CSV/plain-text export, local display clear, and confirmed simulator-history clear. Avalonia now supplies native trace save and simulator-history confirmation dialogs; persisted recording files are explicitly outside both clear actions. The production test starts `server-demo.json`, sends an actual local `GET /api/status`, verifies the route's bindings, filters records, exports and checks filtered CSV metadata without response-body content, then clears display rows while confirming the simulator snapshot retains its records. Fresh production screenshot and reference-left/overlay comparisons are under `docs/studio/avalonia-migration`. During implementation the route test exposed recursive ComboBox option refreshes; filter option notifications now occur only on session snapshot updates, and the test passes. The trace contract has no payload bytes, so packet HEX/ASCII/decoded-field views are explicitly unavailable. Native dialogs are compiled but not runtime-tested headlessly; visual acceptance remains pending.
- Logs & Traces route validation (2026-12-13): `dotnet restore SimuKit.sln` succeeded; `dotnet build SimuKit.sln -c Release --no-restore` succeeded with 0 warnings/errors; Avalonia UI tests passed 24/24; Studio ViewModel tests passed 74/74; `./eng/validate-docs.ps1` passed for 13 Markdown files and JSON fixtures; `git diff --check` passed with Git LF-to-CRLF normalization warnings only. The focused production Logs & Traces route passed 1/1 and captured a fresh 1536 × 1024 screenshot. The full solution test suite was not run. Native picker/confirmation dialogs were not exercised by headless tests.
- P19.23 Fault Injection Avalonia route (2026-12-13): activated the `faults` navigation destination and added a production screen bound to saved profile fault definitions, registered strategy descriptors, rules, active runtime fault snapshots and bounded fault diagnostics. Typed fields are available for delay, corruption and fragmentation strategies; advanced JSON remains available for strategy-specific settings. Profile edits use the existing profile synchronization path, while activate/clear use runtime simulation commands. The focused production test starts `server-demo.json`, selects `payment-terminal.json`, activates the existing disabled `slow-payment` definition, verifies runtime state changes without changing the saved profile JSON, captures a fresh 1536 × 1024 PNG, clears the runtime instance, and verifies the definition remains saved and disabled. Screenshot and reference-left comparison/overlay: `docs/studio/avalonia-migration/screenshots/fault-injection-headless.png`, `docs/studio/avalonia-migration/comparisons/fault-injection-side-by-side.png`, and `fault-injection-overlay.png`. Inspection confirms matching shell/header/KPI hierarchy but a material layout/data-density difference: the reference has a dense multi-device fault table, selected-definition property editor and behavior panel; Avalonia has a saved-definition card and separate runtime panels, with substantial unused space for the one-definition fixture. Visual acceptance remains pending. No framework/public contract changes were needed.
- Fault Injection route validation (2026-12-13): `dotnet restore SimuKit.sln` succeeded; `dotnet build SimuKit.sln -c Release --no-restore` succeeded with 0 warnings/errors; the focused production Fault Injection test passed 1/1; Avalonia UI tests passed 25/25; Studio ViewModel tests passed 74/74; `./eng/validate-docs.ps1` passed for 13 Markdown files and JSON fixtures. `git diff --check` was run after the route changes. The full solution test suite was not run for this increment. The screenshot was produced by the headless production test; native runtime-window behavior was not separately exercised. Visual acceptance remains pending because the saved-definition editor layout differs materially from the approved reference.
- P19.23 Plugin Manager Avalonia route (2026-12-13): activated Plugin Manager navigation and added the registered plugin/extension catalog, built-in schema-backed settings editor, validation and redacted JSON preview. Added optional `IStudioPluginTrustDialogs` for asynchronous Avalonia folder selection and explicit in-process code execution approval; existing dialog implementations retain their synchronous fallback. The production route test renders current host descriptors and a loaded `virtualport.serialloom` schema. Additional tests verify approved trust invokes the existing plugin loader and declined trust does not. Fresh 1536 × 1024 capture and reference-left comparison/overlay are in `docs/studio/avalonia-migration/screenshots/plugins-headless.png` and `docs/studio/avalonia-migration/comparisons/`. The visual reference includes plugin installation state, dependencies and per-plugin management actions that are not available through the current `IStudioPluginManager` contract; Avalonia displays only descriptors and settings. Trust picker and confirmation UI were not exercised headlessly. Visual acceptance remains pending.
- Plugin Manager route validation (2026-12-13): `dotnet build SimuKit.sln -c Release --no-restore` succeeded with 0 warnings/errors; Avalonia UI tests passed 28/28, including trust approval and rejection; Studio ViewModel tests passed 74/74; `./eng/validate-docs.ps1` passed for 13 Markdown files and JSON fixtures; `git diff --check` passed with Git line-ending normalization warnings only. The full solution regression suite was not run. Native folder picker and approval dialog remain runtime-unverified.
- P19.23 Virtual Port Manager Avalonia route (2026-12-13): activated Virtual Ports navigation and added registered-provider capability/status rows, OS serial endpoint enumeration, ownership-aware Studio lease and provider-reported pair lists, capability-gated create/reserve operations, provider settings and release-selected command. Added optional `IStudioVirtualPortDialogs` asynchronous owned-pair deletion confirmation while preserving legacy synchronous dialog support. The production test refreshes actual provider diagnostics and OS port names and verifies it performs no endpoint open or pair mutation. Fresh 1536 × 1024 screenshot and reference-left comparison/overlay are at `docs/studio/avalonia-migration/screenshots/virtual-ports-headless.png` and `docs/studio/avalonia-migration/comparisons/`. Comparison shows the key provider/acquisition/pair sections but remains visually different in panel arrangement and reference sample data; no real allocation or deletion was exercised. Native owned-pair confirmation remains untested outside the headless-safe command test scope. Visual acceptance is pending.
- Virtual Port Manager route validation (2026-12-13): `dotnet build SimuKit.sln -c Release --no-restore` succeeded with 0 warnings/errors; Avalonia UI tests passed 29/29; Studio ViewModel tests passed 74/74; `./eng/validate-docs.ps1` passed for 13 Markdown files; `git diff --check` passed with Git line-ending normalization warnings only. The full solution regression suite was not run. Provider refresh was verified against the current environment; provider create/reserve/release operations and the native owned-pair confirmation were not invoked.
- P19.23 Settings Avalonia route and user persistence (2026-12-13): activated Settings navigation and replaced the disabled placeholder with theme, startup workspace, recent workspace/profile display, plugin trust start directories, preferred virtual-port provider, scenario creation timeout, logging threshold, bounded trace display count, auto-scroll and window size preferences. Added `IStudioUserSettingsService` and version-1 JSON persistence under LocalApplicationData with validation, limits, safe same-directory replacement, defaults, reset and malformed/unsupported-version recovery while preserving the source file. Startup loads settings before host creation and applies supported preferences; the Avalonia route applies Dark/Light palette changes, and shutdown saves current window bounds. Persistence/service tests use isolated temporary paths; no user settings file was modified by tests. Screenshot and comparison/overlay are under `docs/studio/avalonia-migration/screenshots/settings-headless.png`, `settings-light-headless.png` and `docs/studio/avalonia-migration/comparisons/settings-*`. Visual comparison shows the broad settings grouping but differs from the reference's detailed editor/simulation/security options. Font scaling, high contrast, strict matching, UI refresh interval and privacy toggles are not implemented because no corresponding host settings consumers exist. Native window lifecycle persistence has not been exercised in an interactive desktop. Visual acceptance remains pending.

- Settings persistence validation (2026-12-13): dotnet restore SimuKit.sln -v:q passed; dotnet build SimuKit.sln -c Release --no-restore -v:q passed with 0 warnings/errors; dotnet test tests/Unit/SimuKit.Studio.Tests/SimuKit.Studio.Tests.csproj -c Release --no-restore -v:q passed 74/74. The 4 Settings-related Avalonia tests passed in a focused run; the full Avalonia project run is not passing (17 passed, 16 failed, 0 skipped, 33 total). Failures report Avalonia Dispatcher thread-affinity violations in the shared headless test harness; a serial rerun of the test project also failed, so this remains an unresolved test-harness blocker. ng/validate-docs.ps1 passed for 13 Markdown files and JSON fixtures; git diff --check passed (Git emitted line-ending normalization warnings). The full solution regression suite was not run. Settings visual acceptance and interactive desktop window persistence remain pending.

- Avalonia test dispatcher reliability (2026-12-13): replaced ad-hoc one-time headless platform setup with Avalonia 12.2.1's supported Avalonia.Headless.XUnit integration. Migrated this Avalonia test project to xUnit v3 3.2.2 and marked tests with AvaloniaFact, which executes awaited test bodies on the owning UI dispatcher. This resolves the batch-only cross-thread dispatcher failures without changing assertions. dotnet restore SimuKit.sln -v:q passed; the full Release solution build passed with 0 warnings/errors; Avalonia UI/extension tests passed 33/33; Studio ViewModel tests passed 74/74; documentation/fixture validation passed for 13 Markdown files; git diff --check passed (line-ending normalization warnings only). The complete solution regression suite and interactive desktop verification were not run. Settings persistence still has the previously documented visual and interactive acceptance gaps.

- Scenario Designer typed action settings (2026-12-13): built-in string properties (deviceId, state, ruleId, eventId, faultId and name), bounded integer properties (delayMs, timeoutMs and iterations), and assertion kind now use typed controls with JSON synchronization. Invalid primitive input preserves the last valid canonical setting and shows inline feedback; unknown extension fields and structured/composite values remain JSON-editable. ViewModel and production route tests cover text, integer and assertion-choice controls. The production route screenshot and reference comparisons were refreshed. Visual differences remain documented and visual acceptance is pending. Release build passed with 0 warnings/errors; Studio ViewModel tests passed 79/79; Avalonia UI/extension tests passed 33/33; documentation validation passed for 13 Markdown files. Full solution regression and interactive scenario execution/picker tests were not run. Composite action editing and per-step run history were open at the time of this entry.

- Scenario Designer per-step run results (2026-12-13): replaced the placeholder latest-result row with a production-bound list of actual scenario runner results: sequence, nested path, step ID, action ID, status, elapsed time and sanitized failure code. The latest run status is retained independently from validation/status messages. Rendering is bounded to 2,000 rows and reports truncation; the empty state explicitly says no scenario run has produced results. Added projection tests using actual ScenarioStepResult values and production route checks for the empty state. Recaptured the 1536 × 1024 production scenario screenshot and regenerated reference-left/50% overlay comparisons; major shell, layout and control-density differences remain. Release build passed with 0 warnings/errors; Studio ViewModel tests passed 80/80; Avalonia UI/extension tests passed 33/33; documentation validation passed for 13 Markdown files; git diff --check passed (Git line-ending normalization warnings only). A successful run through the Avalonia UI and native picker interactions remain unverified; the full solution regression suite was not run.
- Scenario Designer runtime run-history verification (2026-12-13): added a production Avalonia test that loads the existing loopback HTTP demo workspace, starts the actual simulation, runs a temporary three-step scenario through the configured Studio simulation controller, verifies Passed plus three Succeeded step rows/durations, and captures `scenarios-run-history-headless.png`. The raw runner report is no longer displayed in the selected-step status area; the UI displays its concise status and duration while the complete report is sent to Test Sessions. Temporary scenario data and the running simulation are cleaned up in `finally`. Reference-left and 50% overlay comparisons for the populated run state are in `comparisons/scenarios-run-history-*`. Release solution build passed with 0 warnings/errors; Studio ViewModel tests passed 80/80; the complete Avalonia test project passed 34/34; documentation/fixture validation passed for 13 Markdown files; `git diff --check` passed with Git line-ending normalization warnings only. Native OS scenario pickers, full solution regression and visual acceptance remain open.
- Scenario Designer graphical loop-body editing (2026-12-13): added graphical child-step add/remove, ID/action editing and settings editing for a selected loop, with recursive canonical serialization and preservation of unknown nested step metadata. Expanded the production route test to edit/save loop children and execute a two-iteration loop with two delay children against the real local HTTP simulation; the actual report displays seven successful rows and captures `scenarios-run-history-headless.png`. Fresh reference-left comparison and 50% overlay are in `docs/studio/avalonia-migration/comparisons/scenarios-run-history-*`. Release solution build passed with 0 warnings/errors; Studio ViewModel tests passed 80/80; the complete Avalonia test project passed 34/34; documentation/fixture validation passed for 13 Markdown files; `git diff --check` passed (Git line-ending normalization warnings only). The graphical body editor is one level deep; nested loop-in-loop and parallel branch editing remain JSON-only. Native OS scenario pickers, full solution regression and visual acceptance remain open.
- Scenario Designer graphical parallel branches (2026-12-13): added graphical branch add/remove and per-branch delay step editing with canonical `settings.branches` synchronization, including preservation of extension metadata and empty branch arrays. Extended the production test to edit three parallel branches and execute them alongside the loop through the real local HTTP simulation; all actual step results succeeded. Refreshed production screenshot and reference-left/50% overlay comparisons are at `docs/studio/avalonia-migration/screenshots/scenarios-run-history-headless.png` and `docs/studio/avalonia-migration/comparisons/scenarios-run-history-*`. Release solution build passed with 0 warnings/errors; Studio ViewModel tests passed 80/80; Avalonia tests passed 34/34; documentation/fixture validation passed for 13 Markdown files; `git diff --check` passed (Git line-ending normalization warnings only). Nested composite editing, native OS scenario pickers, full solution regression and visual acceptance remain open.
- Scenario Designer composite ordering controls (2026-12-13): added move-earlier/move-later commands and controls for loop child actions and parallel branch actions. The production route test moves a loop child down and back up, confirming collection order changes before canonical save and successful simulation execution. Latest scenario screenshot and reference comparison artifacts are refreshed. Release solution build passed with 0 warnings/errors; Studio ViewModel tests passed 80/80; Avalonia tests passed 34/34; documentation/fixture validation passed for 13 Markdown files; `git diff --check` passed (Git line-ending normalization warnings only). Nested composite editing, native OS scenario pickers, full solution regression and visual acceptance remain open.
- Scenario Designer nested loop body (2026-12-13): enabled per-step loop child commands, added a second graphical loop-body level with action settings and ordering/removal controls, and made generated child IDs unique across nested loop and parallel workflows. Graphical synchronization now rejects duplicate IDs anywhere in the nested workflow tree instead of checking only top-level actions. Expanded the production runtime test to add an action through the nested loop's own command, preserve recursive JSON, save and execute the nested loop against the actual local simulation. The test passed and captured a fresh 1536 × 1024 production screenshot with actual run results; reference-left and overlay comparisons were regenerated and visually inspected. Release solution build passed with 0 warnings/errors; Studio ViewModel tests passed 80/80; Avalonia tests passed 34/34; docs/fixtures validated for 13 Markdown files; `git diff --check` passed (line-ending normalization warnings only). Deeper nested composites, graphical nested parallel branches, native OS scenario pickers, full solution regression and visual acceptance remain open.
- Scenario Designer nested parallel actions (2026-12-13): added a graphical branch editor for parallel actions inside the second loop-body level, with add/remove branch controls and editable ordered branch actions/settings. Expanded the real simulation test to create a nested parallel branch and confirm its result appears in the runtime history; the latest capture shows 19 actual step results. Fresh reference-left/overlay comparisons were generated and inspected; the nested editor extends below the initial viewport and the route remains substantially different from the reference layout. Release solution build passed with 0 warnings/errors; Studio ViewModel tests passed 80/80; Avalonia tests passed 34/34; documentation/fixture validation passed for 13 Markdown files; `git diff --check` passed (line-ending normalization warnings only). Deeper composites, composites inside parallel branch actions, native OS scenario pickers, full solution regression and visual acceptance remain open.
- Scenario Designer global nested action IDs (2026-12-13): changed top-level and branch action creation to select IDs against the complete recursive loop/parallel workflow and kept recursive synchronization validation for duplicate IDs. Extended the production test to create a top-level generated branch action before a nested parallel action and verify their IDs do not collide; latest capture displays 20 actual results. Reference-left and overlay comparisons were refreshed and inspected. Targeted scenario runtime test passed; Release solution build passed with 0 warnings/errors; Studio ViewModel tests passed 80/80. The full Avalonia test project produced 33 passed and 1 failed: `ProductionFaultInjectionRouteActivatesAndClearsRuntimeWithoutChangingProfileDefinition` (runtime activation reports success but the selected-device and session snapshots still show the declared fault disabled). The failure is outside the changed scenario files and reproduces in isolation; full solution regression is not passing. Documentation and whitespace checks are being rerun. Deeper composites, composites inside parallel branch actions, native OS scenario pickers, full solution regression and visual acceptance remain open.
- Fault activation snapshot verification (2026-12-14): made `StudioSimulationController.SetFaultAsync` update the immutable fault snapshot by explicit index and fail if the requested declaration is missing or if the projected snapshot does not reflect the requested state. Enhanced the route-test failure output with both selected-device and session snapshot state. The prior fault test passed in isolation, and the complete Avalonia test project then passed 34/34. Release solution build passed with 0 warnings/errors; Studio ViewModel tests passed 80/80; docs/fixtures validated for 13 Markdown files; `git diff --check` passed (Git line-ending warnings only). The earlier mismatch did not recur, though its original trigger was not conclusively isolated. Full solution regression, deeper composite editing, native picker verification and visual acceptance remain open.
- Scenario Designer composites inside parallel branches (2026-12-14): added graphical loop-body controls to actions inside a parallel branch, including add/remove/reorder and settings editing. The production simulation test now converts a branch action to a loop, adds a child through its bound command, verifies canonical nested JSON, sees the child in actual execution history, and asserts the nested parallel editor button is rendered and bound; the latest capture shows 21 actual results. Release solution build passed with 0 warnings/errors; Studio ViewModel tests passed 80/80; Avalonia tests passed 34/34; docs/fixtures validated for 13 Markdown files; `git diff --check` passed (line-ending warnings only). Deeper nesting and composites within nested parallel branches remain JSON-only; native picker verification, full solution regression and visual acceptance remain open.
- Stale runtime snapshot race fix (2026-12-14): the Fault Injection production route exposed a queued-poll race in `WorkspaceViewModel.RefreshRuntimeAsync`: snapshots captured before a command could be posted to the UI dispatcher and applied after a newer fault activation snapshot, making the runtime fault appear disabled. Dispatcher callbacks now re-read the current controller snapshot before updating the UI. The targeted production fault test passed 1/1, and the full Avalonia project passed 34/34. `dotnet build SimuKit.Headless.slnf -c Release --no-restore` passed with 0 warnings/errors. Full `dotnet test SimuKit.Headless.slnf -c Release --no-build -m:1 --logger "trx;LogFileName=p19.23-regression.trx"` completed across 28 result files: 239 passed, 0 failed, 5 explicitly skipped (OS-visible serial hardware, combined serial/HTTP SDK integration, and three virtual-port provider PoCs). The server integration project completed 6/6, so the earlier apparent stall did not recur in this serialized run. `./eng/validate-docs.ps1` passed for 13 Markdown files and JSON fixtures; `git diff --check` passed with existing Git line-ending normalization warnings. Native OS picker verification, full visual acceptance, and remaining documented graphical editor limitations are still open.
- Scenario workflow summary and fresh comparison (2026-12-14): aligned the Avalonia workflow table with the reference's Step ID, Action, Device and Details columns. Device and details values are projected from the selected canonical step settings and update when those settings change. The summary ViewModel test passed 1/1, the production empty-state route test passed 1/1, and the actual successful nested scenario run test passed 1/1 with 21 runner-produced results. Empty and successful 1536 × 1024 production screenshots and reference-left/50% overlay comparisons were refreshed under `docs/studio/avalonia-migration`. Visual inspection confirms the added data columns while recording remaining spacing, panel-order, nested-editor height, and shell differences in `visual-review.md`. `dotnet build SimuKit.Headless.slnf -c Release --no-restore` passed with 0 warnings/errors; Studio ViewModel tests passed 81/81; Avalonia UI tests passed 34/34. Docs and whitespace checks are being rerun for this increment. Broader nested composites remain JSON-only and full visual acceptance is pending.
- Independent Avalonia companion consumer (2026-12-14): added `samples/SimuKit.Studio.EditorCompanion.Sample`, built against only the public platform-neutral editor contracts and Avalonia presenter contracts, with a manifest copied to Release output. The test deploys the compiled consumer output into a temporary explicitly trusted directory, loads it through production Studio composition, resolves contribution and presenter from their production catalogs, verifies its schema, and confirms the collectible load context unloads. Existing tests continue to verify default-disabled loading and trust rejection. The independent-consumer production-host test passed 1/1, the complete Avalonia test project passed 35/35, and `dotnet build SimuKit.Headless.slnf -c Release --no-restore` passed with 0 warnings/errors. Sample usage and the trust boundary are documented in `samples/SimuKit.Studio.EditorCompanion.Sample/README.md`, `docs/08-studio.md`, and the migration roadmap. This verifies a Studio UI companion, not an independently packaged runtime plugin; broader ecosystem compatibility and user review remain open.
- Scenario composite editor density refinement (2026-12-14): primary and additional loop bodies, primary and additional parallel branches, and loops inside parallel branches now open as collapsed expanders while retaining their graphical editors. The production successful-run test verifies collapsed defaults, expands each loop/parallel editor, checks the nested add commands, switches between loop and parallel selections, and captures the 21 actual runner results with the default compact layout. The fresh screenshot and reference-left/50% overlay were inspected; the selected-step controls and start of run history fit in the 1024 px viewport, while the remaining history rows extend below it and the selected panel has unused blank area. Major composition differences remain against `Scenarios.png`. Release headless build passed with 0 warnings/errors; Avalonia tests passed 35/35; Studio ViewModel tests passed 81/81; docs validation passed for 13 Markdown files and JSON fixtures; `git diff --check` passed with existing line-ending normalization warnings. Visual and user acceptance remain pending.
- Headless regression after Avalonia scenario editor changes (2026-12-14): `dotnet test SimuKit.Headless.slnf -c Release --no-build -m:1 --logger "trx;LogFileName=p19.23-scenario-composite-collapsible.trx"` completed across 28 result files with 240 passed, 0 failed, and 5 NotExecuted hardware/provider-dependent tests (245 total). The skipped outcomes are OS-visible serial pair transfer, combined serial/HTTP Testing SDK endpoints, and three virtual-port provider POCs. Server integration completed 6/6 in 26 seconds; network integration completed 4/4. Headless Release build passed with 0 warnings/errors; Avalonia tests passed 35/35; Studio ViewModel tests passed 81/81. Documentation/fixture validation passed for 13 Markdown files and `git diff --check` found no whitespace errors (existing LF/CRLF normalization warnings remain). This regression run covers the independent Avalonia companion test and the collapsed Scenario Designer editors; it does not complete P19.23 visual acceptance or native OS dialog/provider verification.
- Dashboard monitor density refinement (2026-12-14): added a separate six-row Dashboard projection over the actual filtered/paused trace list and bound the Dashboard communication monitor to it. Logs & Traces continues to receive the full bounded collection. The production Dashboard test checks displayed sequence IDs are the latest six real records and verifies the bound monitor item count; it also creates a fresh 1536 × 1024 production screenshot. The reference-left side-by-side and 50% overlay were regenerated and inspected. Monitor panel height now more closely follows the reference; the actual one-device HTTP workspace and metadata-only trace columns remain visual differences. `dotnet build SimuKit.Headless.slnf -c Release --no-restore` passed with 0 warnings/errors; Studio ViewModel tests passed 81/81; Avalonia tests passed 35/35; docs validation passed for 13 Markdown files; `git diff --check` passed with existing line-ending normalization warnings. Overall Dashboard and user visual acceptance remain pending.
- Dashboard communication row spacing (2026-12-14): aligned the monitor header and row minimum height to 36 px. A first capture exposed stacked inner/outer height constraints producing approximately 49 px rows; removing the redundant inner minimum restored a measured visual row cadence near 36 px. The final production screenshot and reference-left/50% comparison were regenerated and inspected. The monitor's row height is closer to the approved reference; its vertical start still reflects the actual one-device workspace. Headless Release build passed with 0 warnings/errors, Studio tests passed 81/81, Avalonia tests passed 35/35, docs validation passed for 13 Markdown files and JSON fixtures, and `git diff --check` found no whitespace errors (Git line-ending warnings only). Dashboard visual acceptance remains pending.
- Dashboard Add Device workflow (2026-12-14): added a production Avalonia name/transport dialog and `WorkspaceViewModel.AddDeviceCommand`. It creates schema-compatible starter HTTP or virtual Serial profile JSON plus the workspace device reference in memory, preserves unknown workspace JSON properties, selects the new profile and relies on the existing workspace Save operation for disk persistence. It refuses changes without a workspace or during an active session. Two ViewModel cases verify both transport drafts, save, reload, and retained workspace extensions; the rendered Dashboard test verifies the visible button has a command binding. Fresh production capture at 1536 × 1024 and reference-left/50% comparisons were regenerated and inspected. `dotnet build SimuKit.Headless.slnf -c Release --no-restore` passed with 0 warnings/errors; Studio ViewModel tests passed 83/83 before the save/reload extension, followed by focused Add Device tests 2/2; Avalonia tests passed 35/35, including the Dashboard screenshot case. Dashboard visual acceptance remains pending because sample data density and payload columns still differ from the reference.
- Dashboard saved and runtime fault controls (2026-12-14): the Dashboard now has a collapsed saved-definition editor and inline active-session selector, registered strategy/duration display, and inject/clear controls. Inject and clear call the existing runtime commands and only enable for matching fault definitions declared in the active device snapshot. Strategy/duration editing is disabled while a session is active; edits synchronize to the selected saved profile and apply when the next session starts. The production render/runtime test activates and clears the real demo fault, verifies profile JSON remains unchanged, and verifies type/duration editing is enabled after stopping the session. Fresh production screenshot and reference-left/50% comparisons were regenerated and inspected. `dotnet build SimuKit.Headless.slnf -c Release --no-restore` passed with 0 warnings/errors; Studio ViewModel tests passed 83/83; Avalonia tests passed 35/35 after the direct-action and stopped-session assertions; `git diff --check` found no whitespace errors (existing line-ending normalization warnings only). Remaining Dashboard differences include the one-device versus three-device data density, metadata-only trace table, and right-panel proportions/content. Dashboard visual acceptance remains pending.
- Dashboard runtime state card (2026-12-14): added a compact Device state/Latest activity card bound to the selected runtime snapshot and trace; it shows an explicit no-session label and does not expose arbitrary runtime variable values. The Avalonia production Dashboard test verifies both rendered labels equal the current ViewModel projections. Fresh 1536 × 1024 screenshot and reference-left/50% comparisons were regenerated and inspected. Headless Release build passed with 0 warnings/errors; Studio ViewModel tests passed 83/83; Avalonia tests passed 35/35; `git diff --check` found no whitespace errors (existing line-ending normalization warnings only). Remaining differences include actual workspace data density, metadata-only trace rows, and right-panel arrangement/content compared with the reference. Dashboard visual acceptance remains pending.
- Dashboard traffic table layout (2026-12-14): changed the Dashboard monitor to separate time, device, RX/TX/Event direction, and a metadata-only record summary containing kind, byte length and diagnostic code. No payload content is inferred or exposed. ViewModel tests verify the label/summary projections from actual records; the production render test verifies the header and summaries bind. Refreshed the 1536 × 1024 screenshot and reference-left/50% comparison and visually inspected them. `dotnet build SimuKit.Headless.slnf -c Release --no-restore` passed with 0 warnings/errors; Studio tests passed 83/83; Avalonia tests passed 35/35; `git diff --check` found no whitespace errors (Git emitted existing LF/CRLF normalization warnings only). Remaining differences include missing actual payload/HEX/ASCII data, sample data density and table text proportions. Dashboard visual acceptance remains pending.
- P19.23 Protocol Designer packet diagram offsets (2026-12-14): packet field and checksum tiles now render their configured byte offsets alongside type, width and value-source metadata. The production Avalonia route test asserts rendered offsets from an encoded sample and regenerated the 1536 × 1024 screenshot plus reference-left/50% comparison, which were inspected. `dotnet build SimuKit.Headless.slnf -c Release --no-restore -v:q` passed with 0 warnings/errors; Avalonia tests passed 35/35; `./eng/validate-docs.ps1` passed for 13 Markdown files and JSON fixtures; `git diff --check` found no whitespace errors (existing Git line-ending normalization warnings only). This improves packet interpretation; visual acceptance and the broader Protocol Designer and P19.23 milestones remain in progress.
- P19.23 State/Event graphical action ordering (2026-12-14): added per-action move-earlier/move-later commands to the production Avalonia event editor. Collection reordering feeds the existing profile synchronization path, preserving action execution order in canonical JSON. The production route test moves a configured state action before another event action, verifies its saved JSON position, then moves it back; it also checks both row controls are bound to the real commands. Fresh 1536 × 1024 screenshot and reference-left/50% comparisons were regenerated and inspected. Headless Release build passed with 0 warnings/errors; Studio tests passed 83/83; Avalonia tests passed 35/35; docs/JSON fixture validation passed for 13 Markdown files; `git diff --check` found no whitespace errors (existing Git line-ending normalization warnings only). Deeper scheduled-event support, editor visual gaps, native UI verification, full regression and user acceptance remain open.
- P19.23 State/Event action move-boundary state (2026-12-14): the graphical move-earlier/move-later commands now disable when an action is already at the corresponding collection boundary. CanExecute refreshes when selecting an event or when its action list changes. The production route test verifies first/last boundaries and the updated state after moving an action and restoring its order. Latest production screenshot and reference-left/overlay comparison were refreshed and inspected. Headless Release build passed with 0 warnings/errors; Studio tests passed 83/83; Avalonia tests passed 35/35; docs/JSON validation passed for 13 Markdown files; `git diff --check` found no whitespace errors (existing Git line-ending normalization warnings only). Visual acceptance, full solution regression, and broader migration milestones remain open.
- P19.23 State/Event graphical parameter constraints (2026-12-14): replaced free-text event parameter types with the generic behavior engine supported scalar type selector (`string`, `integer`, `number`, `boolean`) and added an explicit allowed-values constraint toggle. Turning the toggle off removes `allowedValues` from the synchronized canonical event definition; turning it back on retains and validates the existing JSON array. The production State Designer test verifies supported options, constraint toggling, JSON synchronization, and retention of unknown per-parameter extension fields. Refreshed the production screenshot and reference comparison; the allowed-values array remains a compact JSON editor and the event panel still differs substantially from the reference. Headless Release build passed with 0 warnings/errors; Studio tests passed 83/83; Avalonia tests passed 35/35; docs/JSON validation passed for 13 Markdown files; `git diff --check` found no whitespace errors (existing Git line-ending normalization warnings only). Full solution regression and visual acceptance remain open.
- P19.23 State/Event graphical allowed-value editor (2026-12-14): replaced the event parameter allowed-values JSON array textbox with a bounded scrollable scalar list and Add/Remove commands. The view model parses and serializes values according to the selected supported type (`string`, `integer`, `number`, `boolean`), preserves canonical JSON on invalid input, reports an inline diagnostic, and retains advanced whole-event JSON editing. The production Avalonia route test checks command bindings, real profile row projection, add/remove, numeric JSON output, invalid-input preservation, and existing extension-property retention. Refreshed and inspected the 1536 × 1024 production screenshot and reference comparison. Headless Release build passed with 0 warnings/errors; Studio tests passed 83/83; Avalonia tests passed 35/35; docs/JSON fixture validation passed for 13 Markdown files; `git diff --check` found no whitespace errors (existing Git line-ending normalization warnings only). Broader State/Event requirements, full solution regression, native desktop verification, and visual acceptance remain open.
- P19.23 State diagram viewport controls (2026-12-14): added bounded zoom in/out, reset-view, and right/middle-drag pan to the production Avalonia state Canvas. Zoom is centered on the viewport and pan is bounded; transforms remain view-only and are not written into profiles. The production Avalonia route test activates zoom and reset and verifies scale returns to 100%; the screenshot and side-by-side/overlay comparisons were refreshed and inspected. The headless test does not synthesize the pan gesture, which remains unverified interactively. Headless Release build passed with 0 warnings/errors; Studio tests passed 83/83; Avalonia tests passed 35/35; docs/JSON fixture validation passed for 13 Markdown files; `git diff --check` found no whitespace errors (existing Git line-ending normalization warnings only). Full solution regression and visual acceptance remain open.
- P19.23 State/Event variable type selector (2026-12-14): replaced free-text behavior variable types in the Avalonia State Designer with the seven JSON kinds supported by Studio profile loading and semantic validation. Initial-value JSON remains editable; existing validation checks that the selected type matches that value. The production route test verifies the rendered selector, selected model value, and the actual model type option list. Fresh production screenshot and reference-left/50% comparison were regenerated and inspected. Headless Release build passed with 0 warnings/errors; Studio tests passed 83/83; Avalonia tests passed 35/35; docs/JSON fixture validation passed for 13 Markdown files; `git diff --check` found no whitespace errors (existing Git line-ending normalization warnings only). Full solution regression and visual acceptance remain open.
- P19.23 State/Event optional required-state control (2026-12-14): added an Avalonia `Any state` button for clearing a device event optional `requiredState` constraint. The bound ViewModel command removes that property from canonical profile JSON, is disabled when the requirement is already empty, and refreshes CanExecute when the selected event or state constraint changes. The production route test verifies control binding, JSON removal, disabled state, and availability after restoring the selected state. Fresh production screenshot and reference-left/50% comparison were regenerated and inspected. Headless Release build passed with 0 warnings/errors; Studio tests passed 83/83; Avalonia tests passed 35/35; docs/JSON fixture validation passed for 13 Markdown files; `git diff --check` found no whitespace errors (existing Git line-ending normalization warnings only). Full solution regression, remaining event capabilities, and visual acceptance remain open.
- P19.23 State Designer variable row deletion (2026-12-14): added per-row removal controls in the production Avalonia behavior variable editor and extended the existing deletion command to target the row item while preserving its reference-safety checks. The State Designer production-route test verifies a variable referenced by an event cannot be deleted and a newly added unreferenced variable can be removed. A fresh 1536 × 1024 screenshot and reference-left/50% comparison images were regenerated and inspected. Headless Release solution build passed with 0 warnings/errors; Avalonia tests passed 35/35; Studio tests passed 83/83; docs/JSON fixture validation passed for 13 Markdown files; `git diff --check` found no whitespace errors (Git printed existing line-ending normalization warnings). Full solution regression, native desktop verification and visual/user acceptance remain open.
- P19.23 State Designer transition removal (2026-12-14): connected each graphical transition row to its backing profile source. Removing a rule transition clears only its `transitionTo` field; removing an event transition removes only its corresponding `setState` action. Rules/events and their unrelated behavior remain. The Avalonia production route test verifies both source types and retained configurations. Fresh 1536 × 1024 screenshot, reference-left comparison and 50% overlay were regenerated and visually inspected. Headless Release solution build passed with 0 warnings/errors; Avalonia tests passed 35/35; Studio tests passed 83/83; docs/JSON fixture validation passed for 13 Markdown files; `git diff --check` found no whitespace errors (Git printed existing line-ending normalization warnings). Full regression, native desktop verification and visual/user acceptance remain open.
- P19.23 State Designer rename control (2026-12-14): added an editable selected-state name field to the production Avalonia route. It uses the existing validated synchronization path, including profile reference updates and rejection of duplicate or empty state names. The production route test edits the rendered control, confirms `behavior.states` JSON updates, then restores the state name. A fresh 1536 × 1024 screenshot and reference-left/50% comparison were generated and inspected. Headless Release build passed with 0 warnings/errors; Avalonia tests passed 35/35; Studio tests passed 83/83; docs/JSON validation passed for 13 Markdown files; `git diff --check` found no whitespace errors (Git printed existing line-ending warnings). Overall State/Event layout fidelity and full migration verification remain open.
- P19.23 State/Event action target editor (2026-12-14): exposed `target` and `expression` fields in each Avalonia event action row. The production route test edits the target of the loaded profile's `send` action and confirms the canonical event JSON contains it. That test exposed and fixed an existing ViewModel serializer omission that silently dropped event action targets; clearing a target now removes its JSON field. Refreshed and inspected the State Designer screenshot comparisons. Headless Release build passed with 0 warnings/errors; Avalonia tests passed 35/35; Studio tests passed 83/83; docs/JSON validation passed for 13 Markdown files; `git diff --check` reported no whitespace errors (existing line-ending warnings). Full regression and visual/user acceptance remain open.
- P19.23 State/Event action editor visual and synchronization review (2026-12-14): the action target and expression row layout was refreshed at 1536 × 1024 and compared side-by-side with the immutable reference; the right editor remains vertically denser and scrolls below the captured viewport. Production route coverage confirms a graphical send target edit is preserved in profile JSON. Validation after the completed slice: headless Release build passed with 0 warnings/errors; Avalonia tests passed 35/35; Studio tests passed 83/83; docs/JSON fixture validation passed for 13 Markdown files; `git diff --check` found no whitespace errors (existing line-ending warnings). Full solution regression and final visual acceptance remain open.
- P19.23 Rules matcher selector (2026-12-14): replaced the Avalonia Rules editor's free-text matcher ID with a selector containing the generic behavior engine's supported matcher kinds (`http`, `hex`, `ascii`). The production route test asserts the provided choices, selects HTTP through the rendered control, and continues to validate canonical profile synchronization and isolated rule preview. Fresh 1536 × 1024 production screenshot, reference-left comparison and 50% overlay were regenerated and inspected. Headless Release build passed with 0 warnings/errors; Avalonia tests passed 35/35; Studio tests passed 83/83; docs/JSON validation passed for 13 Markdown files; `git diff --check` found no whitespace errors (Git printed existing line-ending warnings). Full solution regression and visual/user acceptance remain open.
- P19.23 Rules condition selectors (2026-12-14): replaced free-text condition kind and operation fields with generic engine-supported selectors (`state`/`variable`; `equals`/`notEquals`/`greaterThan`/`lessThan`). State conditions hide the variable comparison and value inputs; variable conditions reveal them. The production Rules route test verifies rendered options and visibility changes while continuing to validate JSON synchronization and rule preview. Screenshot comparisons and complete validation are pending at this checkpoint.
- P19.23 Rules condition reference selectors (2026-12-14): replaced the condition-name free-text field with profile-backed selectors. State conditions draw options from declared behavior states; variable conditions draw from declared variables. Kind changes update visibility for the matching source list and operation/value controls. Name options are cached and notify only on actual name changes, preserving condition selections across unrelated rule profile synchronization. The production route test selects a state and variable through the rendered controls and verifies that rule actions continue synchronizing. Fresh 1536 × 1024 screenshot, reference-left comparison and 50% overlay were regenerated and inspected. Headless Release build passed with 0 warnings/errors; Avalonia tests passed 35/35; Studio tests passed 83/83; docs/JSON validation passed for 13 Markdown files; `git diff --check` found no whitespace errors (Git printed existing line-ending warnings). Full solution regression and visual/user acceptance remain open.
- P19.23 Rule transition state selector (2026-12-14): replaced the Rules editor's free-text `transitionTo` field with a profile-backed selector and explicit empty option to clear the optional transition. The production route test selects `Enabled`, clears the selection, restores it, and verifies canonical JSON retains the destination. The option list uses the same change-aware state-name cache as rule condition selectors. Fresh 1536 × 1024 screenshot, reference-left comparison and 50% overlay were regenerated and visually inspected. Headless Release build passed with 0 warnings/errors; Avalonia tests passed 35/35; Studio tests passed 83/83; docs/JSON validation passed for 13 Markdown files; `git diff --check` found no whitespace errors (Git printed existing line-ending warnings). Full regression and visual/user acceptance remain open.

- P19.23 Rules response headers (2026-12-15): added graphical add/edit/remove controls for HTTP JSON response headers to the Avalonia Rules response builder, reusing the existing profile-backed ViewModel and synchronization path. The production route test adds a response header through the rendered control and verifies saved canonical response JSON plus the bound remove command. Fresh 1536 × 1024 production screenshot and reference-left/50% comparisons were regenerated and visually inspected. `dotnet build SimuKit.Headless.slnf -c Release --no-restore -v:q` passed with 0 warnings/errors; Avalonia Release tests passed 35/35 and Studio ViewModel tests passed 83/83 (0 skipped); `eng/validate-docs.ps1` validated 13 Markdown files and JSON fixtures; `git diff --check` found no whitespace errors (Git printed existing line-ending normalization warnings). Full solution regression, native desktop verification and visual/user acceptance remain open.

- P19.23 Rules JSON response body mode (2026-12-15): exposed the existing JSON-versus-text body setting with a graphical checkbox, multiline Consolas editor and malformed-JSON feedback. The production route test confirms an object body synchronizes to profile JSON, malformed edits preserve the last valid response/profile, and valid correction clears the error. Fresh 1536 × 1024 Rules screenshot and reference-left/50% comparisons were generated and inspected. Headless Release build passed with 0 warnings/errors; Avalonia tests passed 35/35 and Studio ViewModel tests passed 83/83 (0 skipped); documentation validation passed for 13 Markdown files/JSON fixtures; `git diff --check` found no whitespace errors (Git printed existing line-ending normalization warnings). Visual acceptance remains pending because the expanded response panel clips lower dry-run content and differs from the reference layout.

- P19.23 Rules enable/disable (2026-12-15): added optional `enabled` boolean support end-to-end. Existing profiles default to enabled; disabled rules remain configured but are skipped by generic runtime matching. The Avalonia editor exposes the flag next to priority; the device profile schema and configuration guide now specify compatibility semantics. Added engine coverage for fall-through to a lower-priority rule and production-route coverage for checkbox/profile synchronization. Fresh Rules production screenshot and reference-left/50% comparisons were regenerated and inspected. `dotnet build SimuKit.Headless.slnf -c Release --no-restore -v:q` passed with 0 warnings/errors; generic behavior tests passed 13/13, Avalonia tests 35/35, Studio ViewModel tests 83/83 and Configuration tests 9/9 (0 skipped). Documentation validation passed for 13 Markdown files and JSON fixtures; `git diff --check` found no whitespace errors (Git printed existing line-ending normalization warnings). Visual acceptance remains pending.

- P19.23 Rules default response (2026-12-15): added a graphical profile-level unmatched-response card with enable/disable, JSON and binary representations, status/content type, body, encoding, delay and framing. Default response fields load from and save to canonical profile JSON; malformed JSON edits preserve the last valid profile. Production-route coverage verifies existing binary settings load, JSON mode toggles field visibility, changes persist, removing the fallback deletes only `defaultResponse`, and an unmatched dry run returns the configured fallback. The card now collapses on entry to preserve space for the rule editor and dry run, with production-route coverage for both states. Fresh Rules screenshot and reference-left/50% comparisons were regenerated and visually inspected. Headless Release build passed with 0 warnings/errors; Avalonia tests passed 35/35 and Studio ViewModel tests 83/83 (0 skipped); documentation/fixture validation passed for 13 Markdown files; `git diff --check` found no whitespace errors (Git printed existing line-ending normalization warnings). The Rules layout still differs materially from the reference; visual acceptance remains pending.

- P19.23 Rules action selectors (2026-12-15): replaced free-text action type and variable fields in the Avalonia Rules editor with generic-engine action choices and profile-backed variable choices; setState uses a state selector and serializes its selected name as JSON. Unknown existing action IDs remain available in their row, preserving forward-compatible editing. The production route test verified setVariable/variable selection and a setState/Jammed action saved to profile JSON; it also exposed and fixed rule action serialization that omitted setState/increment values. Fresh Rules screenshot and reference-left/50% comparisons were regenerated and inspected. Avalonia tests passed 35/35 and Studio ViewModel tests 83/83 (0 skipped); documentation validation passed for 13 Markdown files; `git diff --check` found no whitespace errors (existing line-ending normalization warnings). A later rerun of `dotnet build SimuKit.Headless.slnf -c Release --no-restore -v:q` passed with 0 warnings/errors after the untracked integration test was corrected. The Rules screen's overall layout still differs materially from the reference.

- P19.23 Rules send action fields (2026-12-15): added a conditional encoding selector for generic send actions and persisted the selected encoding with its JSON value. Existing unknown action encodings are retained unless the action was explicitly changed from send, avoiding loss of extension properties. The production-route test selects UTF-8 and verifies send/encoding/value in saved profile JSON, then restores the original rule action. Latest Avalonia tests passed 35/35; Studio ViewModel tests passed 83/83; headless Release build passed with 0 warnings/errors. Fresh production screenshot and reference-left/50% comparisons were regenerated and visually inspected; visual acceptance remains pending.

- P19.23 Rules callback/script action fields (2026-12-15): extended the production Avalonia route test to select callback and script through the rendered action type control, verify callback target and script expression/variable fields become available, and confirm those values synchronize to canonical rule JSON. The test restores the original setVariable action before continuing the existing rule interaction assertions. `dotnet test tests/Unit/SimuKit.Studio.Desktop.Tests/SimuKit.Studio.Desktop.Tests.csproj -c Release --no-restore -v:q` passed 35/35 with 0 skipped. The test regenerated the 1536 × 1024 Rules production screenshot; fresh reference-left and 50% overlay comparisons were regenerated and inspected. Documentation/JSON validation passed for 13 Markdown files; `git diff --check` found no whitespace errors (Git printed existing line-ending normalization warnings). This verifies editor binding and serialization only; callback/script runtime behavior and Rules visual acceptance remain separately tracked.

- P19.23 Rules header dry run (2026-12-15): added the reference-positioned `Dry run` header button, bound to the same existing isolated behavior preview command as the panel action. The rendered production route test verifies both controls share the real command and executes the preview through the new header control, asserting the matching HEX response. Avalonia tests passed 35/35 with 0 skipped. A fresh 1536 × 1024 production Rules screenshot and reference-left/50% comparisons were regenerated and inspected; the button placement now matches the reference header, while panel content/density and overall Rules layout remain materially different. Documentation/JSON validation and `git diff --check` passed.

- P19.23 Rules response panel compaction (2026-12-15): moved the collapsed default-response expander into the existing response-builder panel, removing a separate bordered card and its padding while preserving the same profile-backed controls. Existing production-route assertions verify the default expander remains collapsed on entry, can be opened and edited, and synchronizes fallback JSON; the screenshot test captures the compacted layout. Avalonia tests passed 35/35 with 0 skipped. Fresh production screenshot and reference-left/50% comparisons were regenerated and inspected: Dry run now begins about 36 px higher, closer to the reference, while lower viewport clipping and the broader panel/editor composition remain. The docs validator passed for 13 Markdown files/fixtures and `git diff --check` found no whitespace errors.

- P19.23 Rules dry-run viewport compaction (2026-12-15): moved method/path, payload, raw HEX, HTTP metadata and initial state inputs into a collapsed `Sample request` expander; kept the real Run action and preview result visible. Added names to method/path editors and production-route checks for the expander's collapsed initial state, accessible inputs when expanded, command execution and matched result. Avalonia tests passed 35/35 with 0 skipped. A fresh 1536 × 1024 production screenshot and reference-left/50% comparisons were regenerated and inspected: the entire Dry run card now fits in the capture viewport and its result is visible, though the card remains taller than the reference. Documentation/JSON validation passed for 13 Markdown files; `git diff --check` found no whitespace errors.

- P19.23 Rules HTTP matcher constraints (2026-12-15): exposed the existing HTTP request content type, required headers, query parameters, and JSONPath body conditions through a collapsed matcher-specific graphical expander. Each collection uses the existing add/remove commands and profile synchronization; matcher changes notify the visibility binding. The production route test adds a header, query requirement and body condition through rendered controls, checks saved canonical JSON, then confirms the isolated engine preview matches and rejects altered request conditions. Avalonia tests passed 35/35 with 0 skipped. Fresh Rules production screenshot and reference-left/50% comparisons were regenerated and inspected; the optional editor remains collapsed in the default view to preserve density. Documentation/JSON validation passed for 13 Markdown files; `git diff --check` found no whitespace errors.

- P19.23 Rules HTTP matcher editor verification (2026-12-15): the production Avalonia route now exposes the existing content type/header/query/body match models through `HTTP request constraints`. Its integration path edits each graphical field, confirms canonical JSON persistence and validates actual rule matching through the registered preview service with positive and negative requests. `dotnet test tests/Unit/SimuKit.Studio.Desktop.Tests/SimuKit.Studio.Desktop.Tests.csproj -c Release --no-restore -v:q` passed 35/35 with 0 skipped. The regenerated 1536 × 1024 Rules screenshot and reference-left/50% comparisons were visually inspected; the optional section stays collapsed and the full rule/result layout remains visible. `eng/validate-docs.ps1` passed for 13 Markdown files and JSON fixtures; `git diff --check` found no whitespace errors (line-ending normalization warnings only).

- P19.23 Rules HTTP constraint error/recovery checks (2026-12-15): extended the rendered production-route test to add a duplicate request header, verify a specific validation diagnostic is shown while the last valid profile JSON remains unchanged, then remove the invalid row through its bound per-row command and verify the valid profile is retained. The focused Rules route passed 1/1 and the Avalonia suite passed 35/35 with 0 skipped. Fresh Rules capture and reference comparison were regenerated and visually inspected. Documentation/JSON validation passed for 13 Markdown files; `git diff --check` found no whitespace errors.

- P19.23 State/Event typed action editor (2026-12-15): replaced event action free-text type/variable/value/target/expression rows with the shared action selector and type-specific controls for declared variables, states, JSON values, send encoding, callback/send target, and script expression. Existing move-up, move-down and row removal commands remain bound. Canonical event synchronization now persists send value/encoding and callback body; empty hidden selector values no longer trigger null-reference failures during unrelated model edits. The production route test selects `setState` and a declared state, verifies send target/encoding/value preservation, creates and serializes a callback body/target, removes that temporary action, and checks ordering controls continue to operate. Initial test execution found stale restore assets because the active working tree includes a Webhooks project outside the headless filter; `dotnet restore SimuKit.sln --disable-parallel` resolved the graph. Verification: focused State Designer route passed 1/1; Avalonia tests 35/35; Studio tests 83/83; headless Release build and full Windows solution Release build passed with 0 warnings/errors; documentation/JSON validation passed for 13 Markdown files and `git diff --check` found no whitespace errors (line-ending normalization warnings only). Fresh State/Event screenshot and reference comparisons were regenerated and inspected; the event editor remains denser and lower than the reference. Native-window runtime and visual acceptance remain pending.

- Payment gateway Simulator pack integration (2026-12-15): adapted the supplied ten profiles to the canonical `device.schema.json`/`simulator.schema.json`, current HTTP and generic behavior plugin IDs, loopback ephemeral ports, and current event/fault expressions. Added `examples/Simulators/PaymentGateways/` with ten profiles, canonical combined workspace, catalog, request fixtures, usage/coverage guide, plus root README usage. Added real Kestrel-backed integration coverage for all ten ordered supplied fixture flows and Stripe decline, pending, synthetic upstream 503, invalid capture state, and configured delay. No public contracts, core behavior, or Studio code changed; no external payment hosts are contacted. `dotnet run --project src/Apps/SimuKit.Cli --no-restore -- validate examples/Simulators/PaymentGateways/simulator.json` passed and reported 10 devices. `dotnet test tests/Integration/SimuKit.Http.IntegrationTests/SimuKit.Http.IntegrationTests.csproj -c Release --no-restore -m:1` passed 6/6. Full `dotnet restore SimuKit.sln --disable-parallel` passed; `dotnet build SimuKit.sln -c Release --no-restore -m:1` passed with 0 warnings/errors; `dotnet test SimuKit.sln -c Release --no-build -m:1` completed with 327 passed, 0 failed, 5 skipped. The five skips are existing OS serial/virtual-port prerequisite tests. Vendor SDK compatibility and broader provider API fidelity are not claimed; the Studio has no distinct payment template library, so the workspace is available through existing file-based flows.
- P19.23 per-device row lifecycle controls (2026-12-17): added a single state-dependent Start/Stop action to each device row in Dashboard and Devices. Each action passes its row’s device model to the existing serialized individual-device lifecycle workflow; enabled state reflects device enablement, active-session membership, and lifecycle busy state. Removed selected-device Start/Stop buttons from the Devices detail panel. Production Avalonia route coverage verifies command binding and starts/stops one row while leaving another device stopped. Verification: `dotnet build SimuKit.Headless.slnf -c Release --no-restore -m:1 -v:q` succeeded with 0 warnings/errors; Avalonia UI tests passed 35/35; `git diff --check` passed (Git reported existing LF-to-CRLF normalization warnings). Native-window runtime and visual acceptance remain separately pending.
- P19.23 device inventory row actions (2026-12-17): removed the Selected device detail panel from Devices, added per-row Edit and Live controls actions alongside Start/Stop, and moved Protocol designer to the inventory panel footer. Edit chooses the HTTP or Serial editor from the selected row's transport (other transports open Protocol Designer); Edit and Live controls select that row before navigation. Production Avalonia route coverage verifies the row command bindings and selected-device navigation. Verification: headless Release build passed with 0 warnings/errors; Avalonia tests passed 35/35 with 0 skipped.
- P19.23 Profiles workspace save action (2026-12-17): made the Profiles route's workspace-level save action explicit with a prominent `Save workspace` button bound to the existing `Workspace.SaveCommand`. Production route coverage verifies the label, command and enabled state with a loaded workspace. Verification: headless Release build passed with 0 warnings/errors; focused Profiles route test passed 1/1.
- P19.23 workspace file row actions (2026-12-17): added Edit and Validate buttons to each workspace file row. Edit selects the profile and opens its Serial or HTTP editor based on its transport, using Protocol Designer for other transports; Validate saves pending changes and runs the canonical workspace loader, which validates the selected profile together with its workspace references. Production route coverage checks row command bindings, profile selection/navigation and validation status. Verification: headless Release build succeeded with 0 warnings/errors; Avalonia tests passed 35/35 with 0 skipped.
- Repository-wide Device → Simulator terminology migration (2026-12-17): renamed the SimuKit-managed component across public contracts, engine/runtime, plugins, SDK, CLI, server DTOs/routes, Studio, workspace/profile schema, examples, and current user/developer documentation. Canonical workspace collections and scenario references now use `simulators`/`simulatorId`; the profile schema is `schemas/simulator-profile.schema.json`. Added explicit import normalization for legacy `devices` and `deviceId` input with conflict diagnostics, report/capture compatibility, and the plugin contract major version bump to 2. Physical hardware, OS serial/USB terminology, external protocol fields, and historical documents remain explicit exceptions. Added ADR-0023 and the migration plan/audit.
  Verification: `dotnet restore SimuKit.Headless.slnf` succeeded; `dotnet build SimuKit.Headless.slnf -c Release --no-restore` succeeded with 0 warnings/errors; final `dotnet build SimuKit.Headless.slnf -c Release --no-restore -v:q` succeeded with 0 warnings/errors; final `dotnet test SimuKit.Headless.slnf -c Release --no-build -v:q` exited 0 with no failed tests. Six platform/prerequisite tests were skipped: one serial integration test, three virtual-port POC prerequisite tests, one SDK integration test, and one server integration test. Studio Avalonia headless tests passed 35/35. Recording compatibility coverage caught and fixed case-sensitive normalization of the legacy capture `DeviceId` field. Tracked migration reference screenshots were restored unchanged after headless tests regenerated them. Launched the production Avalonia desktop application on Windows from the Release output; the host reported Application started, and a live 1920 × 1080 window capture was inspected at `docs/studio/avalonia-migration/screenshots/dashboard-windows-runtime-terminology-2026-12-17.png`. The capture shows the current Simulator labels and row-level Start action. The app was closed cleanly afterward. User visual acceptance remains pending; the capture is runtime evidence, not user approval. `eng/validate-docs.ps1` passed (13 Markdown files and JSON fixtures); `git diff --check` passed (Git emitted only LF/CRLF normalization warnings).
- Simulator terminology final audit (2026-12-17): completed a repository-wide scan of active source, configuration, documentation, metadata and scripts. Updated the remaining package tags, server container smoke check, sample event identifier, extension documentation example, recording guidance, current Avalonia roadmap, and ordinary tests/fixtures to use canonical names. Reordered server route registration so `/simulators` is primary; `/devices` remains an explicitly documented v1 compatibility alias. Confirmed the remaining active legacy field/property references are isolated to compatibility normalization/schema and dedicated legacy fixtures; historical ADR/UI baseline records, OS/physical hardware terms and external protocol fields remain unchanged. Verification after these edits: headless Release build passed with 0 warnings/errors; complete `SimuKit.Headless.slnf` suite exited 0 (six environment/prerequisite skips); CLI validated `profiles/simulator.json` (2 simulators) and `examples/Simulators/PaymentGateways/simulator.json` (10 simulators); docs/JSON validation passed for 13 Markdown files; `git diff --check` passed with only Git line-ending normalization warnings. Docker container smoke was not run. Native Windows launch and capture are recorded above; user visual sign-off remains separately pending.
- P19.23 capability and runtime follow-up (2026-12-17): added a persisted Settings preference for confirmation before clearing simulator history; turning it off skips only that prompt and still runs the existing engine clear command. Owned OS virtual-port deletion keeps its explicit confirmation. Scenario graphical loop/parallel additions now enforce the loader's maximum nesting depth of 16. Added production-route assertions for preference persistence/application and the depth boundary. Focused Avalonia UI tests passed 35/35. `dotnet build SimuKit.sln -c Release --no-restore` passed with 0 warnings/errors, including the preserved WPF reference. `dotnet test SimuKit.sln -c Release --no-build -v:q` exited 0 with no failed tests; six prerequisite/platform tests were skipped (Serial integration 1; VirtualPort POC 3 requiring opt-in/configured OS serial pairs or Linux/macOS socat; Testing SDK integration 1 requiring its real providers; Server integration 1 requiring container/server prerequisites). Published the Avalonia app with `dotnet publish src/Apps/SimuKit.Studio/SimuKit.Studio.csproj -c Release --no-restore`; the published app launched on Windows and closed cleanly. The native plugin directory picker opened and was dismissed; plugin trust confirmation was not exercised. Docker validation could not run because the Docker Linux engine named pipe was unavailable. Cross-platform OS/provider checks, full visual comparison/acceptance and user approval remain open.
- P19.23 recursive scenario step selection (2026-12-19): added an Edit action to graphical nested step rows in loop and parallel branch editors. Selecting a nested row opens that exact step in the full properties editor without clearing the top-level workflow table selection. This lets the existing recursive ViewModel editing model reach deeper composite levels through the loader's maximum depth of 16, including composites in parallel branches. The production Scenarios test verified the rendered branch-row button is bound to the nested step command and that invoking it changes the properties-editor selection. Focused nested scenario route passed 1/1; Avalonia UI suite passed 35/35 with 0 skipped. The latest production Scenario screenshot was inspected. `dotnet build SimuKit.Headless.slnf -c Release --no-restore -v:q` passed with 0 warnings/errors.
- P19.23 plugin trust picker start location (2026-12-19): the Avalonia folder picker now resolves the configured preferred plugin directory through `IStorageProvider.TryGetFolderFromPathAsync` and passes an existing folder as `SuggestedStartLocation`; missing/inaccessible preferences fall back to the platform's normal picker location. The Plugin Manager command test verifies the configured path is passed into the async dialog capability and the explicit-approval flow still gates loading. Focused trust approval route passed 1/1. `dotnet build SimuKit.Headless.slnf -c Release --no-restore -v:q` passed with 0 warnings/errors. The full headless suite run exited 1 on `ClearTraceHistoryRetainsMonotonicSequence`; that test passed in an isolated rerun and the complete Engine Integration test project then passed 16/16. The suite also reported 6 environment/platform skips (Serial 1; VirtualPort POC 3; Testing SDK 1; Server 1). Avalonia UI tests passed 35/35. Native folder picker start location and trust confirmation still require interactive Windows review.
- P19.23 nested plugin settings arrays (2026-12-19): extended the Plugin Manager's schema-driven settings form with recursively rendered array item controls. Added schema defaults, enum inputs, scalar type/range/string length checks, min/max item counts, structural uniqueItems validation, JSON object-item fallback, and recursive secret redaction in the preview. Arrays are capped at 256 items each and 4,096 aggregate items; schema and settings documents/output are capped at 1 MiB. Unknown setting values are retained, and the form remains preview-only for plugin runtime configuration. Added ViewModel coverage for nested edit/validation/unique constraints/unknown value retention/secret masking and a rendered Avalonia route check for nested Add item commands and JSON synchronization. Studio ViewModel tests passed 87/87; Avalonia tests passed 36/36; `dotnet build SimuKit.Headless.slnf -c Release --no-restore -v:q` passed with 0 warnings/errors; docs/JSON validation passed for 13 Markdown files; `git diff --check` passed. Plugin Manager visual acceptance and broader external plugin schema compatibility remain open.
- P19.23 high-contrast Settings palette (2026-12-19): added a persisted High contrast palette option with a live application effect. It uses black surfaces, white text/borders, yellow primary actions and Fluent control accents, contrasting success/warning/error colors, and black foreground on yellow/green action buttons. High contrast overrides the light/dark surface variant while enabled; Save/Reset and startup apply the saved value. The rendered Settings route verifies palette resources and captures `docs/studio/avalonia-migration/screenshots/settings-high-contrast-headless.png`; the 1536 × 1024 capture was inspected. Settings persistence/reset and ViewModel tests passed 87/87; Avalonia UI tests passed 36/36; headless Release build passed with 0 warnings/errors; docs/JSON validation passed for 13 Markdown files; `git diff --check` passed. Windows accessibility review, other Settings gaps, and visual acceptance remain open.
- P19.23 Plugin Manager full identifiers (2026-12-19): plugin IDs that exceed the catalog's fixed column width now expose their complete value in a hover tooltip and the UI Automation accessible name, while retaining the compact ellipsis layout. The production Plugin Manager test checks the longest registered ID in both properties. Focused Plugin Manager route passed 1/1; the screenshot was inspected and confirms the catalog layout remains compact. The final Avalonia UI suite passed 36/36 with 0 skipped, `dotnet build SimuKit.Headless.slnf -c Release --no-restore -v:q` passed with 0 warnings/errors, `eng/validate-docs.ps1` passed for 13 Markdown files/JSON fixtures, and `git diff --check` passed. Earlier concurrent validation attempts in this turn also exposed unrelated failures: a server ASP0022 route conflict in a different solution build, three flaky/stale Avalonia route assertions in an overlapping test run (the final serialized suite passed), and a Docker container smoke test because the Docker engine was unavailable. Those failures are not counted as passing checks.
- P19.23 application font scale (2026-12-19): added a per-user 80–150% font-scale preference with 10% UI increments, validation, persistence, reset behavior, startup application and live updates. Replaced all 531 explicit Avalonia XAML `FontSize` literals across the Studio shell/screens and shared Avalonia controls with dynamic application resources; code-generated labels use the selected scale when created. The production Settings route verifies the Settings heading changes from 28 to 35 at 125%, saves/reloads 125%, rejects values above the supported limit, and captures 100% and 125% production screenshots. Avalonia UI tests passed 36/36; Studio ViewModel/settings tests passed 87/87; `dotnet build SimuKit.Headless.slnf -c Release --no-restore -v:q` passed with 0 warnings/errors; docs validation passed for 13 Markdown files/fixtures; `git diff --check` passed. Screenshots were inspected. Native Windows assistive-technology review and per-screen visual acceptance remain open.
- P19.23 graphical behavior random seed (2026-12-19): exposed the Generic Behavior plugin's existing deterministic `behavior.randomSeed` in the State/Event editor. The graphical unsigned 64-bit field updates canonical profile JSON, rejects negative/out-of-range text while retaining the last valid profile, and keeps the plugin's established default when omitted. ViewModel and production route coverage verifies loading, edits and serialization; the production screenshot shows the full seed control beside the state actions in the initial viewport. Studio ViewModel tests passed 87/87; Avalonia UI tests passed 36/36; headless Release build passed with 0 warnings/errors; docs validation passed for 13 Markdown files/fixtures; `git diff --check` passed. Screen visual acceptance remains pending.
- P19.23 Profiles clone workflow (2026-12-19): added `Clone selected profile` to Profiles & Workspace. Cloning creates a unique ID, display name and workspace-relative filename, preserves transport settings and unknown extension JSON, stages the copied profile and enabled workspace reference without writing immediately, and persists through the existing Save workspace command. ViewModel tests cover collision-free staging, extension retention, save and reload; the production route test exercises the rendered command and saved copy. The updated screenshot is `screenshots/profiles-clone-headless.png`. Studio ViewModel tests passed 88/88; Avalonia UI tests passed 36/36; headless Release build and preserved WPF reference build passed with 0 warnings/errors; docs validation passed for 13 Markdown files/fixtures; `git diff --check` passed. Full graphical profile metadata editing and visual acceptance remain open.
- P19.23 Profiles graphical metadata (2026-12-19): replaced the read-only profile name/enabled summary with graphical name, description and enabled controls that synchronize into the selected profile's canonical JSON draft. Invalid names retain the last valid JSON with a diagnostic; profile save persists the metadata through the existing atomic workspace save. Profile ID/schema version remain read-only. Clone Selected Profile now clones the latest valid draft and preserves the workspace reference's enabled state and extension fields as well as profile extensions. ViewModel and rendered route tests cover metadata validation, JSON sync/save, cloning and round-trip persistence. Production captures: `screenshots/profiles-graphical-metadata-headless.png` and `screenshots/profiles-clone-headless.png`. Studio ViewModel tests passed 89/89; Avalonia UI tests passed 36/36; headless Release and preserved WPF reference builds passed with 0 warnings/errors; docs validation passed for 13 Markdown files/fixtures; `git diff --check` passed. ID/schema metadata, plugin-specific metadata and visual acceptance remain open.
- P19.23 Profiles create action (2026-12-19): added `Add simulator` to Profiles & Workspace, bound to the existing production HTTP/Serial creation dialog and workspace draft command. The rendered route test verifies the action is bound and enabled for an open workspace; ViewModel coverage verifies profile/reference creation and save/reload. Production capture: `screenshots/profiles-create-headless.png`. Studio ViewModel tests passed 89/89; Avalonia UI tests passed 36/36; headless Release and preserved WPF reference builds passed with 0 warnings/errors; docs validation passed for 13 Markdown files/fixtures; `git diff --check` passed. Native creation dialog interaction and screen visual acceptance remain open.
- P19.23 Profiles metadata accessibility names (2026-12-19): assigned explicit UI Automation names to the graphical profile name, description and enabled controls. The rendered route test checks each name against its intended field. Avalonia UI tests passed 36/36; headless Release build passed with 0 warnings/errors; docs validation passed for 13 Markdown files/fixtures; `git diff --check` passed. Native screen-reader review and visual acceptance remain open.
- P19.23 Profiles empty selection state (2026-12-19): clearing the selected profile resets name/description/enabled metadata and leaves all metadata controls disabled, instead of displaying the prior selection's values. ViewModel and rendered Profiles route tests cover selection clearing. Studio ViewModel tests passed 89/89; Avalonia UI tests passed 36/36; headless Release and preserved WPF reference builds passed with 0 warnings/errors; docs validation passed for 13 Markdown files/fixtures; `git diff --check` passed. Native screen-reader review and visual acceptance remain open.
- P19.23 Profiles validation state (2026-12-19): the Profiles panel now states when the workspace has not been validated, summarizes the latest result, and marks prior diagnostics stale after workspace/profile edits. Profile selection alone does not invalidate results; a new validation replaces them. Production Profiles route test covers not-validated, passed and stale states. Studio ViewModel tests passed 89/89; Avalonia UI tests passed 36/36; headless Release and WPF reference builds passed with 0 warnings/errors; documentation validation passed for 13 Markdown files/JSON fixtures; `git diff --check` passed. The fresh production Profiles screenshot captures a successful validation summary. Visual comparison/acceptance remains open.
- P19.23 Profiles layout hierarchy (2026-12-19): moved graphical profile metadata below the compact Files list in the left column and reserved the right column for the advanced JSON editor and validation summary. The production route test passes and the fresh 1536 × 1024 capture shows metadata and actions without scrolling. Studio ViewModel tests passed 89/89; Avalonia UI tests passed 36/36; headless and WPF reference Release builds passed with 0 warnings/errors. Reference comparison and visual acceptance remain open.
- P19.23 Profiles layout comparison (2026-12-19): generated and inspected a fresh reference-left side-by-side and 50% overlay from the production layout capture. Metadata/list hierarchy is closer to the approved preview; fixture row count/content, KPI cards, top-level actions, validation placement and shell styling remain visible differences. Comparison artifacts: `screenshots/profiles-layout-headless.png`, `comparisons/profiles-layout-side-by-side.png`, and `comparisons/profiles-layout-overlay.png`. Visual acceptance remains open.
- P19.23 workspace file row in Profiles (2026-12-19): added the workspace document to the workspace-files panel with named Edit and Validate actions. Edit switches the advanced JSON editor to the workspace document; selecting a different profile switches back to that profile. Format JSON now follows the active document, and Save changes persists the workspace/profile draft. The production route verifies the row, commands, file label and editor transitions. Fresh production capture and inspected reference comparison/overlay are recorded in `docs/studio/avalonia-migration/visual-review.md`. Studio ViewModel tests passed 89/89; Avalonia UI tests passed 36/36; headless and WPF reference Release builds passed with 0 warnings/errors; docs validation passed for 13 Markdown files/JSON fixtures; `git diff --check` passed. Visual acceptance remains open.
- P19.23 graphical simulator removal from workspace (2026-12-19): added a per-profile `Remove` action that stages removal of the workspace reference without deleting its JSON file and blocks the change during an active simulation. Production route coverage saves/reloads the workspace and confirms the profile file remains. Studio ViewModel tests passed 89/89; Avalonia UI tests passed 36/36; headless and WPF reference Release builds passed with 0 warnings/errors; docs validation passed for 13 Markdown files/JSON fixtures; `git diff --check` passed. Fresh screenshot and visual comparison artifacts are recorded in the Avalonia visual review. Visual acceptance remains open.
- P19.23 recursive object settings fields (2026-12-19): extended the Plugin Manager schema form through nested object properties as well as arrays, including inheritance of secret masking from containing secret objects/arrays. Unknown values remain in settings JSON and redacted previews; unsupported schema compositions remain preserved. ViewModel coverage verifies nested object/array edits, required/range validation, secret control/preview masking and preservation of last valid JSON. The production Plugin Manager route edits scalar and nested secret object controls and captures `screenshots/plugins-object-array-headless.png`. Studio ViewModel tests passed 90/90; Avalonia UI tests passed 36/36; headless and WPF reference Release builds passed with 0 warnings/errors; docs validation passed for 13 Markdown files/JSON fixtures; `git diff --check` passed. Unsupported schema composition remains preserved but not graphically editable.
- P19.23 schema-driven maps (2026-12-19): added bounded add/remove key/value editing for scalar and object-valued `additionalProperties`, including property-name patterns, key length and map-size bounds, enum/range/string-format validation, secret masking and redacted preview support. Object values with declared properties use recursive graphical forms; schema-less object values use a 4,096-character bounded JSON object editor. Enum-only schemas without an explicit `type` infer allowed string options. Production routes load the real HTTP transport schema and render typed/schema-less object maps; captures: `screenshots/plugins-callback-allowlist-headless.png` and `screenshots/plugins-object-maps-headless.png`. ViewModel and Avalonia route coverage exercises validation, edits, serialization and last-valid-value retention. Studio ViewModel tests passed 93/93; Avalonia UI tests passed 38/38; headless and WPF reference Release builds passed with 0 warnings/errors; docs validation passed for 13 Markdown files/JSON fixtures; `git diff --check` passed. Schema compositions remain preserved but not graphically editable.
- P19.23 conditional Plugin Manager settings requirements (2026-12-19): added support for `allOf` branches whose `if` uses `properties`/`const` and optional `required`, applying `then.required` against the edited JSON. This handles the production Serial transport contract: `portName` may be blank/absent in virtual mode but is required in physical mode; invalid edits keep the last valid settings JSON. ViewModel tests cover switching modes and adding the required port. The production route test loads `schemas/transport-serial-settings.schema.json`, verifies the enum selector and conditional validation, and captures `screenshots/plugins-serial-settings-headless.png`. Studio ViewModel tests passed 94/94; Avalonia UI tests passed 39/39; headless and WPF reference Release builds passed with 0 warnings/errors; docs validation passed for 13 Markdown files/JSON fixtures; `git diff --check` passed. Other composition forms, including `oneOf` and `anyOf`, remain uneditable. The headless capture renders the schema form without a selected catalog extension; live native plugin schema selection remains outside this route verification.
- P19.23 union scalar settings fields (2026-12-19): supported scalar JSON Schema type unions such as `constantValue`'s `integer|string` in the built-in `protocol.packet` schema. The generic Plugin Manager form presents a type selector, initializes it from the existing JSON value, and serializes values with the chosen JSON scalar type. The production route selects the actual registered `protocol.packet` extension, loads its built-in schema, adds a field, changes its constant value and captures `screenshots/plugins-packet-union-settings-headless.png`.
- P19.23 conditional enum settings (2026-12-19): schema-driven enum choices now follow supported `allOf` `if`/`then` branches. The packet protocol `source=length` branch narrows the `type` selector to `uint8`, `uint16` or `uint32`; an incompatible existing selection reports validation failure and leaves the last valid settings JSON unchanged. The same production route exercises that narrowing, failure, correction and the required `lengthOf` property. Studio ViewModel tests passed 96/96; Avalonia UI tests passed 40/40; headless and WPF reference Release builds passed with 0 warnings/errors; docs validation passed for 13 Markdown files/JSON fixtures; `git diff --check` passed. Other advanced schema compositions remain outside the generic form; the dedicated Protocol Designer remains the full packet-settings editor.
