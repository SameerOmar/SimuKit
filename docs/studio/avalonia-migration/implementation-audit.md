# P19.23 repository and implementation audit

Audit date: 2026-12-11; project identity update: 2026-12-17. The production desktop is now named `SimuKit.Studio` at `src/Apps/SimuKit.Studio`; the former WPF project is `SimuKit.Studio.Wpf.Reference`. The WPF application remains in the repository and full solution as a migration reference while visual and functional acceptance continues.

## Existing work classification

| Classification | Existing implementation | Migration handling |
|---|---|---|
| Platform-independent framework functionality | Core contracts, engine, configuration, runtime plugins, Testing SDK, scenario, report and trace capabilities | Reused as-is; no Avalonia or WPF dependency introduced into these layers. |
| Platform-independent Studio services | Workspace persistence/validation, simulation controller, protocol preview, serial diagnostics, virtual-port management, HTTP request, report and trace services in `Studio.Core` | Reused by the Avalonia composition root. |
| Platform-independent ViewModels | `Studio.ViewModels`, including `WorkspaceViewModel`, `StudioShellViewModel` and graphical configuration models | Reused by the Avalonia application; no platform-specific view model was identified in this project. |
| WPF-dependent application services | WPF dialogs and dispatcher implementations under `src/Apps/SimuKit.Studio.Wpf.Reference` | Kept with the WPF reference. The production Studio host supplies the desktop dialog and dispatcher operations. Dialog workflows are not exposed as active Dashboard controls. |
| Portable services formerly owned by WPF composition | `StudioPluginManagerService`, `StudioPublisher` | Extracted into `src/Apps/SimuKit.Studio.Hosting`; both desktop implementations reference that project. |
| WPF-specific Views and controls | Existing WPF shell and screen XAML under `src/Apps/SimuKit.Studio.Wpf.Reference` | Preserved as a migration reference; no deletion or reset performed. |
| Reusable configuration editing logic | Protocol, rules, behavior, fault and JSON synchronization models in `Studio.ViewModels` | Reused through existing ViewModels; further Avalonia editors are deferred until shell approval. |
| Existing automated tests | Studio unit tests, architecture tests, framework tests and integrations | Preserved. A new Avalonia headless render test is added. |
| Platform-specific test infrastructure | WPF Windows UI automation and OS serial/virtual port tests | WPF checks remain Windows-specific. Avalonia dashboard pixel capture runs headlessly and is also intended for Linux/macOS CI. |

## Initial implementation inventory

- Promoted the portable .NET 10 Avalonia implementation to the canonical `SimuKit.Studio` project at `src/Apps/SimuKit.Studio`.
- Extracted portable plugin and publishing composition services to `src/Apps/SimuKit.Studio.Hosting`.
- Added a reusable Avalonia controls project and shared theme at `src/UI/SimuKit.UI.Avalonia.Controls`.
- Reused the existing `Studio.Core` services and `Studio.ViewModels`; the Dashboard reads workspace/profile/session snapshots and invokes real start, stop, and HTTP request commands.
- Kept WPF source and references in the full solution during migration. The cross-platform solution filter includes Avalonia and excludes WPF.
- No runtime plugin UI companion contracts or discovery were implemented in milestone 1; they belong to milestone 2 after Dashboard review.

## Repository safety and dependencies

- No production project reference to `design/` was added.
- `design/SimuKit-Studio/Previews/Dashboard.png` remains the immutable screenshot reference.
- `SimuKit.sln` temporarily includes both WPF and Avalonia projects so both implementations remain buildable during the migration.
- `SimuKit.Headless.slnf` includes the Avalonia application and headless tests and excludes the WPF application.
- Existing staged Server launch settings and staged design assets were not edited.

