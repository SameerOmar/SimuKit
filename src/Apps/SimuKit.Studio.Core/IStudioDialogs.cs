// -----------------------------------------------------------------------
//  <copyright file="IStudioDialogs.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

namespace SimuKit.Studio.Core;

/// <summary>UI-neutral file picker operations supplied by the WPF composition root.</summary>
public interface IStudioDialogs
{
    /// <summary>Selects a workspace JSON file to open.</summary>
    string? OpenWorkspace(string? initialDirectory);
    /// <summary>Selects a destination workspace JSON path.</summary>
    string? SaveWorkspace(string? initialDirectory);
    /// <summary>Selects a folder for workspace export or portable deployment.</summary>
    string? SelectDirectory(string? initialDirectory);
    /// <summary>Selects a JSON Schema file under the active workspace root.</summary>
    string? OpenSchema(string workspaceRoot);
    /// <summary>Selects a trusted plugin discovery directory.</summary>
    string? SelectPluginDirectory(string? initialDirectory);
    /// <summary>Confirms same-process execution of selected third-party plugin IDs.</summary>
    bool ConfirmPluginTrust(string directory, IReadOnlyList<string> pluginIds);
    /// <summary>Selects a scenario document from within the workspace root.</summary>
    string? OpenScenario(string workspaceRoot);
}
