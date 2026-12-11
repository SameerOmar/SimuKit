// -----------------------------------------------------------------------
//  <copyright file="StudioShellViewModel.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;

namespace SimuKit.Studio.ViewModels;

/// <summary>Application shell with keyboard-addressable navigation for the P19 Studio screens.</summary>
public sealed partial class StudioShellViewModel : ObservableObject
{
    /// <summary>Creates the Studio shell for the supplied workspace services.</summary>
    public StudioShellViewModel(WorkspaceViewModel workspace, PluginManagerViewModel pluginManager,
        ProviderManagerViewModel providerManager, ScenarioViewModel scenario, PublisherViewModel publisher)
    {
        Workspace = workspace;
        PluginManager = pluginManager;
        ProviderManager = providerManager;
        Scenario = scenario;
        Publisher = publisher;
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
    /// <summary>Workspace navigation modules, including the planned editor and manager screens.</summary>
    public ObservableCollection<StudioModuleViewModel> Modules { get; } = [];
    /// <summary>Production screens shown in the left sidebar in their visual design order.</summary>
    public ObservableCollection<StudioModuleViewModel> NavigationModules { get; } = [];
    /// <summary>Additional tools reachable from the View menu.</summary>
    public ObservableCollection<StudioModuleViewModel> SecondaryModules { get; } = [];
    /// <summary>Current module rendered in the workspace pane.</summary>
    [ObservableProperty]
    private StudioModuleViewModel? _selectedModule;

    /// <summary>Selects a workspace module from the shell menu or dashboard actions.</summary>
    [CommunityToolkit.Mvvm.Input.RelayCommand]
    private void SelectModule(string? moduleId)
    {
        StudioModuleViewModel? module = Modules.FirstOrDefault(item => StringComparer.Ordinal.Equals(item.Id, moduleId));
        if (module is null) return;
        SelectedModule = module;
        if (module.Id == "workspace") Workspace.Status = "Edit the workspace JSON to add or remove device profile references, then save and validate.";
    }

    private static readonly Dictionary<string, int> NavigationOrder = new(StringComparer.Ordinal)
    {
        ["dashboard"] = 0, ["device-editor"] = 1, ["serial"] = 2, ["http"] = 3,
        ["workspace"] = 4, ["protocol"] = 5, ["rules"] = 6, ["states"] = 7,
        ["events"] = 8, ["faults"] = 9, ["scenarios"] = 10, ["plugins"] = 11,
        ["ports"] = 12, ["reports"] = 13, ["traffic"] = 14, ["settings"] = 15
    };

    private static readonly HashSet<string> NavigationIds = new(NavigationOrder.Keys, StringComparer.Ordinal);

    /// <summary>All P19.01–P19.18 navigation surfaces.</summary>
    public static IReadOnlyList<StudioModuleViewModel> ModulesForP19 { get; } =
    [
        new("dashboard", "Dashboard", "Manage virtual devices, run simulations and monitor communication in real time.", "\uE80F"),
        new("device-editor", "Devices", "Edit device profiles with safe defaults and canonical JSON.", "\uE7F4"),
        new("workspace", "Profiles", "Open, create and organize JSON simulation workspaces and device profiles.", "\uE8A5"),
        new("plugins", "Plugins", "Inspect registered extensions and manage explicitly trusted plugins.", "\uE8D7"),
        new("scenarios", "Scenarios", "Browse and validate data-only scenario documents.", "\uE768"),
        new("reports", "Test Sessions", "Review sanitized runtime outcomes and validation diagnostics.", "\uE9D9"),
        new("traffic", "Logs & Traces", "Review bounded, payload-free device and transport traces.", "\uE9D9"),
        new("ports", "Virtual Ports", "Inspect virtual-port provider availability and endpoint ownership.", "\uE756"),
        new("settings", "Settings", "View the Studio settings surface and current settings availability.", "\uE713"),
        new("json", "JSON and validation", "Edit canonical JSON and review file and JSON pointer diagnostics.", "2"),
        new("serial", "Serial Device Editor", "Configure physical or virtual serial settings and inspect providers.", "\uE7F4"),
        new("http", "HTTP Device Editor", "Edit HTTP transport routes, matchers and responses.", "\uE774"),
        new("protocol", "Protocol Designer", "Inspect protocol and framing selections and ordered packet fields.", "\uE8A5"),
        new("rules", "Rules & Responses", "Review rule priorities, matchers, actions and response declarations.", "\uE713"),
        new("states", "State Machines & Events", "Inspect live state and edit declared typed variables.", "\uE9D9"),
        new("events", "Live Device Controls", "Trigger declared device events with JSON parameters.", "\uE814"),
        new("faults", "Fault Injection", "Enable and disable profile-declared runtime faults.", "\uE7BA"),
        new("export", "Workspace export", "Copy workspace and referenced profiles to a portable folder.", "E"),
        new("install", "Install and publish", "Prepare a portable Studio publish folder without installing drivers.", "\uE8B7")
    ];

    /// <summary>Returns sidebar modules in their approved design order.</summary>
    public static IReadOnlyList<StudioModuleViewModel> OrderedNavigationModules { get; } =
        ModulesForP19.Where(module => NavigationOrder.ContainsKey(module.Id))
            .OrderBy(module => NavigationOrder[module.Id]).ToArray();
}
