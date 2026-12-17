# SimuKit Studio UI replacement — first milestone

> Historical WPF migration baseline. The current canonical desktop project is `src/Apps/SimuKit.Studio/SimuKit.Studio.csproj`; the WPF implementation documented here is retained under `src/Apps/SimuKit.Studio.Wpf.Reference`.

## Canonical production application and startup path

| Role | Production path / type |
|---|---|
| Solution | `SimuKit.sln` |
| WPF executable project | `src/Apps/SimuKit.Studio.Wpf.Reference/SimuKit.Studio.Wpf.Reference.csproj` |
| Application resources and entry point | `src/Apps/SimuKit.Studio.Wpf.Reference/App.xaml`, `App.xaml.cs` |
| Main window | `src/Apps/SimuKit.Studio.Wpf.Reference/MainWindow.xaml`, `MainWindow.xaml.cs` (`SimuKit.Studio.MainWindow`) |
| Shell view model | `src/Apps/SimuKit.Studio.ViewModels/StudioShellViewModel.cs` (`SimuKit.Studio.ViewModels.StudioShellViewModel`) |
| Dashboard view | `src/Apps/SimuKit.Studio.Wpf.Reference/Views/DashboardView.xaml` (`SimuKit.Studio.Views.DashboardView`) |
| Dashboard/workspace view model | `src/Apps/SimuKit.Studio.ViewModels/WorkspaceViewModel.cs` |
| Theme loaded at runtime | `src/Apps/SimuKit.Studio.Wpf.Reference/Resources/StudioTheme.xaml`, merged by production `App.xaml` |
| Navigation and route visibility | `StudioShellViewModel.cs`, `src/Apps/SimuKit.Studio.Wpf.Reference/ModuleVisibilityConverter.cs`, `MainWindow.xaml` |
| Dependency injection composition root | `src/Apps/SimuKit.Studio.Wpf.Reference/App.xaml.cs` |
| Studio unit tests | `tests/Unit/SimuKit.Studio.Tests/SimuKit.Studio.Tests.csproj` |
| Studio runtime integration tests | `tests/Integration/SimuKit.Studio.IntegrationTests/SimuKit.Studio.IntegrationTests.csproj` |

Startup is `App.OnStartup` → production host/DI → `StudioShellViewModel` → `MainWindow` → selected module `dashboard` → `DashboardView`. The window sets the shell view model as its `DataContext`; the dashboard inherits it. The initial workspace is loaded from the shipped `profiles/server-demo.json` when that file exists. No design prototype project participates in this path.

## Baseline

Initial `git status --short` contained an existing modification to `src/Apps/SimuKit.Server/Properties/launchSettings.json` and the untracked `design/` reference package. Both were left untouched. The design package is user-provided source material; it is not a production dependency. A pre-change screenshot was not captured before the UI edit.

| Baseline command | Result |
|---|---|
| `dotnet build src/Apps/SimuKit.Studio.Wpf.Reference/SimuKit.Studio.Wpf.Reference.csproj -c Debug` | Passed, 0 warnings, 0 errors. |
| `dotnet test tests/Unit/SimuKit.Studio.Tests/SimuKit.Studio.Tests.csproj -c Debug` | Passed, 7 passed, 0 failed, 0 skipped. |
| `dotnet test tests/Integration/SimuKit.Studio.IntegrationTests/SimuKit.Studio.IntegrationTests.csproj -c Debug` | Passed, 1 passed, 0 failed, 0 skipped. |

## Production screen and design route mapping

All currently implemented routes are hosted by `MainWindow.xaml` and selected through `StudioShellViewModel.SelectedModule`. The existing app did not have separate production UserControls for most routes. This milestone creates a standalone Dashboard UserControl and keeps the remaining route implementations in the existing production window. `StudioShellViewModel.ModulesForP19` is the source of actual available navigation destinations.

| Design reference | Production view / view model | Navigation destination | First-milestone action |
|---|---|---|---|
| `Wpf/MainWindow.xaml` | `MainWindow.xaml` / `StudioShellViewModel` | Shell | Replaced shell visual presentation with the supplied custom title-bar, menu, sidebar, recent-profile and status-bar composition; retained production navigation and commands. |
| `Wpf/Views/DashboardView.xaml` | `Views/DashboardView.xaml` / `WorkspaceViewModel` | `dashboard` | Created a production UserControl using the existing runtime dashboard visual tree, adapted to the supplied dark theme and real profile/session bindings. |
| `Wpf/Views/DevicesView.xaml` | `MainWindow.xaml` / `WorkspaceViewModel` | `device-editor` | Existing canonical JSON profile editor remains the production route; screen migration deferred. |
| `Wpf/Views/ProfilesView.xaml` | `MainWindow.xaml` / `WorkspaceViewModel` | `workspace` | Existing workspace/profile editor remains active; screen migration deferred. |
| `Wpf/Views/SerialEditorView.xaml` | `MainWindow.xaml` / `WorkspaceViewModel`, `ProviderManagerViewModel` | `serial` | Existing JSON and provider diagnostics routes remain active; migration deferred. |
| `Wpf/Views/HttpEditorView.xaml` | `MainWindow.xaml` / `WorkspaceViewModel` | `http` | Existing canonical profile editor route remains active; migration deferred. |
| `Wpf/Views/ProtocolDesignerView.xaml` | `MainWindow.xaml` / `WorkspaceViewModel` | `protocol` | Existing canonical profile editor route remains active; migration deferred. |
| `Wpf/Views/RulesView.xaml` | `MainWindow.xaml` / `WorkspaceViewModel` | `rules` | Existing canonical profile editor route remains active; migration deferred. |
| `Wpf/Views/StatesEventsView.xaml` | `MainWindow.xaml` / `WorkspaceViewModel` | `states`, `events` | Existing live state/variable and event controls remain active; migration deferred. |
| `Wpf/Views/LiveControlsView.xaml` | `MainWindow.xaml` / `WorkspaceViewModel` | `states`, `events` | Existing live controls remain on Dashboard and state/event routes; migration deferred. |
| `Wpf/Views/FaultInjectionView.xaml` | `MainWindow.xaml` / `WorkspaceViewModel` | `faults` and Dashboard | Only profile-declared runtime faults are exposed; migration deferred. |
| `Wpf/Views/ScenariosView.xaml` | `MainWindow.xaml` / `ScenarioViewModel` | `scenarios` | Existing scenario workflow retained; migration deferred. |
| `Wpf/Views/PluginsView.xaml` | `MainWindow.xaml` / `PluginManagerViewModel` | `plugins` | Existing explicit plugin trust workflow retained; migration deferred. |
| `Wpf/Views/VirtualPortsView.xaml` | `MainWindow.xaml` / `ProviderManagerViewModel` | `ports` | Existing provider availability workflow retained; migration deferred. |
| `Wpf/Views/TestSessionsView.xaml` | `MainWindow.xaml` / `WorkspaceViewModel` | `reports` | Existing diagnostics/report route retained; migration deferred. |
| `Wpf/Views/LogsTracesView.xaml` | `MainWindow.xaml` / `WorkspaceViewModel` | `traffic` | Existing bounded, virtualized, payload-free trace route retained; migration deferred. |
| `Wpf/Views/SettingsView.xaml` | `Views/SettingsView.xaml` / no settings ViewModel exists | `settings` | Added a production route that marks unavailable preferences disabled and explains the missing settings service. |

## Remaining screen migration — approved follow-up

After approval of the shell and Dashboard, the other 15 design screens were added to the canonical Studio project and routed through `StudioShellViewModel`. Existing view models and commands remain authoritative. The reference layouts and card hierarchy are adapted to available real data; prototype sample rows and actions without production support were not retained.

| Reference screen | Production View | Destination | Production behavior |
|---|---|---|---|
| Devices | `Views/DevicesView.xaml` | `device-editor` | Loaded profile list, selected canonical JSON, format/open actions. |
| Profiles & Workspace | `Views/ProfilesView.xaml` | `workspace` | Workspace JSON, profiles, new/open/save/validate and current status. |
| Serial Device Editor | `Views/SerialEditorView.xaml` | `serial` | Profile JSON and provider doctor results; no connection test or pair acquisition. |
| HTTP Device Editor | `Views/HttpEditorView.xaml` | `http` | Profile JSON and save/format; route preview is unavailable. |
| Protocol Designer | `Views/ProtocolDesignerView.xaml` | `protocol` | Canonical profile editing; graphical packet designer and encode/decode preview are unavailable. |
| Rules & Responses | `Views/RulesView.xaml` | `rules` | Canonical profile editing; graphical rule editor and dry run are unavailable. |
| State Machines & Events | `Views/StatesEventsView.xaml` | `states` | Runtime state and variable snapshots/updates; graph editing remains in profile JSON. |
| Live Device Controls | `Views/LiveControlsView.xaml` | `events` | Active session device selection, reset, variable update, declared event and JSON parameters. |
| Fault Injection | `Views/FaultInjectionView.xaml` | `faults` | Lists and toggles only profile-declared runtime faults. |
| Scenario Designer | `Views/ScenariosView.xaml` | `scenarios` | Existing open, validate, run and result workflow. |
| Plugin Manager | `Views/PluginsView.xaml` | `plugins` | Existing extension catalog, explicit trust flow and schema-generated settings, including secret masking. |
| Virtual Port Manager | `Views/VirtualPortsView.xaml` | `ports` | Existing non-invasive provider availability check; no lease acquisition or installation. |
| Test Sessions | `Views/TestSessionsView.xaml` | `reports` | Sanitized report and current validation diagnostics; report import/export is unavailable. |
| Logs & Traces | `Views/LogsTracesView.xaml` | `traffic` | Existing bounded, virtualized, payload-free records with filter and pause; export/clear commands are unavailable. |
| Settings | `Views/SettingsView.xaml` | `settings` | Disabled unavailable preferences; no settings persistence service exists. |

Additional JSON validation, workspace export and portable publish destinations remain available through the existing Tools menu and were retained in `MainWindow.xaml`.

## Functionality preserved and limitations

The production composition root, DI registrations, shell and workspace view models, keyboard shortcuts, workspace/profile persistence and validation, real start/stop lifecycle commands, device reset/event/variable/fault controls, plugin trust flow, provider diagnostics, scenarios, reports, JSON editing, bounded trace snapshots, filters, and pause-display behavior remain wired to existing services. Device cards use runtime session devices and otherwise use the loaded workspace profile collection; no reference sample devices or endpoints were added. Trace data remains payload-free by design. Event parameter inputs remain the production JSON editor; per-field controls cannot be generated because the current event contract exposes no UI schema.

The reference prototype's dashboard Clear and Export buttons do not have matching production commands, so they were not wired to fake behavior. The existing monitor supports bounded live traces, filter and pause. Specialized visual editors and settings persistence remain unavailable as listed in the follow-up mapping.

## Visual verification

The reference design directory was not modified. The production theme was copied to `Resources/StudioTheme.xaml`, and the production app merges that dictionary at startup. The canonical production executable was launched and its active window was captured at `docs/studio/screenshots/dashboard-actual.png` and `docs/studio/screenshots/settings-actual.png` (1536 × 1024). The captures show the loaded `server-demo.json` workspace profile; no simulation session was started. Compared with the preview, the production sidebar contains only actual routes and one loaded profile card is shown; design-only metrics and sample devices/traffic are omitted. UI Automation navigated every primary and secondary route and found each screen's expected heading. The pre-change screenshot was not captured.

## Changed files and Git summary

Production files changed:

- `src/Apps/SimuKit.Studio.Wpf.Reference/App.xaml` — loads the approved theme and uses the approved default palette.
- `src/Apps/SimuKit.Studio.Wpf.Reference/Resources/StudioTheme.xaml` — production copy of the supplied `Wpf/Theme.xaml`.
- `src/Apps/SimuKit.Studio.Wpf.Reference/MainWindow.xaml` and `MainWindow.xaml.cs` — reference shell presentation with production bindings and native window controls.
- `src/Apps/SimuKit.Studio.Wpf.Reference/Views/DashboardView.xaml` and `DashboardView.xaml.cs` — adapted reference dashboard composition with production session/profile, event, fault and trace bindings.
- `src/Apps/SimuKit.Studio.Wpf.Reference/Views/{DevicesView,ProfilesView,SerialEditorView,HttpEditorView,ProtocolDesignerView,RulesView,StatesEventsView,LiveControlsView,FaultInjectionView,ScenariosView,PluginsView,VirtualPortsView,TestSessionsView,LogsTracesView,SettingsView}.xaml` and code-behind — production route views for every remaining design reference.
- `src/Apps/SimuKit.Studio.ViewModels/StudioShellViewModel.cs` — added the Settings destination to existing navigation.

Supporting changes: root `AGENTS.md` records the one-canonical-Studio rule; `tests/Architecture/ArchitectureBoundaryTests.cs` checks production screen mappings, dynamic data and prototype isolation; `docs/implementation-status.md` and this report record the phase evidence. The pre-existing staged `src/Apps/SimuKit.Server/Properties/launchSettings.json` change and the untracked design package were not changed. No production reference to `design/` was found.

## Post-change validation

| Command | Result |
|---|---|
| `dotnet clean src/Apps/SimuKit.Studio.Wpf.Reference/SimuKit.Studio.Wpf.Reference.csproj` | Passed, 0 warnings/errors. |
| `dotnet restore SimuKit.sln` | Passed; all 60 projects restored or were up to date. |
| `dotnet build src/Apps/SimuKit.Studio.Wpf.Reference/SimuKit.Studio.Wpf.Reference.csproj -c Debug` | Passed, 0 warnings/errors. |
| `dotnet build SimuKit.sln -c Release --no-restore` | Passed, 0 warnings/errors. |
| `dotnet test tests/Architecture/SimuKit.ArchitectureTests.csproj -c Release` | Passed, 29 passed, 0 failed, 0 skipped. |
| `dotnet test tests/Unit/SimuKit.Studio.Tests/SimuKit.Studio.Tests.csproj -c Release --no-restore` | Passed, 7 passed, 0 failed, 0 skipped. |
| `dotnet test tests/Integration/SimuKit.Studio.IntegrationTests/SimuKit.Studio.IntegrationTests.csproj -c Release --no-restore` | Passed, 1 passed, 0 failed, 0 skipped. |
| `dotnet test SimuKit.sln -c Release --no-build` | Started but manually interrupted after more than two minutes in `SimuKit.Network.IntegrationTests`; no failure or suite completion summary was emitted. |
| `git diff --check` | Passed. |

## Follow-up validation — all screens

| Command / check | Result |
|---|---|
| `dotnet restore SimuKit.sln` | Passed; all projects up to date. |
| `dotnet build src/Apps/SimuKit.Studio.Wpf.Reference/SimuKit.Studio.Wpf.Reference.csproj -c Debug` | Passed, 0 warnings/errors. |
| `dotnet build SimuKit.sln -c Release --no-restore` | Passed, 0 warnings/errors. |
| `dotnet test tests/Architecture/SimuKit.ArchitectureTests.csproj -c Release` | Passed, 30 passed, 0 failed, 0 skipped. |
| `dotnet test tests/Unit/SimuKit.Studio.Tests/SimuKit.Studio.Tests.csproj -c Release` | Passed, 7 passed, 0 failed, 0 skipped. |
| `dotnet test tests/Integration/SimuKit.Studio.IntegrationTests/SimuKit.Studio.IntegrationTests.csproj -c Release` | Passed, 1 passed, 0 failed, 0 skipped. |
| `dotnet test SimuKit.sln -c Release --no-build` | Started but manually interrupted after 60 seconds while `SimuKit.Network.IntegrationTests` remained on a loopback client test. Studio and many other test projects reported passes before interruption; the run did not report a final solution summary. |
| Production navigation smoke | Passed; UI Automation visited all 9 primary screens and 10 secondary screens and found each expected title. The Settings screen capture confirms unsupported preferences are disabled. |
| `git diff --check` | Passed. |

## Launch

```powershell
dotnet run --project src/Apps/SimuKit.Studio.Wpf.Reference/SimuKit.Studio.Wpf.Reference.csproj
```


Route screenshot evidence: all 19 destinations were captured under docs/studio/screenshots/routes/ (including Dashboard, Devices, Profiles, each secondary workspace tool, and Settings).

### Representative runtime verification — 2026-12-10

Loaded the existing `profiles/simulator.json` workspace through Studio's normal Open Workspace command. Start All launched its two configured profiles: the virtual serial cash acceptor and the loopback HTTP payment terminal. The session reported ready with two devices. A local `GET /api/status` returned `Ready`; a local `POST /api/payments` with amount 12.5 returned `Approved`. The production Dashboard capture, `docs/studio/screenshots/dashboard-simulator-workspace.png` (1934 × 1094), shows both actual runtime devices, their allocated endpoints and state, and the corresponding runtime trace records. Stop All was invoked after capture; no TCP listener remained on the payment endpoint port, and the Studio process was closed. No profile or production code was changed for this check.

### Dashboard card layout refinement — 2026-12-10

Runtime visual review showed an unnecessary horizontal scrollbar under two device cards and tight spacing between card labels and values. The production `Views/DashboardView.xaml` now disables horizontal scrolling for the active device-card list and aligns card metadata labels and values in separate columns. The two-device runtime screenshot above was recaptured after this change; the scrollbar is gone and card values have clear spacing.

| Validation | Result |
|---|---|
| `dotnet build src/Apps/SimuKit.Studio.Wpf.Reference/SimuKit.Studio.Wpf.Reference.csproj -c Debug` | Passed, 0 warnings/errors. |
| `dotnet build SimuKit.sln -c Release --no-restore` | Passed, 0 warnings/errors. |
| Architecture tests | Passed, 30/30. |
| Studio unit tests | Passed, 7/7. |
| Studio integration tests | Passed, 1/1. |
| Production runtime capture | Passed with both simulator devices started; local status/payment requests succeeded and the final screenshot shows the resulting real trace entries. Stop All ran afterward and the Studio process was closed. |
| `git diff --check` | Passed. |

### Shared collection visual audit — 2026-12-10

Comparing production captures with the supplied previews found that an unstyled WPF `ListBox` used the platform's white background in Profiles. Added shared dark foreground, background, border, selection, hover, and disabled styles for `ListBox` and `ListBoxItem` in `Resources/StudioTheme.xaml`. Also changed the Profiles validation header to a two-column layout so its live status has clear separation from the heading. Recaptured `docs/studio/screenshots/routes/profiles.png`; profile text is readable against the dark surface and the status no longer runs into the title.

| Validation | Result |
|---|---|
| `dotnet build src/Apps/SimuKit.Studio.Wpf.Reference/SimuKit.Studio.Wpf.Reference.csproj -c Debug` | Passed, 0 warnings/errors after shared ListBox styles. |
| `dotnet build SimuKit.sln -c Release --no-restore` | Passed, 0 warnings/errors after Dashboard and Profiles layout refinements. |
| Architecture tests | Passed, 30/30. |
| Studio unit tests | Passed, 7/7. |
| Studio integration tests | Passed, 1/1. |
| Production Profiles route capture | Passed; list surface is dark with visible selection and the validation status is aligned separately from its heading. |
| `git diff --check` | Passed. |
