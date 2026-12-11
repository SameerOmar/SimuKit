# SimuKit Studio — WPF Screen Design Pack

A cohesive dark-theme visual prototype for SimuKit Studio, based on the earlier dashboard. Includes 16 native WPF UserControl views (15 additional screens and a refreshed dashboard), a shared theme, navigation shell, and 1536 × 1024 PNG design previews.

## Open the prototype on Windows

Install the .NET 10 SDK and the Visual Studio .NET desktop development workload. Open `Wpf/SimuKit.Studio.Mockup.csproj`, or run:

```powershell
cd Wpf
dotnet build
dotnet run
```

The shell selects views from a fixed route list and supports basic window controls. No SimuKit runtime, drivers, or third-party UI libraries are required. This is a **visual prototype**: forms contain sample values, and buttons for simulation, configuration persistence, plugin installation, test execution, etc. are intentionally not connected to services. The only implemented application logic is navigation and window controls. Views are declarative UserControls and can be migrated into your actual SimuKit Studio project with `Theme.xaml`. Use the production application DI, MVVM navigation, async commands, validation, and runtime session API instead of the prototype's navigation logic.

## Screens

| Screen | WPF source | PNG preview |
|---|---|---|
| Simulation Dashboard | `Wpf/Views/DashboardView.xaml` | `Previews/Dashboard.png` |
| Devices | `Wpf/Views/DevicesView.xaml` | `Previews/Devices.png` |
| Profiles & Workspace | `Wpf/Views/ProfilesView.xaml` | `Previews/Profiles.png` |
| Serial Device Editor | `Wpf/Views/SerialEditorView.xaml` | `Previews/SerialEditor.png` |
| HTTP Device Editor | `Wpf/Views/HttpEditorView.xaml` | `Previews/HttpEditor.png` |
| Protocol Designer | `Wpf/Views/ProtocolDesignerView.xaml` | `Previews/ProtocolDesigner.png` |
| Rules & Responses | `Wpf/Views/RulesView.xaml` | `Previews/Rules.png` |
| State Machines & Events | `Wpf/Views/StatesEventsView.xaml` | `Previews/StatesEvents.png` |
| Live Device Controls | `Wpf/Views/LiveControlsView.xaml` | `Previews/LiveControls.png` |
| Fault Injection | `Wpf/Views/FaultInjectionView.xaml` | `Previews/FaultInjection.png` |
| Scenario Designer | `Wpf/Views/ScenariosView.xaml` | `Previews/Scenarios.png` |
| Plugin Manager | `Wpf/Views/PluginsView.xaml` | `Previews/Plugins.png` |
| Virtual Port Manager | `Wpf/Views/VirtualPortsView.xaml` | `Previews/VirtualPorts.png` |
| Test Sessions | `Wpf/Views/TestSessionsView.xaml` | `Previews/TestSessions.png` |
| Logs & Traces | `Wpf/Views/LogsTracesView.xaml` | `Previews/LogsTraces.png` |
| Settings | `Wpf/Views/SettingsView.xaml` | `Previews/Settings.png` |

## Integration instructions for Codex

- Copy the views and shared theme into the actual WPF Studio project, adapting namespaces and navigation to its architecture. Keep WPF references out of all headless projects.
- Replace mock tables and values with strongly typed view models and virtualized ItemsControls/DataGrids; replace button labels with AsyncRelayCommand bindings. The static sample rows in this prototype are not production data bindings.
- Generate configuration editors from plugin-provided JSON schemas where possible. Do not hardcode provider names or protocol types into the production renderer. The provider names in these mockups illustrate a sample installation.
- Use real immutable runtime snapshots; marshal event and trace updates to the Dispatcher, bound history buffers, and dispose subscriptions. Use validation feedback, keyboard navigation, high contrast, responsive layouts, and accessibility labels.
- Persist JSON drafts only on explicit save; do not silently apply edits to live sessions. Use trusted plugins and explicit driver installation.
- Validate WPF layout and compilation on Windows, including high DPI, minimum window dimensions and scroll behavior.

## Preview status

The PNGs are browser-rendered design mockups generated from the same layout/content specification as the XAML. They are not screenshots of compiled WPF. Small differences in fonts, spacing and native control rendering are expected. XAML is checked as XML in this environment; Windows WPF compilation and interaction testing have not been performed. All data and plugin statuses are illustrative; no live devices or driver availability were verified.
