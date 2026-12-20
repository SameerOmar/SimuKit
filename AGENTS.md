# SimuKit repository instructions

Simulator is the canonical domain abstraction in SimuKit. All new domain models, interfaces, services, APIs, configuration properties, plugin contracts, UI labels, documentation, and tests must use Simulator terminology when referring to SimuKit-managed simulation components.

Device terminology is reserved for actual physical hardware, operating system devices, external protocol definitions, third-party APIs, and explicitly maintained backward-compatibility components.

Never introduce a new Device-based domain abstraction. Preserve the distinction between Simulator, Simulation, Transport, Protocol, Endpoint, Behavior, Scenario, and Simulation Session.

All changes must preserve the Modular Microkernel Architecture, cross-platform runtime, canonical JSON configuration format, and plugin-based UI extension architecture.

P19.23 transitions SimuKit Studio from WPF to the Avalonia UI toolkit. The canonical production desktop project is `src/Apps/SimuKit.Studio` with assembly and application namespace `SimuKit.Studio`; the former WPF app is retained as `SimuKit.Studio.Wpf.Reference` during migration acceptance. Do not add new WPF-specific product features. Implement production UI changes in the existing source projects, never under `design/`. PNG previews are immutable visual references. Reuse portable Studio services and ViewModels, preserve runtime functionality, and validate the canonical desktop app by building, launching, and capturing it.

Implement only the requested phase; read codex/README.md and relevant docs first. Maintain the architecture, do not invent requirements silently. If a contract must change, document the reason and update affected schemas, examples and tests together. Prefer small vertical slices and straightforward code over speculative abstractions.

## Mandatory rules
- C# on .NET 10; the canonical Studio desktop targets portable net10.0. The preserved WPF reference targets net10.0-windows only. No desktop UI or concrete plugin references in engine, contracts or framework-independent testing library. No database required to run the engine.
- Public contracts depend only on BCL or explicitly approved stable abstractions. Built-in and third-party plugins use identical contracts. Identifiers are extensible strings; no protocol-specific switch in core. Composition roots alone reference concrete plugins.
- JSON is the canonical profile format. Profiles are immutable after validation; each session creates isolated mutable runtime state. Validate structural and semantic configuration before allocating resources.
- Static registration and manifest-based trusted dynamic loading. Do not execute arbitrary code from profiles. AssemblyLoadContext is not a security boundary. No silent driver installation, privilege escalation, network exposure or in-memory fallback for OS-level serial tests.
- Async operations honor cancellation; deterministic IAsyncDisposable cleanup; transactional startup with rollback; bounded queues, packet sizes, body sizes, histories and event recursion. Never hold locks during external I/O. Copy buffers crossing async ownership boundaries or explicitly transfer ownership.
- Per-simulator state transitions are serialized; never block that actor waiting for a later event it must process. Delayed sends use a scheduler and retain correlation. Define response/state ordering and test it. Use TimeProvider and seeded randomness for engine-controlled timing.
- Default to loopback, redact secrets, disable callbacks except allowlisted targets, restrict file references to workspace. Never log payment credentials or real card data. Treat external plugins as trusted executable code only with explicit opt-in.
- Write tests alongside implementation; use real Kestrel and OS-level serial tests where supported. Missing driver tests must be marked skipped with reasons and never silently simulated. Test parallel sessions, malformed inputs, cancellation, startup rollback and cleanup.
- Use central package management, nullable, analyzers, XML docs on public APIs, deterministic builds, and meaningful typed diagnostics. Pin compatible dependencies; verify current upstream docs and licenses before adopting. Avoid placeholder production methods, fake success, and unnecessary packages.
- Build/test before concluding each phase. Report actual commands, results, skips, blockers and remaining work. Do not claim success for unexecuted commands. Update docs/implementation-status.md. Do not proceed to next phase automatically.

## Standard validation
Run `dotnet restore`, `dotnet build -c Release --no-restore`, `dotnet test -c Release --no-build` for applicable projects/solution filters. Use `SimuKit.Headless.slnf` to build/test the cross-platform Studio desktop and framework; on non-Windows, report the preserved WPF reference as not executed. Validate schema fixtures and enforce architecture dependency tests. Phase-specific checks are in `codex/PHASES.md`.


## UI Definition of Done

A SimuKit Studio screen is not complete merely because it exists, compiles, or can be opened through navigation.

A completed screen must satisfy all of the following:

1. Its rendered production appearance matches the approved visual reference.
2. Its required graphical functionality has been implemented.
3. Its controls are connected to real application commands.
4. Its data originates from production services.
5. Applicable automated tests have been executed.
6. Runtime verification has been performed where supported.
7. Visual verification uses screenshots from the latest production build.
8. Remaining differences and limitations are explicitly documented.

# Autonomous Feature Implementation

## Execution Policy

- Execute every requested feature completely,
  from start to finish.
- Operate in autonomous implementation mode
  by default.
- Divide complex features into internal tasks
  when necessary, but execute all tasks
  continuously.
- Do not stop after completing an intermediate
  task, milestone, or implementation phase
  within the approved scope.
- Do not ask for confirmation between
  implementation steps.
- Do not provide a partial implementation
  as a completed deliverable.
- Do not substitute implementation with
  recommendations or example code.
- Make reasonable technical decisions
  independently while respecting existing
  architecture.
- Stop only when the requested scope is
  complete or a genuine blocking condition
  prevents further progress.

## Implementation Requirements

For every requested feature, implement all
applicable components:

- Domain entities and models.
- Database schemas and migrations.
- Repositories and data access.
- Business logic and services.
- Dependency injection and configuration.
- APIs and endpoints.
- User interfaces and their integrations.
- Authentication and authorization.
- Validation and error handling.
- Logging and observability.
- Unit and integration tests.
- Technical documentation.

## Continuous Execution

1. Analyze the complete requirements.
2. Inspect the existing implementation
   and architecture.
3. Create an internal implementation checklist.
4. Implement every checklist item sequentially
   or in parallel where appropriate.
5. Build and test the solution.
6. Fix implementation-related compilation
   errors and failing tests.
7. Review the implementation against the
   original requirements.
8. Implement any missing functionality.
9. Repeat verification until all completion
   criteria are satisfied.

## Prohibited Practices

- Leaving TODO or FIXME comments in place
  of required functionality.
- Leaving NotImplementedException in
  required execution paths.
- Creating placeholder implementations.
- Using mock data in production execution paths.
- Deferring requested functionality to future
  phases without approval.
- Asking whether to continue to the next
  internal implementation task.
- Claiming completion without verification.

## Definition of Done

A feature is complete only when:

- All requested requirements are implemented.
- All applicable application layers are
  integrated.
- The solution builds successfully.
- Relevant tests pass.
- Required database migrations and
  configuration are provided.
- No required functionality remains incomplete.
- Implementation is verified against the
  original requirements.

If verification fails, continue fixing the
implementation rather than ending the task.

## Reporting

Progress updates are permitted but must not
interrupt execution.

Provide the final implementation report only
after completing the requested scope or
encountering a genuine blocker.

The final report must include implemented
functionality, changed files, build results,
test results, and any unresolved blockers.

Do not perform destructive operations,
deployments, commits, pushes, or external
changes without appropriate authorization.

Raw JSON editing is an advanced configuration option and must not replace required graphical editors.

Missing mandatory framework capabilities must be implemented in the appropriate architectural layer rather than silently omitted from the UI.

Disabled or omitted mandatory features are unfinished requirements, not completed functionality.

Visual acceptance, functional completion, automated testing, runtime verification, and user approval must be tracked separately.
