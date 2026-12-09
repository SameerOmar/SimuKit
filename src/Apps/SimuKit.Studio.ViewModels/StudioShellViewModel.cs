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
        SelectedModule = Modules[0];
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
    /// <summary>Current module rendered in the workspace pane.</summary>
    [ObservableProperty]
    private StudioModuleViewModel? _selectedModule;

    /// <summary>All P19.01–P19.18 navigation surfaces.</summary>
    public static IReadOnlyList<StudioModuleViewModel> ModulesForP19 { get; } =
    [
        new("workspace", "Workspace", "Open, create and organize JSON simulation workspaces.", "W"),
        new("dashboard", "Dashboard", "View ready devices, lifecycle, endpoints and session controls.", "D"),
        new("device-editor", "Device editor", "Edit a device profile with safe defaults and JSON preview.", "1"),
        new("json", "JSON and validation", "Edit canonical JSON and review file and JSON pointer diagnostics.", "2"),
        new("serial", "Serial and providers", "Configure physical or virtual serial settings and inspect providers.", "3"),
        new("http", "HTTP routes", "Edit HTTP transport routes, matchers and responses.", "4"),
        new("protocol", "Protocol designer", "Inspect protocol and framing selections and ordered packet fields.", "5"),
        new("rules", "Rules", "Review rule priorities, matchers, actions and response declarations.", "6"),
        new("states", "States and variables", "Inspect live state and edit declared typed variables.", "7"),
        new("events", "Events", "Trigger declared device events with JSON parameters.", "8"),
        new("traffic", "Traffic monitor", "Review bounded, payload-free trace with filters and pause.", "9"),
        new("faults", "Faults", "Enable and disable profile-declared runtime faults.", "!"),
        new("scenarios", "Scenarios", "Browse and validate data-only scenario documents.", "S"),
        new("plugins", "Plugin manager", "Inspect registered extensions and edit settings from JSON Schema.", "P"),
        new("ports", "Virtual ports", "Inspect provider availability and endpoint ownership diagnostics.", "V"),
        new("reports", "Test reports", "Review sanitized runtime outcomes and validation diagnostics.", "R"),
        new("export", "Workspace export", "Copy workspace and referenced profiles to a portable folder.", "E"),
        new("install", "Install and publish", "Prepare a portable Studio publish folder without installing drivers.", "I")
    ];
}
