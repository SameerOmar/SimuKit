# 08 — SimuKit Studio (WPF)

Windows-only `net10.0-windows`, UseWPF, MVVM with CommunityToolkit.Mvvm, Microsoft.Extensions.Hosting/DI. No framework assembly references WPF. Studio is composition root; uses same host API as SDK. Separate UI-specific plugin extensions optional and trusted, never mandatory for headless use.

## Structure
Studio shell (App.xaml, MainWindow, navigation and composition); Studio.Core (workspace services, settings, document abstractions); Studio.ViewModels (ObservableObject, async commands, validation); Studio.Controls (hex viewer, schema form, packet/state visual controls). Avoid project fragmentation beyond demonstrated need. Model/service calls async; marshal snapshot/trace batches to Dispatcher; never mutate ObservableCollection from worker. Bound UI buffer, virtualized lists, throttle refresh (e.g. 100 ms), no unbounded log append. Cancellation per workspace/tab and command; disable duplicate start/stop; dispose host on workspace close. Handle unsaved changes and errors with actionable messages.

## Screens and interaction requirements
| Screen | Main controls / workflow |
|---|---|
| Welcome/workspace | new/open/import, recent workspaces, sample profiles, validation summary |
| Dashboard | device cards, lifecycle/state, endpoints copy, start/stop/reset all, fault badges |
| Device editor | name/id, transport/protocol/framing/behavior selectors, plugin schema settings, JSON preview |
| Serial editor | physical/virtual mode, provider selection, capability/availability diagnostics, baud/parity/flow control, lease preview |
| HTTP editor | loopback host/port profile settings, configured route summaries, method/path/headers/body sample request against an active loopback simulation, response status/headers/body/duration; complete matcher and response editing is in the graphical Rules screen |
| Rule editor | priority, conditions, actions, response, state transition, dry-run sample input |
| Protocol designer | ordered fields, offsets, length, endian, checksum coverage, encode/decode preview |
| State/event editor | state nodes/transitions, initial state, typed variable editor, event parameter definitions |
| Live device controls | state snapshot, variable controls, dynamically generated event fields, trigger and fault toggles |
| Fault injection | persistent profile fault definitions, registered strategy parameters, target/trigger configuration, explicit runtime activation/clearing, bounded execution history |
| Traffic monitor | virtualized RX/TX list, filters by session/device/direction/rule, timestamp, hex/ascii/json inspectors, pause display, sanitized export |
| Scenario designer | ordered steps, conditions/parallel groups, run/cancel, assertion results |
| Plugin manager | installed IDs/version/platform, validation failures, trust opt-in, reload requires stopped host |
| Virtual port manager | available providers, dependency diagnostics, owned leases, explicit safe cleanup |
| Test reports | assertions, timeline, trace tail, export JSON/HTML/JUnit |
| Settings | theme, accessibility, log limits, default provider preference, workspace paths |

Navigation: the Windows Studio opens on a dark simulation dashboard with a left module/profile sidebar, workspace actions above, runtime device cards, and a lower split for device controls and the communication monitor. The dashboard reads real session snapshots and bounded, payload-free traces; it does not include sample runtime values. The profile editor, device editor, JSON tools, managers, reports and other existing screens remain reachable from navigation and menus. Use keyboard shortcuts (Ctrl+O/S, F5 start, Shift+F5 stop), confirm destructive actions, provide non-color status labels. Support DPI scaling; theme selection and high-contrast review remain future work.

The Logs and Traces view filters the current bounded Studio trace snapshot by session, device, inferred direction, kind, and metadata text. JSON, CSV, and plain-text exports contain metadata only. Clearing the display is local to the view; clearing simulator history requires confirmation and calls the active engine session. Neither command deletes persisted recording files. Studio trace snapshots do not currently retain payload bytes, so packet HEX/ASCII views, decoded fields, and raw-binary trace export are unavailable and must not be synthesized from payload lengths.

## Viewmodel contracts
WorkspaceVM owns editable draft and validation state, not runtime state; SessionVM owns host handle and read-only snapshots; DeviceVM exposes start/stop/reset/trigger commands; PluginCatalogVM reads descriptors; TrafficVM batches subscriptions and disposes on close. Services: IWorkspaceStore (atomic save via temp file + replace), IProfileValidator, ISimulationController, IUiDispatcher, IFileDialogService, INotificationService. All viewmodels testable without WPF window. Dirty flag changes on edit; running session uses immutable snapshot; editing requires restart or explicit supported runtime control. Do not silently hot apply profile edits.

## Dynamic schema forms
Render supported JSON Schema subset: string/number/integer/bool, enum, object, arrays, required, defaults, descriptions, min/max, pattern, simple conditional visibility via UI hints. Plugin settings editor schema supplied by descriptor, no plugin ID switch. Unsupported complex schema falls back to validated raw JSON editor. UI hints optional (order, group, multiline, secret, file picker); mask secrets and never log them. Structural and semantic validator remains authority. Unknown plugin settings preserved on load/save. Custom WPF editor extensions can register separate trusted assembly against UI contract; headless plugin remains independent.

## Delivery slices
P19.01 shell/navigation; .02 workspace/dashboard; .03 device/profile editor; .04 JSON editor/validation; .05 serial/provider forms; .06 HTTP route editor; .07 protocol designer; .08 rules; .09 states; .10 events; .11 traffic; .12 faults; .13 scenarios; .14 plugins; .15 ports; .16 reports; .17 workspace export; .18 installer. Each slice includes VM tests, screenshot/manual smoke acceptance on Windows, no duplicated engine logic. Basic Studio preview can ship before visual graph editors; full P19 gate requires all planned screens or documented scope revision.

## P19 implementation scope
The delivered Studio keeps JSON as the canonical profile format and preserves arbitrary plugin identifiers and fields. P19.22 adds partial graphical protocol and rule editors, a state/event editor, and serial endpoint diagnostics in the existing production WPF application. These editors remain incomplete and do not change the full P19.22 acceptance gate. Runtime states, variables, events, faults, traffic, validation, scenarios, plugin/provider managers, reports and workspace export have dedicated screens. The publish screen stages a portable folder; the signed installer belongs to P21 release packaging.

Settings fields are generated from JSON Schema data, including required values, defaults, enums, descriptions, numeric bounds and secret masking. The visible generated JSON preview redacts secret properties; the in-memory settings serialization is exposed only to trusted code. Unsupported nested values remain editable in raw JSON and are preserved. Engine validation remains authoritative. The UI has accessible names, live status announcements and Ctrl+O/Ctrl+S/F5/Shift+F5 shortcuts. A Windows visual/manual accessibility review is still required before release; architecture and runtime behavior are covered by automated tests.
