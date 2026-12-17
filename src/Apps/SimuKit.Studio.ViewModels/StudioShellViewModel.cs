// -----------------------------------------------------------------------
//  <copyright file="StudioShellViewModel.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Collections.ObjectModel;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;

namespace SimuKit.Studio.ViewModels;

/// <summary>Application shell with keyboard-addressable navigation for the P19 Studio screens.</summary>
public sealed partial class StudioShellViewModel : ObservableObject
{
    /// <summary>Creates the Studio shell for the supplied workspace services.</summary>
    public StudioShellViewModel(WorkspaceViewModel workspace, PluginManagerViewModel pluginManager,
        ProviderManagerViewModel providerManager, ScenarioViewModel scenario, PublisherViewModel publisher,
        StudioSettingsViewModel settings)
    {
        Workspace = workspace;
        PluginManager = pluginManager;
        ProviderManager = providerManager;
        Scenario = scenario;
        Publisher = publisher;
        Settings = settings;
        foreach (StudioModuleViewModel module in ModulesForP19) Modules.Add(module);
        foreach (StudioModuleViewModel module in OrderedNavigationModules) NavigationModules.Add(module);
        foreach (StudioModuleViewModel module in Modules.Where(module => !NavigationIds.Contains(module.Id))) SecondaryModules.Add(module);
        SelectedModule = Modules.First(module => module.Id == "dashboard");
    }

    /// <summary>Workspace, validation, session and live-control workflows.</summary>
    public WorkspaceViewModel Workspace { get; }
    /// <summary>Registered and trusted plugin catalog and settings forms.</summary>
    public PluginManagerViewModel PluginManager { get; }
    /// <summary>Virtual-port provider doctor and availability surface.</summary>
    public ProviderManagerViewModel ProviderManager { get; }
    /// <summary>Scenario validation and execution workflow.</summary>
    public ScenarioViewModel Scenario { get; }
    /// <summary>Portable application output workflow.</summary>
    public PublisherViewModel Publisher { get; }
    /// <summary>Persistent per-user Studio preferences.</summary>
    public StudioSettingsViewModel Settings { get; }
    /// <summary>Workspace navigation modules, including the planned editor and manager screens.</summary>
    public ObservableCollection<StudioModuleViewModel> Modules { get; } = [];
    /// <summary>Production screens shown in the left sidebar in their visual design order.</summary>
    public ObservableCollection<StudioModuleViewModel> NavigationModules { get; } = [];
    /// <summary>Additional tools reachable from the View menu.</summary>
    public ObservableCollection<StudioModuleViewModel> SecondaryModules { get; } = [];
    /// <summary>Current module rendered in the workspace pane.</summary>
    [ObservableProperty]
    private StudioModuleViewModel? _selectedModule;

    /// <summary>Whether the Dashboard route is currently selected.</summary>
    public bool IsDashboardSelected => StringComparer.Ordinal.Equals(SelectedModule?.Id, "dashboard");

    /// <summary>Whether the simulator inventory route is currently selected.</summary>
    public bool IsSimulatorsSelected => StringComparer.Ordinal.Equals(SelectedModule?.Id, "simulator-editor");

    /// <summary>Whether the Serial editor route is currently selected.</summary>
    public bool IsSerialEditorSelected => StringComparer.Ordinal.Equals(SelectedModule?.Id, "serial");

    /// <summary>Whether the HTTP Simulator Editor route is currently selected.</summary>
    public bool IsHttpEditorSelected => StringComparer.Ordinal.Equals(SelectedModule?.Id, "http");

    /// <summary>Whether the graphical Protocol Designer route is selected.</summary>
    public bool IsProtocolDesignerSelected => StringComparer.Ordinal.Equals(SelectedModule?.Id, "protocol");

    /// <summary>Whether the graphical Rules &amp; Responses route is currently selected.</summary>
    public bool IsRulesDesignerSelected => StringComparer.Ordinal.Equals(SelectedModule?.Id, "rules");

    /// <summary>Whether the graphical State Machines and Events route is selected.</summary>
    public bool IsStateDesignerSelected => StringComparer.Ordinal.Equals(SelectedModule?.Id, "states");

    /// <summary>Whether the Live Simulator Controls runtime route is selected.</summary>
    public bool IsLiveControlsSelected => StringComparer.Ordinal.Equals(SelectedModule?.Id, "events");

    /// <summary>Whether the workspace and profile management route is currently selected.</summary>
    public bool IsProfilesSelected => StringComparer.Ordinal.Equals(SelectedModule?.Id, "workspace");

    /// <summary>Whether the scenario designer route is currently selected.</summary>
    public bool IsScenariosSelected => StringComparer.Ordinal.Equals(SelectedModule?.Id, "scenarios");

    /// <summary>Whether the Test Sessions route is currently selected.</summary>
    public bool IsReportsSelected => StringComparer.Ordinal.Equals(SelectedModule?.Id, "reports");

    /// <summary>Whether the Logs and Traces route is currently selected.</summary>
    public bool IsTrafficSelected => StringComparer.Ordinal.Equals(SelectedModule?.Id, "traffic");

    /// <summary>Whether the Fault Injection route is currently selected.</summary>
    public bool IsFaultsSelected => StringComparer.Ordinal.Equals(SelectedModule?.Id, "faults");

    /// <summary>Whether the Plugin Manager route is currently selected.</summary>
    public bool IsPluginsSelected => StringComparer.Ordinal.Equals(SelectedModule?.Id, "plugins");

    /// <summary>Whether the Virtual Port Manager route is currently selected.</summary>
    public bool IsPortsSelected => StringComparer.Ordinal.Equals(SelectedModule?.Id, "ports");

    /// <summary>Whether the Settings route is currently selected.</summary>
    public bool IsSettingsSelected => StringComparer.Ordinal.Equals(SelectedModule?.Id, "settings");

    /// <summary>Selects a workspace module from the shell menu or dashboard actions.</summary>
    [CommunityToolkit.Mvvm.Input.RelayCommand]
    private void SelectModule(string? moduleId)
    {
        StudioModuleViewModel? module = Modules.FirstOrDefault(item => StringComparer.Ordinal.Equals(item.Id, moduleId));
        if (module is null) return;
        SelectedModule = module;
        if (module.Id == "workspace") Workspace.Status = "Edit the workspace JSON to add or remove simulator profile references, then save and validate.";
    }

    /// <summary>Selects a simulator and opens its graphical transport editor.</summary>
    [CommunityToolkit.Mvvm.Input.RelayCommand]
    private void EditSimulator(StudioDashboardSimulatorViewModel? simulator)
    {
        if (simulator is null) return;
        Workspace.SelectedDashboardSimulator = Workspace.DashboardSimulators.FirstOrDefault(row => StringComparer.Ordinal.Equals(row.Id, simulator.Id));
        SelectModule(StringComparer.OrdinalIgnoreCase.Equals(simulator.Transport, "HTTP") ? "http" :
            StringComparer.OrdinalIgnoreCase.Equals(simulator.Transport, "Serial") ? "serial" : "protocol");
    }

    /// <summary>Selects a simulator and opens its live runtime controls.</summary>
    [CommunityToolkit.Mvvm.Input.RelayCommand]
    private void OpenSimulatorLiveControls(StudioDashboardSimulatorViewModel? simulator)
    {
        if (simulator is null) return;
        Workspace.SelectedDashboardSimulator = Workspace.DashboardSimulators.FirstOrDefault(row => StringComparer.Ordinal.Equals(row.Id, simulator.Id));
        SelectModule("events");
    }

    /// <summary>Selects a workspace profile and opens its matching graphical editor.</summary>
    [CommunityToolkit.Mvvm.Input.RelayCommand]
    private void EditWorkspaceProfile(SimuKit.Studio.Core.WorkspaceProfileDocument? profile)
    {
        if (profile is null) return;
        Workspace.SelectedProfile = Workspace.Profiles.FirstOrDefault(item => StringComparer.Ordinal.Equals(item.Reference, profile.Reference));
        string moduleId = "protocol";
        try
        {
            using JsonDocument json = JsonDocument.Parse(profile.Json);
            string? transportPlugin = json.RootElement.TryGetProperty("transport", out JsonElement transport) &&
                transport.TryGetProperty("plugin", out JsonElement plugin) && plugin.ValueKind == JsonValueKind.String
                ? plugin.GetString() : null;
            moduleId = transportPlugin switch
            {
                "transport.serial" => "serial",
                "transport.http" => "http",
                _ => "protocol"
            };
        }
        catch (JsonException) { }
        SelectModule(moduleId);
    }

    partial void OnSelectedModuleChanged(StudioModuleViewModel? value)
    {
        OnPropertyChanged(nameof(IsDashboardSelected));
        OnPropertyChanged(nameof(IsSimulatorsSelected));
        OnPropertyChanged(nameof(IsSerialEditorSelected));
        OnPropertyChanged(nameof(IsHttpEditorSelected));
        OnPropertyChanged(nameof(IsProtocolDesignerSelected));
        OnPropertyChanged(nameof(IsRulesDesignerSelected));
        OnPropertyChanged(nameof(IsStateDesignerSelected));
        OnPropertyChanged(nameof(IsLiveControlsSelected));
        OnPropertyChanged(nameof(IsProfilesSelected));
        OnPropertyChanged(nameof(IsScenariosSelected));
        OnPropertyChanged(nameof(IsReportsSelected));
        OnPropertyChanged(nameof(IsTrafficSelected));
        OnPropertyChanged(nameof(IsFaultsSelected));
        OnPropertyChanged(nameof(IsPluginsSelected));
        OnPropertyChanged(nameof(IsPortsSelected));
        OnPropertyChanged(nameof(IsSettingsSelected));
    }

    private static readonly Dictionary<string, int> NavigationOrder = new(StringComparer.Ordinal)
    {
        ["dashboard"] = 0, ["simulator-editor"] = 1, ["serial"] = 2, ["http"] = 3,
        ["workspace"] = 4, ["protocol"] = 5, ["rules"] = 6, ["states"] = 7,
        ["events"] = 8, ["faults"] = 9, ["scenarios"] = 10, ["plugins"] = 11,
        ["ports"] = 12, ["reports"] = 13, ["traffic"] = 14, ["settings"] = 15
    };

    private static readonly HashSet<string> NavigationIds = new(NavigationOrder.Keys, StringComparer.Ordinal);

    /// <summary>All P19.01–P19.18 navigation surfaces.</summary>
    public static IReadOnlyList<StudioModuleViewModel> ModulesForP19 { get; } =
    [
        new("dashboard", "Dashboard", "Manage virtual simulators, run simulations and monitor communication in real time.", "\uE80F"),
        new("simulator-editor", "Simulators", "Edit simulator profiles with safe defaults and canonical JSON.", "\uE7F4"),
        new("workspace", "Profiles", "Open, create and organize JSON simulation workspaces and simulator profiles.", "\uE8A5"),
        new("plugins", "Plugins", "Inspect registered extensions and manage explicitly trusted plugins.", "\uE8D7"),
        new("scenarios", "Scenarios", "Browse and validate data-only scenario documents.", "\uE768"),
        new("reports", "Test Sessions", "Review sanitized runtime outcomes and validation diagnostics.", "\uE9D9"),
        new("traffic", "Logs & Traces", "Review bounded, payload-free simulator and transport traces.", "\uE9D9"),
        new("ports", "Virtual Ports", "Inspect virtual-port provider availability and endpoint ownership.", "\uE756"),
        new("settings", "Settings", "View the Studio settings surface and current settings availability.", "\uE713"),
        new("json", "JSON and validation", "Edit canonical JSON and review file and JSON pointer diagnostics.", "2"),
        new("serial", "Serial Simulator Editor", "Configure physical or virtual serial settings and inspect providers.", "\uE7F4"),
        new("http", "HTTP Simulator Editor", "Edit HTTP transport routes, matchers and responses.", "\uE774"),
        new("protocol", "Protocol Designer", "Inspect protocol and framing selections and ordered packet fields.", "\uE8A5"),
        new("rules", "Rules & Responses", "Review rule priorities, matchers, actions and response declarations.", "\uE713"),
        new("states", "State Machines & Events", "Inspect live state and edit declared typed variables.", "\uE9D9"),
        new("events", "Live Simulator Controls", "Trigger declared simulator events with JSON parameters.", "\uE814"),
        new("faults", "Fault Injection", "Enable and disable profile-declared runtime faults.", "\uE7BA"),
        new("export", "Workspace export", "Copy workspace and referenced profiles to a portable folder.", "E"),
        new("install", "Install and publish", "Prepare a portable Studio publish folder without installing drivers.", "\uE8B7")
    ];

    /// <summary>Returns sidebar modules in their approved design order.</summary>
    public static IReadOnlyList<StudioModuleViewModel> OrderedNavigationModules { get; } =
        ModulesForP19.Where(module => NavigationOrder.ContainsKey(module.Id))
            .OrderBy(module => NavigationOrder[module.Id]).ToArray();
}
