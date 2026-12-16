# ADR-024: Avalonia Studio and optional plugin UI extensions

**Status:** Accepted for staged migration; implementation is gated by visual approval.

## Context

P19.22 delivered useful framework and Studio behavior but left required presentation and editor work incomplete. WPF would make the requested Windows/Linux/macOS Studio unavailable. Rewriting the simulation framework or duplicating its services would risk losing validated functionality.

## Decision

- Avalonia is the target and eventual canonical desktop presentation technology.
- The existing WPF application remains in source and the full solution as a migration reference until the Avalonia replacement passes functional and visual acceptance.
- Portable Studio Core, ViewModels, and extracted Hosting services are reused by the Avalonia host.
- Runtime plugin contracts and the engine remain UI-independent.
- Specialized UI companions are optional, separately distributed extensions that use host-defined contracts; they do not reference the Studio executable.
- JSON remains the canonical configuration format, edited through isolated working copies and committed by the host after validation.
- PNG reference screenshots remain immutable and authoritative. Each milestone requires current production screenshots and comparisons.
- Milestone 1 implements only the shell and Dashboard. Further screen migration waits for user visual approval.
- UI hot-unloading is outside the initial scope. Dynamic loading follows existing explicit plugin trust boundaries.

## Consequences

- The repository temporarily contains WPF and Avalonia desktop projects. This is a migration state, not a requirement for permanent parallel applications.
- The full solution can continue building the preserved WPF app; the headless solution filter now exercises the Avalonia app and excludes WPF.
- The Dashboard can use existing runtime services. Additional UI dialogs and editor hosts must be implemented as Avalonia adapters without putting Avalonia references into portable layers.
- Remaining P19.22 functionality remains mandatory and is tracked in `docs/studio/avalonia-migration/requirements-traceability.md`.

## Validation

Milestone-specific build, test, screenshot and visual comparison results are recorded in `docs/implementation-status.md`.

