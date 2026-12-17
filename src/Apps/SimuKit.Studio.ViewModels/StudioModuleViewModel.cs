// -----------------------------------------------------------------------
//  <copyright file="StudioModuleViewModel.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

namespace SimuKit.Studio.ViewModels;

/// <summary>Accessible left-navigation entry for one Studio workspace screen.</summary>
public sealed record StudioModuleViewModel(string Id, string Title, string Description, string IconLabel)
{
    /// <summary>Visual section used to organize route entries in the Studio navigation rail.</summary>
    public string NavigationGroup => Id switch
    {
        "dashboard" or "simulator-editor" or "serial" or "http" or "workspace" => "WORKSPACE",
        "protocol" or "rules" or "states" or "events" or "faults" or "scenarios" => "DESIGN & SIMULATE",
        "plugins" or "ports" or "reports" or "traffic" or "settings" => "INSPECT & MANAGE",
        _ => "TOOLS"
    };

    /// <summary>Compact label used to keep route names readable in the fixed-width navigation rail.</summary>
    public string NavigationTitle => Id switch
    {
        "simulator-editor" => "Simulators",
        "serial" => "Serial editor",
        "http" => "HTTP editor",
        "protocol" => "Protocol designer",
        "rules" => "Rules and responses",
        "states" => "State machines",
        "events" => "Live controls",
        "reports" => "Test sessions",
        "traffic" => "Logs & Traces",
        "ports" => "Virtual ports",
        "plugins" => "Plugin manager",
        _ => Title
    };
}
