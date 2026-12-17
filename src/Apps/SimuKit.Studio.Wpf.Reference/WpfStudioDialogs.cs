// -----------------------------------------------------------------------
//  <copyright file="WpfStudioDialogs.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using Microsoft.Win32;
using SimuKit.Studio.Core;
using System.Windows;

namespace SimuKit.Studio;

internal sealed class WpfStudioDialogs : IStudioDialogs
{
    public string? OpenWorkspace(string? initialDirectory)
    {
        OpenFileDialog dialog = new() { Title = "Open SimuKit workspace", Filter = "SimuKit workspace (*.json)|*.json|JSON files (*.json)|*.json", InitialDirectory = ExistingDirectory(initialDirectory), CheckFileExists = true, Multiselect = false };
        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }

    public string? SaveWorkspace(string? initialDirectory)
    {
        SaveFileDialog dialog = new() { Title = "Create SimuKit workspace", Filter = "SimuKit workspace (*.json)|*.json", DefaultExt = ".json", AddExtension = true, InitialDirectory = ExistingDirectory(initialDirectory), FileName = "workspace.json" };
        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }

    public string? SelectDirectory(string? initialDirectory)
    {
        OpenFolderDialog dialog = new() { Title = "Select a destination folder", InitialDirectory = ExistingDirectory(initialDirectory), Multiselect = false };
        return dialog.ShowDialog() == true ? dialog.FolderName : null;
    }

    public string? OpenSchema(string workspaceRoot) => OpenWorkspaceContainedJson("Select a plugin settings JSON Schema", workspaceRoot);

    public string? OpenScenario(string workspaceRoot) => OpenWorkspaceContainedJson("Select a scenario from the workspace", workspaceRoot);

    public string? OpenTestReport(string? initialDirectory)
    {
        OpenFileDialog dialog = new() { Title = "Import a test report", Filter = "SimuKit JSON or JUnit XML reports (*.json;*.xml)|*.json;*.xml|JSON reports (*.json)|*.json|JUnit XML reports (*.xml)|*.xml", InitialDirectory = ExistingDirectory(initialDirectory), CheckFileExists = true, Multiselect = false };
        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }

    public string? SaveTestReport(string? initialDirectory, string format)
    {
        (string extension, string description) = format.ToLowerInvariant() switch
        {
            "html" => (".html", "HTML report"),
            "junit" => (".xml", "JUnit XML report"),
            _ => (".json", "SimuKit JSON report")
        };
        SaveFileDialog dialog = new() { Title = $"Export {description}", Filter = $"{description} (*{extension})|*{extension}", DefaultExt = extension, AddExtension = true, OverwritePrompt = true, InitialDirectory = ExistingDirectory(initialDirectory), FileName = $"simukit-report{extension}" };
        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }

    public string? SaveTraceExport(string? initialDirectory, string format)
    {
        (string extension, string description) = format.ToLowerInvariant() switch
        {
            "csv" => (".csv", "CSV trace export"),
            "text" => (".txt", "Plain text trace export"),
            _ => (".json", "JSON trace export")
        };
        SaveFileDialog dialog = new() { Title = $"Export {description}", Filter = $"{description} (*{extension})|*{extension}", DefaultExt = extension, AddExtension = true, OverwritePrompt = true, InitialDirectory = ExistingDirectory(initialDirectory), FileName = $"simukit-trace{extension}" };
        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }

    public bool ConfirmClearSimulatorTraceHistory() => MessageBox.Show(
        "Clear the retained trace history from the active in-memory simulator session? New records will continue to be collected. This does not clear the current display filter or delete persisted recording files.",
        "Clear simulator trace history", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes;

    public string? SelectPluginDirectory(string? initialDirectory)
    {
        OpenFolderDialog dialog = new() { Title = "Select a trusted plugin discovery directory", InitialDirectory = ExistingDirectory(initialDirectory), Multiselect = false };
        return dialog.ShowDialog() == true ? dialog.FolderName : null;
    }

    public bool ConfirmPluginTrust(string directory, IReadOnlyList<string> pluginIds)
    {
        string message = $"Load these trusted plugins into the Studio process?\n\n{string.Join("\n", pluginIds)}\n\nDirectory: {directory}\n\nPlugins are executable code and will run with this user's permissions. AssemblyLoadContext does not sandbox them. Only continue if you trust the source.";
        return MessageBox.Show(message, "Trust external plugins", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes;
    }

    public bool ConfirmSerialEndpointAccess(string portName) => MessageBox.Show(
        $"Studio will temporarily open {portName} and close it immediately. This can briefly take exclusive access from another application. Do not continue if another program owns this endpoint.",
        "Test serial endpoint", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes;

    public bool ConfirmDeleteOwnedVirtualPair(string clientPort, string simulatorPort) => MessageBox.Show(
        $"Release this Studio-owned pair and ask its provider to delete it?\n\n{clientPort} ↔ {simulatorPort}\n\nOnly the provider-owned lease is targeted.",
        "Delete owned virtual pair", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes;

    private static string? OpenWorkspaceContainedJson(string title, string workspaceRoot)
    {
        OpenFileDialog dialog = new() { Title = title, Filter = "JSON files (*.json)|*.json", InitialDirectory = ExistingDirectory(workspaceRoot), CheckFileExists = true, Multiselect = false };
        if (dialog.ShowDialog() != true) return null;
        string root = Path.GetFullPath(workspaceRoot);
        string selected = Path.GetFullPath(dialog.FileName);
        string relative = Path.GetRelativePath(root, selected);
        if (Path.IsPathRooted(relative) || relative == ".." || relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal))
        {
            MessageBox.Show("Selected JSON must be inside the active workspace folder.", "Workspace path restriction", MessageBoxButton.OK, MessageBoxImage.Information);
            return null;
        }
        return selected;
    }

    private static string ExistingDirectory(string? path) => path is not null && Directory.Exists(path) ? path : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
}
