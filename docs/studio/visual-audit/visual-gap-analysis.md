# SimuKit Studio visual gap analysis

## Audit capture record

- Production project: `src/Apps/SimuKit.Studio.Wpf.Reference/SimuKit.Studio.Wpf.Reference.csproj`
- Capture executable: `src/Apps/SimuKit.Studio.Wpf.Reference/bin/Debug/net10.0-windows/SimuKit.Studio.Wpf.Reference.exe`
- Configuration: Debug; standalone production process, outside the Visual Studio debugger
- Capture date/time: 2026-12-10, approximately 01:24–01:25 Africa/Cairo (local file timestamps)
- Window client capture: 1536 × 1024 pixels for each screen; reference is 1536 × 1024
- Display scaling: 100% (96 DPI reported by `GetDpiForWindow`)
- Source revision: `3ec11df` plus the working tree changes listed by `git status` at capture time
- Workspace: the built-in `profiles/simulator.json`, containing a virtual serial cash-acceptor and an HTTP payment terminal; both devices were running. A GET status and a fictitious payment request were exercised before capture. No payment credentials or real card data were used.
- Evidence: fresh runtime screenshots in `before/`; reference-left/production-right composites and difference overlays in `comparisons/`. PNG references were not changed.

The reference screenshots show a compact custom application shell with a 234 px navigation rail, a single page heading, and task-focused panels. The production baseline uses a wider shell (about 236 px) but repeats a second page heading inside most views, adds global Start/Stop/Add Device buttons on every route, and uses a vertically dense navigation list. Most primary screens retain the dark palette, but typography is visibly smaller and tighter, and native-looking white list/table controls remain in several pages. Secondary routes are reached through “More workspace tools”; selecting one leaves Settings highlighted in the primary rail. This is a shell selection-state defect.

Production sources below refer to `src/Apps/SimuKit.Studio.Wpf.Reference/Views/<Name>View.xaml` and its code-behind unless a shared source is named. The page models/services are composed through `src/Apps/SimuKit.Studio.ViewModels/StudioShellViewModel.cs` and the existing application services; no dedicated per-screen ViewModel currently exists for most migrated screens.

## Screen-by-screen comparison

### Dashboard — `Dashboard.png`

| Attribute | Reference design | Production baseline | Required correction |
|---|---|---|---|
| Layout | Three KPI tiles across the top; device inventory table below; controls and fault panels beside a communication monitor. | Device cards occupy the top content area; no matching KPI row or inventory table. Control and monitor areas use a different arrangement. | Recompose `DashboardView.xaml` to the reference hierarchy and proportions. Bind KPI values to runtime/session snapshots and keep device cards/table data live. |
| Typography | 30 px page title, restrained subtitle, compact labels and readable 14–16 px table text. | Repeated page title; smaller dense controls and narrow line spacing. | Use one page title and align body/label/table sizes through shared typography resources. |
| Colors | Dark navy shell, slate panels, subtle borders; blue actions and green status. | Palette is generally close, though status/content contrast varies. | Centralize colors in `Resources/StudioTheme.xaml`; align semantic status colors and borders to the reference. |
| Spacing | Clear 16–20 px gaps between broad panels; table rows near 36 px. | Cards and content use tighter spacing; device cards do not use the reference table density. | Set explicit panel gaps, padding, table headers, and row heights to the reference. |
| Controls | Global simulation commands; selected device controls include event/denomination inputs; fault controls include target and activation; monitor table. | Global commands exist, but the cards omit some selected-device controls; monitor columns differ. | Add complete runtime-bound controls and table columns; no sample device hardcoding. |
| Data presentation | Runtime totals, device state, communication direction, timestamp and message. | Actual device data is present, but split among cards and a different event trace. | Preserve live data while showing it in the reference presentation. |

Sources: `Views/DashboardView.xaml`, `Views/DashboardView.xaml.cs`, `StudioShellViewModel.cs`, `Resources/StudioTheme.xaml`.

### Device Manager — `Devices.png`

| Attribute | Reference design | Production baseline | Required correction |
|---|---|---|---|
| Layout | KPI cards, full-width device inventory, selected device editor, runtime inspector and profile location. | Workspace device list and a large canonical JSON editor. | Replace the JSON-first composition in `DevicesView.xaml` with inventory/editor/inspector panels. |
| Typography | Large page heading and compact, legible inventory/editor labels. | Repeated heading and compact text around a large code block. | Match shared heading hierarchy and use Consolas only for code values. |
| Colors | Slate table headers/panels, blue selection, clear status accents. | Dark palette mostly matches; content contrast and editor emphasis differ. | Use common selected-row and panel styles. |
| Spacing | Horizontal inventory above a balanced lower editor/inspector split. | Large unused/monolithic editor region dominates. | Restore reference panel proportions and vertical rhythm. |
| Controls | Add, select, edit device metadata/configuration and inspect runtime. | Core device selection and JSON editing are available. | Provide graphical transport/behavior/profile controls; retain JSON as advanced mode. |
| Data presentation | Runtime state and profile path alongside device attributes. | Profile data is presented as JSON, with limited runtime context. | Show typed values and actual session status in table and inspector. |

Sources: `Views/DevicesView.xaml`, `StudioShellViewModel.cs`, `WorkspaceViewModel.cs`.

### Profiles and Workspace — `Profiles.png`

| Attribute | Reference design | Production baseline | Required correction |
|---|---|---|---|
| Layout | Workspace metrics, profile files table, metadata editor, JSON editor and validation results. | Profile list at left and JSON editor as the primary work surface. | Build the reference multi-panel workspace in `ProfilesView.xaml`. |
| Typography | Heading/subtitle then clear table, metadata, editor and validation hierarchy. | Repeated heading; JSON text dominates. | Set clear type scale and distinct editor/metadata hierarchy. |
| Colors | Dark panels, slate table headings, blue current-file selection. | Dark panels close to reference; selection/editor colors differ. | Reuse consistent table and selection resources. |
| Spacing | Files and validation remain visible while editing metadata and JSON. | Large editor squeezes out file metadata and validation context. | Allocate balanced columns and consistent panel padding. |
| Controls | New/open/save/validate profile and workspace file selection. | Workspace profile browsing and JSON editing exist. | Preserve existing operations while adding graphical metadata and robust validation/unsaved state. |
| Data presentation | File name/path, profile metadata, schema validation diagnostics. | Profile list and JSON content; validation has less space. | Display path, metadata and diagnostics as structured data. |

Sources: `Views/ProfilesView.xaml`, `Views/ProfilesView.xaml.cs`, `WorkspaceViewModel.cs`.

### Serial Device Editor — `SerialEditor.png`

| Attribute | Reference design | Production baseline | Required correction |
|---|---|---|---|
| Layout | Serial settings form, endpoint preview, configuration and connection-test result. | Canonical profile JSON with provider status and a note that connection testing is unavailable. | Replace JSON-first layout in `SerialEditorView.xaml` with form/preview/test result. |
| Typography | Legible field labels and distinct endpoint/diagnostic headings. | Dense JSON monospace text dominates. | Use Segoe UI for form and Consolas only for communication/config snippets. |
| Colors | Slate controls, green available endpoint and clear warning/error state. | Dark surface is close but JSON scrollbar remains light/native. | Apply shared dark TextBox/ScrollBar templates and semantic diagnostics. |
| Spacing | Two-column configuration and diagnostics with room for test outcome. | One oversized editor panel. | Match reference split and field spacing. |
| Controls | Refresh/select physical or virtual port, serial parameters, test open/bidirectional communication, cancel. | No serial port selection or connection-test controls. | Implement the full required serial workflow and truthful result levels. |
| Data presentation | Port/provider capability, resolved endpoint and diagnostic state. | Profile JSON and limited provider availability. | Show enumerated endpoint and provider capability data. |

Sources: `Views/SerialEditorView.xaml`, `ProviderManagerViewModel.cs`, `StudioShellViewModel.cs`.

### HTTP Device Editor — `HttpEditor.png`

| Attribute | Reference design | Production baseline | Required correction |
|---|---|---|---|
| Layout | Listener settings and route table on left; selected route inspector and effective endpoint preview on right. | Large raw profile JSON is the main content. | Recompose `HttpEditorView.xaml` into endpoint, route list, inspector and preview panels. |
| Typography | Compact form/table labels; JSON response snippet in Consolas. | Large monospace profile text, with repeated heading. | Use form typography and limit Consolas to response/body previews. |
| Colors | Dark controls, differentiated dynamic-port callout and green endpoint state. | Dark shell but a large native-light scrollbar. | Apply shared control styles and semantic endpoint state. |
| Spacing | Balanced two-column composition; route rows and inspector fields fit in the first view. | Single oversized editor panel. | Match two-column proportions and avoid excess empty space. |
| Controls | Host/port/TLS/body limit, route add/delete, matcher/response editing, preview and request execution. | Profile selector/save/format only; explicit note says preview/testing is unavailable. | Implement route editing, offline match preview and bounded temporary/active HTTP test. |
| Data presentation | Method/path/rule/status, request/response fields and resolved URL. | Whole profile JSON. | Display effective URL, sample request and inspected response distinctly. |

Sources: `Views/HttpEditorView.xaml`, `WorkspaceViewModel.cs`, `StudioShellViewModel.cs`.

### Protocol Designer — `ProtocolDesigner.png`

| Attribute | Reference design | Production baseline | Required correction |
|---|---|---|---|
| Layout | Packet blocks, ordered field grid, field property editor, framing/validation and encode/decode preview. | Profile selector, note that graphical editing/preview is not implemented, and full JSON editor. | Implement the reference graphical designer in `ProtocolDesignerView.xaml`; keep JSON as advanced synchronized mode. |
| Typography | Distinct field labels; HEX/code preview in Consolas. | JSON dominates; small UI text. | Apply shared type scale and code font only to binary representation. |
| Colors | Distinct packet field colors by role and dark preview surfaces. | Standard dark palette without packet visualization. | Add semantic packet-field colors and focus/selection state. |
| Spacing | Ordered packet visual, table, property editor and preview fit in a structured two-column layout. | Two-column profile/JSON area. | Match panel balance and display field offsets/lengths. |
| Controls | Add/edit/delete/reorder fields; configure framing, checksum, validation, encode/decode. | No graphical actions. | Provide all required graph operations, adapter/provider discovery and sample codec calls. |
| Data presentation | Packet bytes and field offsets/lengths, HEX/ASCII, validation. | Canonical configuration text only. | Derive visual structure and previews from valid JSON/runtime protocol APIs. |

Sources: `Views/ProtocolDesignerView.xaml`, `StudioShellViewModel.cs`; required supporting APIs belong in existing protocol/configuration services.

### Rules and Responses — `Rules.png`

| Attribute | Reference design | Production baseline | Required correction |
|---|---|---|---|
| Layout | Rule priority table, rule editor, response builder and dry-run result. | Profile selector and JSON editor; explicit message that editor/dry run are unavailable. | Implement list/detail/response/dry-run panels in `RulesView.xaml`. |
| Typography | Compact rule table and form; snippets in Consolas. | JSON-first typography and repeated title. | Use shared form/table typography. |
| Colors | Selected rule and successful dry-run use clear blue/green accents. | Dark shell only; no selection/result visualization. | Add consistent selection and diagnostic states. |
| Spacing | Rule table above editor, response and dry run in a right column. | JSON occupies nearly entire content area. | Use the reference two-column balance. |
| Controls | Add/duplicate/delete/enable/reorder, matcher conditions, response actions, priorities, test matching. | No graphical editor actions. | Implement rule lifecycle and schema-driven plugin settings through engine APIs. |
| Data presentation | Priority, match, response and next-state result. | Profile JSON only. | Show rules and test outcome as structured data, preserving plugin fields. |

Sources: `Views/RulesView.xaml`, `StudioShellViewModel.cs`; behavior engine/configuration services for evaluation.

### State Machines and Events — `StatesEvents.png`

| Attribute | Reference design | Production baseline | Required correction |
|---|---|---|---|
| Layout | Interactive state diagram and transition table; event editor/actions and variables. | Runtime state/variable table plus a note that graph/event definitions remain in profile JSON. | Implement graph, transitions, event editor and variable management in `StatesEventsView.xaml`. |
| Typography | Clear state/event section hierarchy, compact transition and variable tables. | Two empty-space-heavy panels and repeated page title. | Add reference structure and balanced content density. |
| Colors | Initial/selected states and transitions are visually distinguished; event status uses semantic accents. | No graph or transition coloring. | Implement interactive node/connector style and status legend. |
| Spacing | Diagram/table and event editor have stable side-by-side proportions. | Large blank panels dominate. | Use responsive two-column layout and size graph to available area. |
| Controls | Create/rename/delete states, set initial state, edit transitions, variables and event parameters/actions. | Runtime variable setting only; no definition editors. | Add complete graphical definition actions and validation. |
| Data presentation | State nodes, transition source/trigger/target, event parameters and actions. | Current runtime values only. | Separate portable model from node-position metadata and show both definition and runtime state. |

Sources: `Views/StatesEventsView.xaml`, `StudioShellViewModel.cs`; configuration validation and runtime behavior services.

### Live Device Controls — `LiveControls.png`

| Attribute | Reference design | Production baseline | Required correction |
|---|---|---|---|
| Layout | Three runtime KPI cards; runtime snapshot and recent events at left; trigger/fault/message tools at right. | Device list and generic event JSON entry with large unused area. | Recompose `LiveControlsView.xaml` to runtime summary, event, fault and outgoing-message panels. |
| Typography | State/lifecycle values prominent; table labels compact. | One repeated page title and undersized general form. | Use KPI and form type roles. |
| Colors | Running/enabled uses green; fault controls amber; panels slate. | Dark palette; missing semantic operational surfaces. | Apply shared semantic colors. |
| Spacing | Runtime table and events use broad left column; focused controls on right. | Uneven empty space and oversized event parameter editor. | Match two-column proportions and remove placeholder emptiness. |
| Controls | Trigger declared event with typed parameters, set/reset variables/state, apply/clear runtime faults. | Generic event JSON only; basic reset/variable actions. | Generate controls from declared schemas and connect fault lifecycle commands. |
| Data presentation | Client endpoint, state, typed variables, recent outcomes, outgoing HEX. | Device names and state with sparse detail. | Bind complete runtime snapshots/events and truthful results. |

Sources: `Views/LiveControlsView.xaml`, `StudioShellViewModel.cs`.

### Fault Injection — `FaultInjection.png`

| Attribute | Reference design | Production baseline | Required correction |
|---|---|---|---|
| Layout | KPI cards, fault-definition table/history, configuration and behavior panels. | Selected device and a single row of declared profile strategy toggles. | Implement definition/runtime/history composition in `FaultInjectionView.xaml`. |
| Typography | Status metrics and selected fault clear; history compact. | Mostly ordinary form text with little information. | Add reference hierarchy and semantic status typography. |
| Colors | Active fault green; response delay amber; errors distinct. | Dark panels, limited state color. | Standardize semantic fault states. |
| Spacing | Definitions/history left, editor/behavior right. | One wide table with large empty region. | Match two-column density. |
| Controls | Create/edit/delete, strategy settings, target/rule/trigger, activate/deactivate/clear/reset. | Only declared fault strategies can be toggled. | Separate persisted definitions from session instances and execution history; wire to fault service. |
| Data presentation | Configured/active/triggered counters and historical outcomes. | Profile strategy availability only. | Show actual runtime counters and history without deleting saved definitions on clear. |

Sources: `Views/FaultInjectionView.xaml`, `StudioShellViewModel.cs`; fault management service.

### Scenario Designer — `Scenarios.png`

| Attribute | Reference design | Production baseline | Required correction |
|---|---|---|---|
| Layout | Scenario KPI cards, workflow step table/editor, run history and settings. | Scenario JSON editor beside execution context/result panels. | Implement graphical workflow layout in `ScenariosView.xaml`; retain JSON as an advanced synchronized view. |
| Typography | Scenario title, step table and properties have clear hierarchy. | JSON/code-oriented surface. | Match form/table hierarchy. |
| Colors | Passed status green, execution context in slate panel. | Dark palette; empty context/results dominate. | Apply runtime result accents and useful empty state. |
| Spacing | Steps and history stacked left; properties/settings right. | Large editor and result cards with mostly blank area. | Use reference proportions and make the workflow visible. |
| Controls | Add/reorder/edit steps, timeout/failure/seed, validate/run/import. | Open/validate/run controls; scenario content is JSON-only. | Provide graphical step authoring, validation and run lifecycle. |
| Data presentation | Step action/device/expectation and actual run history. | Empty scenario JSON until explicitly opened. | Load selected scenario model into grid and retain actual execution history. |

Sources: `Views/ScenariosView.xaml`, `ScenarioViewModel.cs`, `StudioShellViewModel.cs`.

### Plugin Manager — `Plugins.png`

| Attribute | Reference design | Production baseline | Required correction |
|---|---|---|---|
| Layout | Installed-plugin table and detail/dependency panels; count cards. | Extension catalog table and schema panel, narrower controls; table has horizontal scrollbar. | Recompose `PluginsView.xaml` around installed plugins and selected-plugin details/dependencies. |
| Typography | Readable catalog headings and status labels. | Very small table text; header columns crowd and wrap. | Increase table text and configure columns/headers to avoid horizontal scrolling. |
| Colors | Readiness and missing-driver states have green/amber accents. | Dark table but native white header/text appearance. | Apply dark DataGrid header/row/selection templates. |
| Spacing | Table fills left panel; compact detail cards on right. | Table+schema split but schema occupies large empty area. | Match panel proportions and meaningful empty state. |
| Controls | Reload, trusted install, inspect, enable/disable, provider availability. | Trust directory, load schema and catalog selector. | Preserve safety behavior; expose required plugin management commands with capability-aware enablement. |
| Data presentation | Plugin ID/category/version/status and compatibility details. | ID/version/minimum/maximum columns, but status and dependencies absent from primary table. | Show installed/readiness and compatibility clearly. |

Sources: `Views/PluginsView.xaml`, `PluginManagerViewModel.cs`, `ProviderManagerViewModel.cs`.

### Virtual Port Manager — `VirtualPorts.png`

| Attribute | Reference design | Production baseline | Required correction |
|---|---|---|---|
| Layout | Provider metrics/catalog, pair acquisition form, active leases and diagnostics. | One mostly empty provider table; create/manage controls are explicitly absent. | Implement reference layout in `VirtualPortsView.xaml`. |
| Typography | Compact provider and lease tables with readable ownership details. | Small header text and little row data. | Apply shared table styles and show ownership. |
| Colors | Availability green, missing driver amber, safety callout. | Mostly white native table headings on dark surface. | Style grid and capability diagnostics using semantic palette. |
| Spacing | Provider/acquisition top row, leases/diagnostics below. | Empty full-width grid. | Restore reference two-column panels and useful empty states. |
| Controls | Provider refresh, configure, acquire, reserve/release owned leases, inspect. | Refresh availability only. | Add optional provider management capability interfaces and supported administrative controls. |
| Data presentation | Provider capability, endpoints, lease ownership and diagnostics. | Empty provider enumeration result. | Show accurate capability support; never claim unsupported enumeration or remove external resources. |

Sources: `Views/VirtualPortsView.xaml`, `ProviderManagerViewModel.cs`; optional provider management contracts.

### Test Sessions — `TestSessions.png`

| Attribute | Reference design | Production baseline | Required correction |
|---|---|---|---|
| Layout | Pass/duration/message KPI cards; result table and timeline left; assertion details/export right. | Fresh captures `intermediate/test-sessions-report-runtime.png` (empty) and `intermediate/test-sessions-imported-tests-runtime.png` (45 actual Studio test cases) show the reference hierarchy. The populated imported run displays 45/45 real passing tests; no assertion payload or trace is present in that source. | Verify the same layout with a real scenario containing pass and failure rows plus a linked runtime trace; preserve truthful empty states. |
| Typography | Legible result table, emphasized failed assertion and HEX details. | Production uses Segoe UI for results, green status text for passes, and Consolas for expected/actual payload fields and advanced JSON. Both captures have no failure to emphasize. | Compare a real failed assertion and supplied payload details when available. |
| Colors | Pass green/failure red and clear diagnostic treatment. | Pass results use green; selected case uses the shared blue selection state. The imported report has no failures. | Inspect red failure styling with a genuine failed report. |
| Spacing | Results/timeline and assertion/export form balanced into two columns. | The production composition is balanced into results/timeline at left and assertion/export at right. The populated table remains readable with ellipsis for long names. | Compare a selected failure's details and timeline row density against the reference. |
| Controls | Import/export, open trace, format selection, filtering and search. | Import, export, JSON/HTML/JUnit selection, report selector, case search, and live-trace navigation are present. UIA imported real JUnit data and exported JSON. Live-trace navigation is disabled for imported reports. | The selected report's associated trace cannot yet be attached/imported; broader filters and trace navigation need verification against a local session. |
| Data presentation | Device participation, expected/actual messages, duration and run trace. | Case rows show name/result/time; expected/actual/failure fields are available when source data provides them. Timeline uses actual payload-free runtime records. The imported test run has no device association or attached trace. | Add device association and trace linkage where source data supplies them; verify against a local scenario report and active simulation. |

Sources: `Views/TestSessionsView.xaml`, `StudioShellViewModel.cs`; reporting adapters.

### Logs and Traces — `LogsTraces.png`

| Attribute | Reference design | Production baseline | Required correction |
|---|---|---|---|
| Layout | KPI cards, filtered trace table, packet inspector/decoded fields and capture settings. | Full-width trace table with only a pause checkbox/search-like field. | Recompose `LogsTracesView.xaml` into filters, bounded virtualized grid, inspector and capture settings. |
| Typography | Compact but readable table; detailed packet representations in Consolas. | Very small table text and native white headers. | Increase row/header type scale and apply dark grid templates. |
| Colors | Direction/status and decoded content use subtle semantic accents. | Dark palette but native grid styling and weak selection. | Apply common DataGrid styles and selection state. |
| Spacing | Filter/table left, inspector/settings right, balanced panels. | Single table consumes almost all space. | Match reference two-column layout. |
| Controls | Device/session/direction/type filters, search, pause/resume, autoscroll, inspect, export and distinct clear commands. | Search-like box and pause only; no export/clear/inspection controls. | Implement filters, export formats and clearly separated display/history/recording deletion operations. |
| Data presentation | Timestamp/device/direction/data plus HEX/ASCII/JSON and decoded fields. | Lifecycle and diagnostic records with correlation and byte count. | Preserve diagnostics and show communication packet detail; distinguish record types. |

Sources: `Views/LogsTracesView.xaml`, `StudioShellViewModel.cs`; diagnostics/history service.

### Settings — `Settings.png`

| Attribute | Reference design | Production baseline | Required correction |
|---|---|---|---|
| Layout | Appearance/workspace/editor preferences left; simulation defaults/virtual ports/privacy right. | Appearance settings panel and workspace/diagnostics availability panel with large unused area. | Implement the complete settings form in `SettingsView.xaml`. |
| Typography | Clear subsection headings and consistent setting labels. | Repeated title; sparse content. | Use shared heading, label and helper-text roles. |
| Colors | Standard dark panels; trust/privacy callout amber. | Dark panels generally match. | Keep shared palette and style disabled/unavailable fields accurately. |
| Spacing | Two balanced columns, multiple compact settings groups. | Two panels but nearly all remaining workspace blank. | Restore two-column settings density. |
| Controls | Persistent theme/font, workspace, recent list, editor, timeout, seed, history, providers and privacy settings. | Theme/font controls disabled and explicit message says no production settings service. | Implement versioned per-user persistence, validation, recovery, reset and startup load/save. |
| Data presentation | Effective preferences and provider order. | Availability text only. | Bind displayed values to persisted settings and show validation/recovery status. |

Sources: `Views/SettingsView.xaml`, `SettingsFieldViewModel.cs`, `StudioShellViewModel.cs`; new Studio settings service.

## P19.22.11 refreshed production observation — Logs and Traces

The Release production application was relaunched after the trace screen and shared theme changes. The resulting 1536 × 1024 screen is saved at `intermediate/logs-traces-functional-runtime.png`; a reference-left/production-right image and 50% overlay are saved as `intermediate/logs-traces-side-by-side.png` and `intermediate/logs-traces-overlay.png`. The selected route now shows the three KPI cards, device/direction/type/search filters, bounded virtualized trace table, metadata inspector, capture settings, export format/action, pause/resume, and distinct display/history clear commands. The session filter is available in the toolbar. Compared with `LogsTraces.png`, the navigation and two-column panel composition are now close; the empty runtime trace yields no table rows, and the current trace model cannot supply the reference's RX/TX packet bytes or decoded fields. These are actual data/API limits, not substituted sample data. The inspector calls this out, displays sanitized metadata JSON for a selected row, and is empty until a trace is selected. These are intermediate slice comparisons, not final P19.22 acceptance artifacts.

| Attribute | Current production observation | Required remaining correction |
|---|---|---|
| Layout | KPI row; left trace filter/table/clear panel; right inspector and capture settings. | Minor spacing/density refinements after final shared-theme pass and compare against reference. |
| Typography | Segoe UI for controls, Consolas for metadata JSON. | Verify row text and disabled/selected states in populated comparison. |
| Colors | Shared dark panels and table styles render; selected navigation uses the shared blue state. | Complete final comparison after shell/theme freeze. |
| Spacing | Balanced left/right panels; table area is fixed near the reference height. | Inspect populated row density and filter alignment in a final paired screenshot. |
| Controls | Session/device/direction/kind filters, metadata search, pause/resume, auto-scroll, three export formats, display clear, confirmed simulator-history clear. | Add action-level UI automation for export/filter/clear. No delete-file action is offered because persisted recording ownership is not connected. |
| Data presentation | Current session metadata rows, inferred direction, correlation, payload length and diagnostic; counts and dropped history. | Payload-bearing capture/recording integration is needed for HEX/ASCII/raw binary and decoded protocol fields. No payload content is fabricated. |

Sources: production `Views/LogsTracesView.xaml(.cs)`, `WorkspaceViewModel`, `StudioTraceSnapshot`, `StudioTraceExportService`, and engine `SimulationSession.ClearTraceHistory`.

## Shell and shared resource findings

| Attribute | Reference design | Production baseline | Required correction |
|---|---|---|---|
| Window/title/menu | Custom dark title bar and compact File/Edit/View/Devices/Simulation/Tools/Help menu. | Menus exist; shell dimensions are close, but title/menu typography is smaller and the window border/title treatment differs. | Correct `MainWindow.xaml` layout and title/menu resources. |
| Navigation | Single 234 px rail, grouped headings, one selected route at a time, secondary editors nested under Devices. | Similar width but long list; secondary route selection leaves Settings highlighted. | Fix selected-route mapping in `StudioShellViewModel.cs`; match groups/item spacing/icon sizes in `MainWindow.xaml`. |
| Content | One page heading followed by screen panels. | Many views repeat their title/subtitle under the shell heading. | Remove duplicate headings or shell header where appropriate; preserve a single consistent title. |
| Theme/controls | Dark buttons, inputs, combo boxes, tables, menus and scrollbars. | Most cards use the desired palette, but ListBox/DataGrid headers and JSON scrollbars still show native light styling. | Inspect and correct `App.xaml`, merged dictionaries and `Resources/StudioTheme.xaml`, including implicit styles/templates and precedence. |
| Density/status | Reference status bar is compact and sits at the window bottom. | Status line is present, but global simulation controls consume top-right space on every screen. | Align status bar sizing; place global actions only where shown/needed by design. |

Shared sources: `App.xaml`, `MainWindow.xaml`, `MainWindow.xaml.cs`, `Resources/StudioTheme.xaml`, `StudioShellViewModel.cs`.

## Audit result and order

The baseline fails visual acceptance on every screen due to overall composition or control/data presentation; the mismatch is especially large on Protocol Designer, Rules, State Machines & Events, HTTP Editor, Serial Editor, Virtual Ports and Settings. Most substantial failures are not color-only and cannot be corrected by restyling the current JSON editor layouts.

Recommended correction order is the one mandated by P19.22: first shared shell/theme and route selection, then Dashboard, then graphical editors and missing capabilities. The visual audit is complete; visual verification remains failed until the final executable has been recaptured and compared.
