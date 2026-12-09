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
