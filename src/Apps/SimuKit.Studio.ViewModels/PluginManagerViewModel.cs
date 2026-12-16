// -----------------------------------------------------------------------
//  <copyright file="PluginManagerViewModel.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Collections.ObjectModel;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SimuKit.Abstractions.Plugins;
using SimuKit.Studio.Core;

namespace SimuKit.Studio.ViewModels;

/// <summary>Lists registered extensions and exposes schema-driven settings plus explicit plugin trust.</summary>
public partial class PluginManagerViewModel : ObservableObject
{
    private readonly IStudioPluginManager _plugins;
    private readonly IStudioDialogs _dialogs;
    private readonly WorkspaceViewModel _workspace;
    private readonly IReadOnlyDictionary<Uri, JsonElement> _builtInSchemas;

    /// <summary>Creates a plugin manager over the host's current extension catalog.</summary>
    public PluginManagerViewModel(IStudioPluginManager plugins, IStudioDialogs dialogs, WorkspaceViewModel workspace,
        IReadOnlyDictionary<Uri, JsonElement> builtInSchemas)
    {
        _plugins = plugins;
        _dialogs = dialogs;
        _workspace = workspace;
        _builtInSchemas = builtInSchemas;
        RefreshCatalog();
    }

    /// <summary>Plugin descriptors visible to the current host.</summary>
    public ObservableCollection<PluginDescriptor> PluginDescriptors { get; } = [];
    /// <summary>Whether any plugin descriptors are currently registered.</summary>
    public bool HasPlugins => PluginDescriptors.Count > 0;
    /// <summary>Extension entries visible to the current host.</summary>
    public ObservableCollection<ExtensionDescriptor> Extensions { get; } = [];
    /// <summary>Whether any extension descriptors are currently registered.</summary>
    public bool HasExtensions => Extensions.Count > 0;
    /// <summary>Currently selected extension for its schema editor.</summary>
    [ObservableProperty]
    private ExtensionDescriptor? _selectedExtension;
    /// <summary>Whether the selected extension publishes a settings schema.</summary>
    public bool HasSelectedSettingsSchema => SelectedExtension?.SettingsSchema is not null;
    /// <summary>Generic schema-backed settings editor.</summary>
    public SettingsSchemaFormViewModel SettingsForm { get; } = new();
    /// <summary>Plugin trust and schema status.</summary>
    [ObservableProperty]
    private string _status = "Static extensions are trusted by the host; external code stays disabled until explicit approval.";
    /// <summary>Preferred start directory for explicit plugin trust selection.</summary>
    [ObservableProperty] private string _preferredPluginDirectory = string.Empty;

    /// <summary>Loads a schema from a registered descriptor or an explicitly selected workspace-contained schema file.</summary>
    [RelayCommand]
    private void LoadSettingsSchema()
    {
        if (SelectedExtension?.SettingsSchema is null) { Status = "The selected extension has no settings schema."; return; }
        if (_builtInSchemas.TryGetValue(SelectedExtension.SettingsSchema, out JsonElement builtIn))
        {
            SettingsForm.Load(builtIn.GetRawText());
            Status = $"Loaded schema for {SelectedExtension.Id}. The form is generated from JSON Schema properties.";
            return;
        }
        if (_workspace.Document is null) { Status = "Open a workspace before selecting an external schema file."; return; }
        string? path = _dialogs.OpenSchema(_workspace.Document.Root);
        if (path is null) return;
        try
        {
            string root = Path.GetFullPath(_workspace.Document.Root);
            string fullPath = Path.GetFullPath(path);
            string relative = Path.GetRelativePath(root, fullPath);
            if (Path.IsPathRooted(relative) || relative == ".." || relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal))
                throw new InvalidDataException("External settings schema must be stored inside the workspace root.");
            SettingsForm.Load(File.ReadAllText(fullPath));
            Status = $"Loaded the workspace-contained schema for {SelectedExtension.Id}.";
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or JsonException or UnauthorizedAccessException)
        {
            Status = exception.Message;
        }
    }

    /// <summary>Inspects manifests and asks for explicit same-process execution approval before loading trusted code.</summary>
    [RelayCommand]
    private async Task TrustPluginDirectoryAsync(CancellationToken cancellationToken)
    {
        if (_workspace.IsRunning) { Status = "Stop the active simulation before replacing its plugin catalog."; return; }
        string? directory;
        if (_dialogs is IStudioPluginTrustDialogs asyncDialogs)
            directory = await asyncDialogs.SelectPluginDirectoryAsync(
                string.IsNullOrWhiteSpace(PreferredPluginDirectory) ? _workspace.Document?.Root : PreferredPluginDirectory, cancellationToken).ConfigureAwait(true);
        else directory = _dialogs.SelectPluginDirectory(string.IsNullOrWhiteSpace(PreferredPluginDirectory) ? _workspace.Document?.Root : PreferredPluginDirectory);
        if (directory is null) return;
        try
        {
            IReadOnlyList<string> ids = _plugins.InspectDirectory(directory);
            if (ids.Count == 0) { Status = "No plugin manifests were found in this directory or its direct plugin folders."; return; }
            bool trusted = _dialogs is IStudioPluginTrustDialogs trustDialogs
                ? await trustDialogs.ConfirmPluginTrustAsync(directory, ids, cancellationToken).ConfigureAwait(true)
                : _dialogs.ConfirmPluginTrust(directory, ids);
            if (!trusted) { Status = "Plugin code was not loaded because trust was not approved."; return; }
            await _plugins.TrustAndLoadAsync(directory, ids, cancellationToken).ConfigureAwait(true);
            RefreshCatalog();
            Status = $"Loaded {ids.Count} explicitly trusted plugin(s). Restart any workspace using the new extensions.";
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException or InvalidOperationException)
        {
            Status = exception.Message;
        }
    }

    private void RefreshCatalog()
    {
        PluginDescriptors.Clear();
        foreach (PluginDescriptor plugin in _plugins.Plugins.OrderBy(item => item.Id, StringComparer.Ordinal)) PluginDescriptors.Add(plugin);
        Extensions.Clear();
        foreach (ExtensionDescriptor extension in _plugins.Extensions.OrderBy(item => item.Id, StringComparer.Ordinal)) Extensions.Add(extension);
        OnPropertyChanged(nameof(HasPlugins));
        OnPropertyChanged(nameof(HasExtensions));
    }

    partial void OnSelectedExtensionChanged(ExtensionDescriptor? value) => OnPropertyChanged(nameof(HasSelectedSettingsSchema));
}
