// -----------------------------------------------------------------------
//  <copyright file="ScenarioViewModel.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SimuKit.Studio.Core;

namespace SimuKit.Studio.ViewModels;

/// <summary>Loads workspace-contained scenario JSON and runs validated data-only steps against a ready session.</summary>
public partial class ScenarioViewModel(WorkspaceViewModel workspace, IStudioDialogs dialogs, IStudioSimulationController simulation) : ObservableObject
{
    /// <summary>Selected scenario path restricted to the workspace tree.</summary>
    [ObservableProperty]
    private string? _scenarioPath;
    /// <summary>Scenario JSON preview.</summary>
    [ObservableProperty]
    private string _scenarioJson = string.Empty;
    /// <summary>Scenario validation or run report.</summary>
    [ObservableProperty]
    private string _result = "Open a scenario from the active workspace.";

    /// <summary>Selects and schema-validates a scenario under the active workspace root.</summary>
    [RelayCommand]
    private async Task OpenAsync(CancellationToken cancellationToken)
    {
        if (workspace.Document is null) { Result = "Open a workspace first."; return; }
        string? path = dialogs.OpenScenario(workspace.Document.Root);
        if (path is null) return;
        try
        {
            string root = Path.GetFullPath(workspace.Document.Root);
            string fullPath = Path.GetFullPath(path);
            string relative = Path.GetRelativePath(root, fullPath);
            if (Path.IsPathRooted(relative) || relative == ".." || relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal))
                throw new InvalidDataException("Scenario files must remain inside the workspace root.");
            ScenarioPath = fullPath;
            ScenarioJson = await File.ReadAllTextAsync(fullPath, cancellationToken).ConfigureAwait(true);
            Result = "Scenario loaded as data. Validate or run it against the active session.";
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            Result = exception.Message;
        }
    }

    /// <summary>Runs the canonical scenario schema preflight without runtime side effects.</summary>
    [RelayCommand]
    private void Validate()
    {
        try
        {
            SimuKit.Scenarios.ScenarioLoadResult result = new SimuKit.Scenarios.ScenarioDocumentLoader().LoadJson(
                System.Text.Encoding.UTF8.GetBytes(ScenarioJson), ScenarioPath ?? "scenario.json");
            Result = result.IsValid ? $"Scenario '{result.Definition!.Id}' is valid." : string.Join(Environment.NewLine, result.Diagnostics.Select(item => $"{item.Code}: {item.Message}"));
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
        {
            Result = exception.Message;
        }
    }

    /// <summary>Runs scenario steps against the current runtime with cancellation.</summary>
    [RelayCommand]
    private async Task RunAsync(CancellationToken cancellationToken)
    {
        if (ScenarioPath is null || workspace.Document is null) { Result = "Open a workspace scenario before running."; return; }
        try
        {
            Result = await simulation.RunScenarioAsync(ScenarioPath, workspace.Document.Root, cancellationToken).ConfigureAwait(true);
            workspace.RecordScenarioReport(Result);
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or InvalidOperationException or ArgumentException or OperationCanceledException)
        {
            Result = exception.Message;
        }
    }
}
