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
    /// <summary>Confirms a temporary open attempt against a physical serial endpoint.</summary>
    bool ConfirmSerialEndpointAccess(string portName);
    /// <summary>Confirms deletion of a provider-owned virtual port pair.</summary>
    bool ConfirmDeleteOwnedVirtualPair(string clientPort, string simulatorPort);
    /// <summary>Selects a scenario document from within the workspace root.</summary>
    string? OpenScenario(string workspaceRoot);
    /// <summary>Selects a report JSON or JUnit XML file to import as data.</summary>
    string? OpenTestReport(string? initialDirectory) => null;
    /// <summary>Selects the destination path for a report export.</summary>
    string? SaveTestReport(string? initialDirectory, string format) => null;
    /// <summary>Selects a destination file for a sanitized trace export.</summary>
    string? SaveTraceExport(string? initialDirectory, string format) => null;
    /// <summary>Confirms clearing retained history from the active in-memory simulator session.</summary>
    bool ConfirmClearSimulatorTraceHistory() => false;
}
