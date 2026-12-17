// -----------------------------------------------------------------------
//  <copyright file="IStudioDialogs.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

namespace SimuKit.Studio.Core;

/// <summary>UI-neutral file picker and confirmation operations supplied by a desktop composition root.</summary>
public interface IStudioDialogs
{
    /// <summary>Prompts for a new simulator profile's name and supported transport template.</summary>
    ValueTask<StudioNewSimulatorRequest?> CreateSimulatorProfileAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return ValueTask.FromResult<StudioNewSimulatorRequest?>(null);
    }
    /// <summary>Selects a workspace JSON file to open.</summary>
    string? OpenWorkspace(string? initialDirectory);
    /// <summary>Asynchronously selects a workspace JSON file; desktop hosts may provide a native async picker.</summary>
    ValueTask<string?> OpenWorkspaceAsync(string? initialDirectory, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return ValueTask.FromResult(OpenWorkspace(initialDirectory));
    }
    /// <summary>Selects an external SimuKit simulator profile JSON file to copy into the active workspace.</summary>
    ValueTask<string?> OpenSimulatorProfileAsync(string? initialDirectory, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return ValueTask.FromResult<string?>(null);
    }
    /// <summary>Selects a destination workspace JSON path.</summary>
    string? SaveWorkspace(string? initialDirectory);
    /// <summary>Asynchronously selects a destination workspace JSON path; desktop hosts may provide a native async picker.</summary>
    ValueTask<string?> SaveWorkspaceAsync(string? initialDirectory, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return ValueTask.FromResult(SaveWorkspace(initialDirectory));
    }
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
    /// <summary>Asynchronously confirms a temporary open attempt; the default preserves existing desktop implementations.</summary>
    ValueTask<bool> ConfirmSerialEndpointAccessAsync(string portName, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return ValueTask.FromResult(ConfirmSerialEndpointAccess(portName));
    }
    /// <summary>Confirms deletion of a provider-owned virtual port pair.</summary>
    bool ConfirmDeleteOwnedVirtualPair(string clientPort, string simulatorPort);
    /// <summary>Selects a scenario document from within the workspace root.</summary>
    string? OpenScenario(string workspaceRoot);
    /// <summary>Asynchronously selects a scenario document; desktop hosts may provide a native async picker.</summary>
    ValueTask<string?> OpenScenarioAsync(string workspaceRoot, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return ValueTask.FromResult(OpenScenario(workspaceRoot));
    }
    /// <summary>Asynchronously selects a destination path for a scenario within the workspace.</summary>
    ValueTask<string?> SaveScenarioAsync(string workspaceRoot, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return ValueTask.FromResult<string?>(null);
    }
    /// <summary>Selects a report JSON or JUnit XML file to import as data.</summary>
    string? OpenTestReport(string? initialDirectory) => null;
    /// <summary>Asynchronously selects a report JSON or JUnit XML file to import as data.</summary>
    ValueTask<string?> OpenTestReportAsync(string? initialDirectory, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return ValueTask.FromResult(OpenTestReport(initialDirectory));
    }
    /// <summary>Selects the destination path for a report export.</summary>
    string? SaveTestReport(string? initialDirectory, string format) => null;
    /// <summary>Asynchronously selects the destination path for a report export.</summary>
    ValueTask<string?> SaveTestReportAsync(string? initialDirectory, string format, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return ValueTask.FromResult(SaveTestReport(initialDirectory, format));
    }
    /// <summary>Selects a destination file for a sanitized trace export.</summary>
    string? SaveTraceExport(string? initialDirectory, string format) => null;
    /// <summary>Asynchronously selects a destination file for a sanitized trace export.</summary>
    ValueTask<string?> SaveTraceExportAsync(string? initialDirectory, string format, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return ValueTask.FromResult(SaveTraceExport(initialDirectory, format));
    }
    /// <summary>Confirms clearing retained history from the active in-memory simulator session.</summary>
    bool ConfirmClearSimulatorTraceHistory() => false;
    /// <summary>Asynchronously confirms clearing retained history from the active in-memory simulator session.</summary>
    ValueTask<bool> ConfirmClearSimulatorTraceHistoryAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return ValueTask.FromResult(ConfirmClearSimulatorTraceHistory());
    }
}

/// <summary>Transport and display name selected for a new portable simulator profile.</summary>
public sealed record StudioNewSimulatorRequest(string Name, string Transport);
