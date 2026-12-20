using Avalonia;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Skia;
using Avalonia.Threading;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.VisualTree;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using SimuKit.Studio;
using SimuKit.Studio.Contracts;
using SimuKit.Studio.Extensions;
using SimuKit.Studio.Hosting;
using SimuKit.Studio.Core;
using SimuKit.Studio.ViewModels;
using SimuKit.UI.Avalonia.Controls;
using Xunit;
using System.Diagnostics;
using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Nodes;
using SimuKit.Abstractions.Plugins;

namespace SimuKit.Studio.Desktop.Tests;

/// <summary>Headless pixel rendering checks for the production Avalonia shell.</summary>
public sealed class AvaloniaDashboardRenderTests
{
    /// <summary>Loads the real demo workspace, renders the production window, and records a PNG artifact.</summary>
    [AvaloniaFact]
    public async Task ProductionDashboardRendersAtReferenceSizeAndCapturesPng()
    {
        using IHost host = StudioComposition.CreateHost();
        await host.StartAsync().ConfigureAwait(true);
        EnsureHeadlessPlatform();
        StudioShellViewModel shell = host.Services.GetRequiredService<StudioShellViewModel>();
        string workspace = Path.Combine(FindRepositoryRoot(), "profiles", "server-demo.json");
        PumpUntilComplete(shell.Workspace.LoadAsync(workspace));
        Assert.Single(shell.Workspace.DashboardSimulators);
        PumpUntilComplete(shell.Workspace.StartCommand.ExecuteAsync(null));
        Assert.True(shell.Workspace.IsRunning);
        shell.Workspace.HttpRequestMethod = "GET";
        shell.Workspace.HttpRequestPath = "/api/status";
        PumpUntilComplete(shell.Workspace.SendHttpRequestCommand.ExecuteAsync(null));
        Assert.Contains("Actual HTTP request completed", shell.Workspace.HttpRequestStatus, StringComparison.Ordinal);
        Assert.InRange(shell.Workspace.DashboardTrafficRows.Count, 1, 6);
        Assert.Equal(shell.Workspace.VisibleTraffic.TakeLast(6).Select(record => record.Sequence),
            shell.Workspace.DashboardTrafficRows.Select(record => record.Sequence));

        MainWindow window = new(shell) { Width = 1536, Height = 1024 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Button dashboardRowStop = window.GetVisualDescendants().OfType<Button>().Single(button => Equals(button.Content, "■ Stop"));
        Assert.Same(shell.Workspace.ToggleSimulatorCommand, dashboardRowStop.Command);
        Assert.Equal(shell.Workspace.DashboardSimulators.Single(), dashboardRowStop.CommandParameter);
        Button addSimulatorButton = window.GetVisualDescendants().OfType<Button>()
            .Single(button => button.Content?.ToString()?.Contains("Add Simulator", StringComparison.Ordinal) == true);
        Assert.NotNull(addSimulatorButton.Command);
        Expander savedFaultDefinitionsEditor = window.GetVisualDescendants().OfType<Expander>()
            .Single(expander => Equals(expander.Name, "DashboardSavedFaultDefinitionsExpander"));
        savedFaultDefinitionsEditor.IsExpanded = true;
        Dispatcher.UIThread.RunJobs();
        Button addFaultButton = window.GetVisualDescendants().OfType<Button>()
            .Single(button => Equals(button.Content, "＋ Add fault"));
        Assert.Same(shell.Workspace.AddFaultDefinitionCommand, addFaultButton.Command);
        savedFaultDefinitionsEditor.IsExpanded = false;
        Dispatcher.UIThread.RunJobs();
        Button injectFaultButton = window.GetVisualDescendants().OfType<Button>()
            .Single(button => Equals(button.Content, "Inject fault"));
        Assert.Same(shell.Workspace.ActivateRuntimeFaultCommand, injectFaultButton.Command);
        Assert.True(injectFaultButton.IsEnabled);
        Button clearFaultButton = window.GetVisualDescendants().OfType<Button>()
            .Single(button => Equals(button.Content, "Clear fault"));
        Assert.Same(shell.Workspace.ClearRuntimeFaultCommand, clearFaultButton.Command);
        Assert.False(clearFaultButton.IsEnabled);
        ComboBox faultStrategySelector = window.GetVisualDescendants().OfType<ComboBox>()
            .Single(combo => Equals(combo.Name, "DashboardFaultStrategySelector"));
        Assert.False(faultStrategySelector.IsEnabled);
        NumericUpDown faultDurationInput = window.GetVisualDescendants().OfType<NumericUpDown>()
            .Single(input => Equals(input.Name, "DashboardFaultDurationInput"));
        Assert.False(faultDurationInput.IsEnabled);
        StudioFaultDefinitionViewModel selectedFault = Assert.IsType<StudioFaultDefinitionViewModel>(shell.Workspace.SelectedDashboardFaultDefinition);
        Assert.Equal(selectedFault.StrategyId, faultStrategySelector.SelectedValue);
        Assert.Equal((decimal)selectedFault.DurationMs, faultDurationInput.Value);
        TextBlock simulatorStateText = window.GetVisualDescendants().OfType<TextBlock>()
            .Single(text => Equals(text.Name, "DashboardSimulatorStateText"));
        TextBlock simulatorActivityText = window.GetVisualDescendants().OfType<TextBlock>()
            .Single(text => Equals(text.Name, "DashboardSimulatorActivityText"));
        Assert.Equal(shell.Workspace.DashboardSimulatorStateLabel, simulatorStateText.Text);
        Assert.Equal(shell.Workspace.DashboardStateActivityLabel, simulatorActivityText.Text);
        Assert.Equal(1, window.GetVisualDescendants().OfType<Expander>().Count(expander => !Equals(expander.Name, "DashboardSavedFaultDefinitionsExpander")));
        ItemsControl dashboardTraffic = window.GetVisualDescendants().OfType<ItemsControl>()
            .Single(control => Equals(control.Name, "DashboardTrafficGrid"));
        Assert.Equal(shell.Workspace.DashboardTrafficRows.Count, dashboardTraffic.ItemCount);
        Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), text => Equals(text.Text, "Direction"));
        Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), text => Equals(text.Text, "Record summary · metadata only"));
        Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), text => text.Text?.Contains("bytes", StringComparison.Ordinal) == true);
        using global::Avalonia.Media.Imaging.WriteableBitmap frame = window.CaptureRenderedFrame() ??
            throw new InvalidOperationException("The headless window did not produce a rendered frame.");
        Assert.Equal(new PixelSize(1536, 1024), frame.PixelSize);

        string output = Path.Combine(FindRepositoryRoot(), "docs", "studio", "avalonia-migration", "screenshots", "dashboard-headless.png");
        Directory.CreateDirectory(Path.GetDirectoryName(output)!);
        frame.Save(output, global::Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
        string savedFaultProfile = shell.Workspace.ProfileJson;
        PumpUntilComplete(shell.Workspace.ActivateRuntimeFaultCommand.ExecuteAsync(selectedFault));
        Assert.True(shell.Workspace.SelectedSimulator!.Faults.Single(fault => fault.Id == selectedFault.Id).Enabled);
        Assert.Equal(savedFaultProfile, shell.Workspace.ProfileJson);
        Dispatcher.UIThread.RunJobs();
        Assert.True(clearFaultButton.IsEnabled);
        PumpUntilComplete(shell.Workspace.ClearRuntimeFaultCommand.ExecuteAsync(selectedFault));
        Assert.False(shell.Workspace.SelectedSimulator!.Faults.Single(fault => fault.Id == selectedFault.Id).Enabled);
        Assert.Equal(savedFaultProfile, shell.Workspace.ProfileJson);
        PumpUntilComplete(shell.Workspace.StopCommand.ExecuteAsync(null));
        Dispatcher.UIThread.RunJobs();
        Assert.True(faultStrategySelector.IsEnabled);
        Assert.True(faultDurationInput.IsEnabled);
        window.Close();
    }

    /// <summary>Loads an actual serial profile and captures the production Serial editor route.</summary>
    [AvaloniaFact]
    public async Task ProductionSerialEditorRendersForSerialProfile()
    {
        using IHost host = StudioComposition.CreateHost();
        await host.StartAsync().ConfigureAwait(true);
        EnsureHeadlessPlatform();
        StudioShellViewModel shell = host.Services.GetRequiredService<StudioShellViewModel>();
        string workspace = Path.Combine(FindRepositoryRoot(), "profiles", "simulator.json");
        PumpUntilComplete(shell.Workspace.LoadAsync(workspace));
        shell.Workspace.SelectedProfile = shell.Workspace.Profiles.FirstOrDefault(item => item.Reference == "cash-acceptor.json");
        Assert.True(shell.Workspace.IsSerialProfile);
        shell.SelectModuleCommand.Execute("serial");

        MainWindow window = new(shell,
            host.Services.GetRequiredService<StudioEditorCatalog>(),
            host.Services.GetRequiredService<AvaloniaStudioEditorPresenterCatalog>(),
            host.Services.GetRequiredService<SerialEditorDocumentSessionFactory>())
        { Width = 1536, Height = 1024 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        using global::Avalonia.Media.Imaging.WriteableBitmap frame = window.CaptureRenderedFrame() ??
            throw new InvalidOperationException("The headless Serial editor window did not produce a rendered frame.");
        Assert.Equal(new PixelSize(1536, 1024), frame.PixelSize);

        string output = Path.Combine(FindRepositoryRoot(), "docs", "studio", "avalonia-migration", "screenshots", "serial-editor-headless.png");
        Directory.CreateDirectory(Path.GetDirectoryName(output)!);
        frame.Save(output, global::Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
        window.Close();
    }

    /// <summary>Renders workspace profiles and verifies graphical selection and profile JSON persistence.</summary>
    [AvaloniaFact]
    public async Task ProductionProfilesRouteListsProfilesAndPersistsSelectedProfileEdits()
    {
        using IHost host = StudioComposition.CreateHost();
        await host.StartAsync().ConfigureAwait(true);
        EnsureHeadlessPlatform();
        StudioShellViewModel shell = host.Services.GetRequiredService<StudioShellViewModel>();
        string repository = FindRepositoryRoot();
        string sourceProfiles = Path.Combine(repository, "profiles");
        string temporaryDirectory = Path.Combine(Path.GetTempPath(), $"simukit-profiles-{Guid.NewGuid():N}");
        Directory.CreateDirectory(temporaryDirectory);
        try
        {
            foreach (string source in Directory.EnumerateFiles(sourceProfiles, "*", SearchOption.TopDirectoryOnly))
                File.Copy(source, Path.Combine(temporaryDirectory, Path.GetFileName(source)));

            string workspacePath = Path.Combine(temporaryDirectory, "simulator.json");
            PumpUntilComplete(shell.Workspace.LoadAsync(workspacePath));
            Assert.Equal("Workspace has not been validated.", shell.Workspace.ValidationStatus);
            shell.Workspace.SelectedProfile = shell.Workspace.Profiles.Single(profile => profile.Reference == "cash-acceptor.json");
            shell.SelectModuleCommand.Execute("workspace");
            Assert.True(shell.IsProfilesSelected);

            MainWindow window = new(shell) { Width = 1536, Height = 1024 };
            window.Show();
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), text => Equals(text.Text, "Profiles & Workspace"));
            Assert.Contains(window.GetVisualDescendants().OfType<TextBox>(), textBox => textBox.Name == "SelectedProfileNameEditor" && Equals(textBox.Text, "Generic Cash Acceptor"));
            ListBox profiles = window.GetVisualDescendants().OfType<ListBox>()
                .Single(list => ReferenceEquals(list.ItemsSource, shell.Workspace.Profiles));
            Assert.Equal(2, profiles.ItemCount);
            Assert.Same(shell.Workspace.SelectedProfile, profiles.SelectedItem);

            WorkspaceProfileDocument cashAcceptor = shell.Workspace.Profiles.Single(profile => profile.Reference == "cash-acceptor.json");
            Button editRow = window.GetVisualDescendants().OfType<Button>().Single(button => Equals(button.Content, "Edit") && Equals(button.CommandParameter, cashAcceptor));
            Button validateRow = window.GetVisualDescendants().OfType<Button>().Single(button => Equals(button.Content, "Validate") && Equals(button.CommandParameter, cashAcceptor));
            Assert.Same(shell.EditWorkspaceProfileCommand, editRow.Command);
            Assert.Same(shell.Workspace.ValidateProfileCommand, validateRow.Command);
            editRow.Command!.Execute(editRow.CommandParameter);
            Assert.True(shell.IsSerialEditorSelected);
            Assert.Equal("cash-acceptor.json", shell.Workspace.SelectedProfile?.Reference);
            shell.SelectModuleCommand.Execute("workspace");
            Dispatcher.UIThread.RunJobs();
            WorkspaceProfileDocument selectedCashAcceptor = shell.Workspace.Profiles.Single(profile => profile.Reference == "cash-acceptor.json");
            Button validateSelectedRow = window.GetVisualDescendants().OfType<Button>().Single(button => Equals(button.Content, "Validate") && Equals(button.CommandParameter, selectedCashAcceptor));
            Assert.Same(shell.Workspace.ValidateProfileCommand, validateSelectedRow.Command);
            PumpUntilComplete(shell.Workspace.ValidateProfileCommand.ExecuteAsync(selectedCashAcceptor));
            Assert.StartsWith("Validation passed", shell.Workspace.ValidationStatus, StringComparison.Ordinal);
            Assert.Equal("cash-acceptor.json", shell.Workspace.SelectedProfile?.Reference);
            Assert.Contains("cash-acceptor.json", shell.Workspace.Status, StringComparison.Ordinal);
            Dispatcher.UIThread.RunJobs();

            Button open = window.GetVisualDescendants().OfType<Button>().Single(button => Equals(button.Content, "Open workspace"));
            Button create = window.GetVisualDescendants().OfType<Button>().Single(button => Equals(button.Content, "New workspace"));
            Button saveWorkspace = window.GetVisualDescendants().OfType<Button>().Single(button => Equals(button.Content, "Save workspace"));
            Button save = window.GetVisualDescendants().OfType<Button>().Single(button => Equals(button.Content, "Save changes"));
            Button validate = window.GetVisualDescendants().OfType<Button>().Single(button => Equals(button.Content, "Validate all"));
            Assert.Same(shell.Workspace.OpenCommand, open.Command);
            Assert.Same(shell.Workspace.NewCommand, create.Command);
            Assert.Same(shell.Workspace.SaveCommand, saveWorkspace.Command);
            Assert.True(saveWorkspace.IsEnabled);
            Assert.Same(shell.Workspace.SaveCommand, save.Command);
            Assert.Same(shell.Workspace.ValidateCommand, validate.Command);
            Button editWorkspaceFile = window.GetVisualDescendants().OfType<Button>().Single(button =>
                Equals(button.Content, "Edit") && Equals(Avalonia.Automation.AutomationProperties.GetName(button), "Edit workspace file"));
            Button validateWorkspaceFile = window.GetVisualDescendants().OfType<Button>().Single(button =>
                Equals(button.Content, "Validate") && Equals(Avalonia.Automation.AutomationProperties.GetName(button), "Validate workspace file"));
            Assert.Same(shell.Workspace.EditWorkspaceJsonCommand, editWorkspaceFile.Command);
            Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), text => Equals(text.Text, Path.GetFileName(workspacePath)));
            Button formatJson = window.GetVisualDescendants().OfType<Button>().Single(button => Equals(button.Content, "Format JSON"));
            Assert.Same(shell.Workspace.FormatActiveJsonCommand, formatJson.Command);
            editWorkspaceFile.Command!.Execute(null);
            Assert.True(shell.Workspace.IsWorkspaceJsonEditorSelected);
            Assert.Equal(shell.Workspace.WorkspaceJson, shell.Workspace.ActiveJsonEditorText);
            Assert.Contains(Path.GetFileName(workspacePath), shell.Workspace.ActiveJsonFileName, StringComparison.Ordinal);
            formatJson.Command!.Execute(null);
            PumpUntilComplete(shell.Workspace.SaveCommand.ExecuteAsync(null));
            Assert.True(shell.Workspace.IsWorkspaceJsonEditorSelected);
            Assert.Equal(shell.Workspace.WorkspaceJson, shell.Workspace.ActiveJsonEditorText);
            shell.Workspace.SelectedProfile = shell.Workspace.Profiles.Single(profile => profile.Reference == "payment-terminal.json");
            Assert.False(shell.Workspace.IsWorkspaceJsonEditorSelected);
            shell.Workspace.SelectedProfile = shell.Workspace.Profiles.Single(profile => profile.Reference == "cash-acceptor.json");
            Assert.Same(shell.Workspace.ValidateCommand, validateWorkspaceFile.Command);
            Button addSimulator = window.GetVisualDescendants().OfType<Button>().Single(button => Equals(button.Content, "Add simulator"));
            Assert.Same(shell.Workspace.AddSimulatorCommand, addSimulator.Command);
            Assert.True(addSimulator.IsEnabled);

            using (global::Avalonia.Media.Imaging.WriteableBitmap frame = window.CaptureRenderedFrame() ??
                throw new InvalidOperationException("The production Profiles route did not produce a rendered frame."))
            {
                Assert.Equal(new PixelSize(1536, 1024), frame.PixelSize);
                string output = Path.Combine(repository, "docs", "studio", "avalonia-migration", "screenshots", "profiles-headless.png");
                Directory.CreateDirectory(Path.GetDirectoryName(output)!);
                frame.Save(output, global::Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
            }

            TextBox profileJsonEditor = window.GetVisualDescendants().OfType<TextBox>().Single(textBox => textBox.Name == "ProfileJsonEditor");
            JsonObject editedProfile = JsonNode.Parse(profileJsonEditor.Text ?? string.Empty)!.AsObject();
            editedProfile["name"] = "Modified in Profiles route";
            profileJsonEditor.Text = editedProfile.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
            Dispatcher.UIThread.RunJobs();
            Assert.Contains("out of date", shell.Workspace.ValidationStatus, StringComparison.Ordinal);
            Assert.Equal("Modified in Profiles route", shell.Workspace.SelectedProfileName);
            PumpUntilComplete(shell.Workspace.SaveCommand.ExecuteAsync(null));
            Assert.True(shell.Workspace.LastSaveSucceeded);
            using JsonDocument savedProfile = JsonDocument.Parse(File.ReadAllText(Path.Combine(temporaryDirectory, "cash-acceptor.json")));
            Assert.Equal("Modified in Profiles route", savedProfile.RootElement.GetProperty("name").GetString());
            TextBox metadataName = window.GetVisualDescendants().OfType<TextBox>().Single(textBox => textBox.Name == "SelectedProfileNameEditor");
            TextBox metadataDescription = window.GetVisualDescendants().OfType<TextBox>().Single(textBox => textBox.Name == "SelectedProfileDescriptionEditor");
            CheckBox metadataEnabled = window.GetVisualDescendants().OfType<CheckBox>().Single(checkBox => checkBox.Name == "SelectedProfileEnabledEditor");
            Assert.Equal("Simulator profile name", Avalonia.Automation.AutomationProperties.GetName(metadataName));
            Assert.Equal("Simulator profile description", Avalonia.Automation.AutomationProperties.GetName(metadataDescription));
            Assert.Equal("Simulator profile enabled", Avalonia.Automation.AutomationProperties.GetName(metadataEnabled));
            Assert.Equal("Modified in Profiles route", metadataName.Text);
            metadataDescription.Text = "Edited through graphical profile metadata.";
            metadataEnabled.IsChecked = false;
            Dispatcher.UIThread.RunJobs();
            using (JsonDocument graphicalDraft = JsonDocument.Parse(shell.Workspace.ProfileJson))
            {
                Assert.Equal("Edited through graphical profile metadata.", graphicalDraft.RootElement.GetProperty("description").GetString());
                Assert.False(graphicalDraft.RootElement.GetProperty("enabled").GetBoolean());
            }
            PumpUntilComplete(shell.Workspace.SaveCommand.ExecuteAsync(null));
            using JsonDocument savedGraphicalMetadata = JsonDocument.Parse(File.ReadAllText(Path.Combine(temporaryDirectory, "cash-acceptor.json")));
            Assert.Equal("Edited through graphical profile metadata.", savedGraphicalMetadata.RootElement.GetProperty("description").GetString());
            Assert.False(savedGraphicalMetadata.RootElement.GetProperty("enabled").GetBoolean());
            Button cloneProfile = window.GetVisualDescendants().OfType<Button>().Single(button => Equals(button.Content, "Clone selected profile"));
            Assert.Same(shell.Workspace.CloneSelectedProfileCommand, cloneProfile.Command);
            Assert.True(cloneProfile.IsEnabled);
            cloneProfile.Command!.Execute(null);
            WorkspaceProfileDocument clonedProfile = Assert.Single(shell.Workspace.Profiles, profile => profile.Reference == "cash-acceptor-copy.json");
            Assert.Same(clonedProfile, shell.Workspace.SelectedProfile);
            using (JsonDocument cloneJson = JsonDocument.Parse(clonedProfile.Json))
            {
                Assert.Equal("cash-acceptor-copy", cloneJson.RootElement.GetProperty("id").GetString());
                Assert.Equal("Modified in Profiles route copy", cloneJson.RootElement.GetProperty("name").GetString());
            }
            PumpUntilComplete(shell.Workspace.SaveCommand.ExecuteAsync(null));
            Assert.True(File.Exists(Path.Combine(temporaryDirectory, "cash-acceptor-copy.json")));
            Button removeClone = window.GetVisualDescendants().OfType<Button>().Single(button =>
                Equals(button.Content, "Remove") && Equals(button.CommandParameter, clonedProfile));
            Assert.Equal("Remove simulator from workspace", Avalonia.Automation.AutomationProperties.GetName(removeClone));
            Assert.Same(shell.Workspace.RemoveSimulatorFromWorkspaceCommand, removeClone.Command);
            removeClone.Command!.Execute(removeClone.CommandParameter);
            Assert.DoesNotContain(shell.Workspace.Profiles, profile => profile.Reference == "cash-acceptor-copy.json");
            Assert.Contains("profile file is retained", shell.Workspace.Status, StringComparison.Ordinal);
            PumpUntilComplete(shell.Workspace.SaveCommand.ExecuteAsync(null));
            WorkspaceDocument reloadedWorkspace = await new WorkspaceStore().LoadAsync(workspacePath).ConfigureAwait(true);
            Assert.DoesNotContain(reloadedWorkspace.Profiles, profile => profile.Reference == "cash-acceptor-copy.json");
            Assert.True(File.Exists(Path.Combine(temporaryDirectory, "cash-acceptor-copy.json")));
            shell.Workspace.SelectedProfile = null;
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("No profile selected", metadataName.Text);
            Assert.Empty(metadataDescription.Text);
            Assert.False(metadataName.IsEnabled);
            Assert.False(metadataDescription.IsEnabled);
            Assert.False(metadataEnabled.IsEnabled);
            window.Close();
        }
        finally
        {
            if (Directory.Exists(temporaryDirectory)) Directory.Delete(temporaryDirectory, recursive: true);
        }
    }

    /// <summary>Renders the production Simulator inventory and checks selection, runtime scope, and editor navigation.</summary>
    [AvaloniaFact]
    public async Task ProductionSimulatorsRouteShowsWorkspaceInventoryAndBoundCommands()
    {
        using IHost host = StudioComposition.CreateHost();
        await host.StartAsync().ConfigureAwait(true);
        EnsureHeadlessPlatform();
        StudioShellViewModel shell = host.Services.GetRequiredService<StudioShellViewModel>();
        string workspace = Path.Combine(FindRepositoryRoot(), "profiles", "simulator.json");
        PumpUntilComplete(shell.Workspace.LoadAsync(workspace));
        shell.SelectModuleCommand.Execute("simulator-editor");
        Assert.True(shell.IsSimulatorsSelected);
        Assert.Equal(2, shell.Workspace.DashboardSimulatorCount);
        Assert.Equal(1, shell.Workspace.DashboardSerialSimulatorCount);
        Assert.Equal(1, shell.Workspace.DashboardHttpSimulatorCount);

        MainWindow window = new(shell) { Width = 1536, Height = 1024 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), text => Equals(text.Text, "Simulators"));
        ListBox inventory = window.GetVisualDescendants().OfType<ListBox>()
            .Single(list => ReferenceEquals(list.ItemsSource, shell.Workspace.DashboardSimulators));
        Assert.Equal(2, inventory.ItemCount);
        Assert.Equal("cash-acceptor", shell.Workspace.SelectedDashboardSimulator?.Id);

        Assert.False(shell.Workspace.HasSelectedRuntimeSimulator);

        Button start = window.GetVisualDescendants().OfType<Button>().Single(button => Equals(button.Content, "▶ Start all enabled"));
        Button stop = window.GetVisualDescendants().OfType<Button>().Single(button => Equals(button.Content, "■ Stop all"));
        Button importProfile = window.GetVisualDescendants().OfType<Button>().Single(button => Equals(button.Content, "Import simulator profile"));
        Button reset = window.GetVisualDescendants().OfType<Button>().Single(button => Equals(button.Content, "Reset selected"));
        Assert.Same(shell.Workspace.StartCommand, start.Command);
        Assert.Same(shell.Workspace.StopCommand, stop.Command);
        Assert.Same(shell.Workspace.ImportSimulatorProfileCommand, importProfile.Command);
        Assert.True(importProfile.IsEnabled);
        Assert.Same(shell.Workspace.ResetSimulatorCommand, reset.Command);
        Assert.False(reset.IsEnabled);

        using (global::Avalonia.Media.Imaging.WriteableBitmap frame = window.CaptureRenderedFrame() ??
            throw new InvalidOperationException("The production Simulators route did not produce a rendered frame."))
        {
            Assert.Equal(new PixelSize(1536, 1024), frame.PixelSize);
            string output = Path.Combine(FindRepositoryRoot(), "docs", "studio", "avalonia-migration", "screenshots", "Simulators-headless.png");
            Directory.CreateDirectory(Path.GetDirectoryName(output)!);
            frame.Save(output, global::Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
        }
        string sourceProfiles = Path.Combine(FindRepositoryRoot(), "profiles");
        string temporaryWorkspaceRoot = Path.Combine(Path.GetTempPath(), "simukit-avalonia-Simulator-route", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temporaryWorkspaceRoot);
        File.Copy(Path.Combine(sourceProfiles, "simulator.json"), Path.Combine(temporaryWorkspaceRoot, "simulator.json"));
        File.Copy(Path.Combine(sourceProfiles, "cash-acceptor.json"), Path.Combine(temporaryWorkspaceRoot, "cash-acceptor.json"));
        File.Copy(Path.Combine(sourceProfiles, "payment-terminal.json"), Path.Combine(temporaryWorkspaceRoot, "payment-terminal.json"));
        PumpUntilComplete(shell.Workspace.LoadAsync(Path.Combine(temporaryWorkspaceRoot, "simulator.json")));
        inventory = window.GetVisualDescendants().OfType<ListBox>()
            .Single(list => ReferenceEquals(list.ItemsSource, shell.Workspace.DashboardSimulators));
        StudioDashboardSimulatorViewModel httpSimulator = shell.Workspace.DashboardSimulators.Single(Simulator => Simulator.Id == "payment-terminal");
        inventory.SelectedItem = httpSimulator;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("payment-terminal", shell.Workspace.SelectedDashboardSimulator?.Id);
        Assert.Equal("payment-terminal.json", shell.Workspace.SelectedProfile?.Reference);
        Button editRow = window.GetVisualDescendants().OfType<Button>().Single(button => Equals(button.Content, "Edit") && Equals(button.CommandParameter, httpSimulator));
        Button liveRow = window.GetVisualDescendants().OfType<Button>().Single(button => Equals(button.Content, "Live controls") && Equals(button.CommandParameter, httpSimulator));
        Button protocolDesigner = window.GetVisualDescendants().OfType<Button>().Single(button => Equals(button.Content, "Protocol designer"));
        Assert.Same(shell.EditSimulatorCommand, editRow.Command);
        Assert.Same(shell.OpenSimulatorLiveControlsCommand, liveRow.Command);
        Assert.Same(shell.SelectModuleCommand, protocolDesigner.Command);
        shell.EditSimulatorCommand.Execute(httpSimulator);
        Assert.True(shell.IsHttpEditorSelected);
        Assert.Equal("payment-terminal", shell.Workspace.SelectedDashboardSimulator?.Id);
        shell.SelectModuleCommand.Execute("simulator-editor");
        shell.OpenSimulatorLiveControlsCommand.Execute(httpSimulator);
        Assert.True(shell.IsLiveControlsSelected);
        Assert.Equal("payment-terminal", shell.Workspace.SelectedDashboardSimulator?.Id);
        shell.SelectModuleCommand.Execute("simulator-editor");
        Dispatcher.UIThread.RunJobs();
        StudioDashboardSimulatorViewModel currentHttpSimulator = shell.Workspace.DashboardSimulators.Single(Simulator => Simulator.Id == "payment-terminal");
        Button httpStart = window.GetVisualDescendants().OfType<Button>().Single(button => Equals(button.Content, "▶ Start") && Equals(button.CommandParameter, currentHttpSimulator));
        Assert.Same(shell.Workspace.ToggleSimulatorCommand, httpStart.Command);
        Assert.True(httpStart.IsEnabled);
        PumpUntilComplete(shell.Workspace.ToggleSimulatorCommand.ExecuteAsync(currentHttpSimulator));
        Assert.True(shell.Workspace.DashboardSimulators.Single(Simulator => Simulator.Id == "payment-terminal").IsRunning);
        Assert.False(shell.Workspace.DashboardSimulators.Single(Simulator => Simulator.Id == "cash-acceptor").IsRunning);
        Assert.StartsWith("http://127.0.0.1:", shell.Workspace.DashboardSimulators.Single(Simulator => Simulator.Id == "payment-terminal").Endpoint, StringComparison.Ordinal);
        Button httpStop = window.GetVisualDescendants().OfType<Button>().Single(button => Equals(button.Content, "■ Stop") && Equals(button.CommandParameter, shell.Workspace.DashboardSimulators.Single(Simulator => Simulator.Id == "payment-terminal")));
        PumpUntilComplete(shell.Workspace.ToggleSimulatorCommand.ExecuteAsync(httpStop.CommandParameter));
        Assert.False(shell.Workspace.DashboardSimulators.Single(Simulator => Simulator.Id == "payment-terminal").IsRunning);
        Assert.Equal(0, shell.Workspace.DashboardRunningSimulatorCount);
        shell.SelectModuleCommand.Execute("http");
        Assert.True(shell.IsHttpEditorSelected);
        window.Close();
        if (Directory.Exists(temporaryWorkspaceRoot)) Directory.Delete(temporaryWorkspaceRoot, recursive: true);
    }

    /// <summary>Renders the scenario designer and verifies graphical edits synchronize safely with canonical JSON.</summary>
    [AvaloniaFact]
    public async Task ProductionScenariosRouteEditsWorkflowAndCapturesPng()
    {
        using IHost host = StudioComposition.CreateHost();
        await host.StartAsync().ConfigureAwait(true);
        EnsureHeadlessPlatform();
        StudioShellViewModel shell = host.Services.GetRequiredService<StudioShellViewModel>();
        string repository = FindRepositoryRoot();
        PumpUntilComplete(shell.Workspace.LoadAsync(Path.Combine(repository, "profiles", "simulator.json")));
        string scenarioPath = Path.Combine(repository, "profiles", "scenarios", "cash-payment.json");
        PumpUntilComplete(shell.Scenario.LoadScenarioAsync(scenarioPath));
        JsonObject scenarioWithExtension = JsonNode.Parse(shell.Scenario.ScenarioJson)!.AsObject();
        scenarioWithExtension["steps"]![0]!["customMetadata"] = new JsonObject { ["tag"] = "preserve-me" };
        shell.Scenario.ScenarioJson = scenarioWithExtension.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
        Assert.Equal(4, shell.Scenario.Steps.Count);
        Assert.Equal("cash-payment-smoke", shell.Scenario.ScenarioId);
        Assert.False(shell.Scenario.RunCommand.CanExecute(null));
        Assert.False(shell.Scenario.HasRunHistory);
        Assert.Contains("No scenario run", shell.Scenario.RunHistorySummary, StringComparison.Ordinal);
        shell.SelectModuleCommand.Execute("scenarios");
        Assert.True(shell.IsScenariosSelected);

        MainWindow window = new(shell) { Width = 1536, Height = 1024 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), text => Equals(text.Text, "Scenario Designer"));
        Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), text => Equals(text.Text, "cash-payment-smoke"));
        ListBox workflow = window.GetVisualDescendants().OfType<ListBox>()
            .Single(list => ReferenceEquals(list.ItemsSource, shell.Scenario.Steps));
        Assert.Equal(4, workflow.ItemCount);
        Assert.True(shell.Scenario.SelectedStep!.Settings.Single(setting => setting.Name == "simulatorId").IsStringEditor);
        Assert.True(shell.Scenario.SelectedStep.Settings.Single(setting => setting.Name == "timeoutMs").IsIntegerEditor);
        foreach (string commandName in new[] { "Open", "New", "Save", "Validate", "Run scenario" })
            Assert.Contains(window.GetVisualDescendants().OfType<Button>(), button => Equals(button.Content, commandName) && button.Command is not null);

        using (global::Avalonia.Media.Imaging.WriteableBitmap frame = window.CaptureRenderedFrame() ??
            throw new InvalidOperationException("The production Scenarios route did not produce a rendered frame."))
        {
            Assert.Equal(new PixelSize(1536, 1024), frame.PixelSize);
            string output = Path.Combine(repository, "docs", "studio", "avalonia-migration", "screenshots", "scenarios-headless.png");
            Directory.CreateDirectory(Path.GetDirectoryName(output)!);
            frame.Save(output, global::Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
        }

        StudioScenarioStepViewModel originalStep = shell.Scenario.Steps[0];
        originalStep.Id = "await-cash-Simulator-edited";
        Assert.Contains("await-cash-Simulator-edited", shell.Scenario.ScenarioJson, StringComparison.Ordinal);
        Assert.Contains("preserve-me", shell.Scenario.ScenarioJson, StringComparison.Ordinal);
        string lastValidJson = shell.Scenario.ScenarioJson;
        originalStep.Settings.Single(setting => setting.Name == "timeoutMs").ValueJson = "{invalid";
        Assert.Equal(lastValidJson, shell.Scenario.ScenarioJson);
        Assert.Contains("was not synchronized", shell.Scenario.EditorStatus, StringComparison.Ordinal);
        originalStep.Settings.Single(setting => setting.Name == "timeoutMs").ValueJson = "9000";
        Assert.Contains("9000", shell.Scenario.ScenarioJson, StringComparison.Ordinal);
        shell.Scenario.SelectedStep = shell.Scenario.Steps[2];
        Dispatcher.UIThread.RunJobs();
        ComboBox assertionKind = window.GetVisualDescendants().OfType<ComboBox>()
            .Single(combo => combo.ItemsSource is IEnumerable<string> options && options.SequenceEqual(["state", "variable"]));
        Assert.Equal("variable", assertionKind.SelectedItem);
        shell.Scenario.ScenarioTimeoutMsText = "24000";
        Assert.Contains("\"timeoutMs\": 24000", shell.Scenario.ScenarioJson, StringComparison.Ordinal);
        string validSettingsJson = shell.Scenario.ScenarioJson;
        shell.Scenario.ScenarioStepBudgetText = "not-a-number";
        Assert.Equal(validSettingsJson, shell.Scenario.ScenarioJson);
        Assert.Contains("positive whole numbers", shell.Scenario.EditorStatus, StringComparison.Ordinal);
        Assert.True(shell.Scenario.HasUnsavedChanges);
        window.Close();
    }

    /// <summary>Runs a workspace-contained scenario through the production simulation controller and renders real step results.</summary>
    [AvaloniaFact]
    public async Task ProductionScenarioRunDisplaysActualStepHistory()
    {
        using IHost host = StudioComposition.CreateHost();
        await host.StartAsync().ConfigureAwait(true);
        EnsureHeadlessPlatform();
        StudioShellViewModel shell = host.Services.GetRequiredService<StudioShellViewModel>();
        string repository = FindRepositoryRoot();
        string workspace = Path.Combine(repository, "profiles", "server-demo.json");
        string workspaceRoot = Path.GetDirectoryName(workspace)!;
        string temporaryDirectory = Path.Combine(workspaceRoot, $".scenario-history-{Guid.NewGuid():N}");
        Directory.CreateDirectory(temporaryDirectory);
        string scenarioPath = Path.Combine(temporaryDirectory, "scenario-history.json");
        string schemaPath = Path.GetRelativePath(temporaryDirectory, Path.Combine(repository, "schemas", "scenario.schema.json"))
            .Replace(Path.DirectorySeparatorChar, '/');
        JsonObject loopChild = new()
        {
            ["id"] = "loop-delay",
            ["action"] = "delay",
            ["settings"] = new JsonObject { ["delayMs"] = 0 },
            ["customMetadata"] = new JsonObject { ["keep"] = true }
        };
        JsonObject nestedLoop = new()
        {
            ["id"] = "inner-loop",
            ["action"] = "loop",
            ["settings"] = new JsonObject
            {
                ["iterations"] = 1,
                ["steps"] = new JsonArray(new JsonObject { ["id"] = "inner-delay", ["action"] = "delay", ["settings"] = new JsonObject { ["delayMs"] = 0 } })
            }
        };
        try
        {
            await File.WriteAllTextAsync(scenarioPath, new JsonObject
            {
                ["$schema"] = schemaPath,
                ["schemaVersion"] = "1.0",
                ["id"] = "scenario-history-smoke",
                ["timeoutMs"] = 5_000,
                ["stepBudget"] = 50,
                ["variables"] = new JsonObject { ["count"] = 0 },
                ["steps"] = new JsonArray
                {
                    new JsonObject { ["id"] = "set-count", ["action"] = "variable.set", ["settings"] = new JsonObject { ["name"] = "count", ["value"] = 1 } },
                    new JsonObject { ["id"] = "repeat-turn", ["action"] = "loop", ["settings"] = new JsonObject { ["iterations"] = 2, ["steps"] = new JsonArray(loopChild, nestedLoop) } },
                    new JsonObject { ["id"] = "parallel-checks", ["action"] = "parallel", ["settings"] = new JsonObject
                    {
                        ["merge"] = "none",
                        ["branches"] = new JsonArray
                        {
                            new JsonArray(new JsonObject { ["id"] = "branch-a-wait", ["action"] = "delay", ["settings"] = new JsonObject { ["delayMs"] = 0 }, ["extension"] = "keep-a" }),
                            new JsonArray(new JsonObject { ["id"] = "branch-b-wait", ["action"] = "delay", ["settings"] = new JsonObject { ["delayMs"] = 0 } })
                        }
                    } },
                    new JsonObject { ["id"] = "check-count", ["action"] = "assert", ["settings"] = new JsonObject { ["kind"] = "variable", ["name"] = "count", ["expected"] = 1 } }
                }
            }.ToJsonString(new JsonSerializerOptions { WriteIndented = true })).ConfigureAwait(true);

            PumpUntilComplete(shell.Workspace.LoadAsync(workspace));
            await shell.Workspace.StartCommand.ExecuteAsync(null).ConfigureAwait(true);
            Assert.True(shell.Workspace.IsRunning);
            await shell.Scenario.LoadScenarioAsync(scenarioPath).ConfigureAwait(true);
            StudioScenarioStepViewModel loop = shell.Scenario.Steps[1];
            Assert.True(loop.IsLoop);
            Assert.Equal(2, loop.NestedSteps.Count);
            StudioScenarioStepViewModel editedLoopChild = loop.NestedSteps[0];
            StudioScenarioStepViewModel innerLoop = loop.NestedSteps[1];
            shell.Scenario.SelectedStep = loop;
            editedLoopChild.Id = "loop-delay-edited";
            editedLoopChild.Settings.Single(setting => setting.Name == "delayMs").ValueText = "0";
            shell.Scenario.AddNestedStepCommand.Execute(loop);
            Assert.Equal(3, loop.NestedSteps.Count);
            editedLoopChild.MoveDownCommand!.Execute(null);
            Assert.Equal("inner-loop", loop.NestedSteps[0].Id);
            editedLoopChild.MoveUpCommand!.Execute(null);
            Assert.Equal("loop-delay-edited", loop.NestedSteps[0].Id);
            innerLoop.AddNestedStepCommand!.Execute(null);
            Assert.Equal(2, innerLoop.NestedSteps.Count);
            StudioScenarioStepViewModel parallel = shell.Scenario.Steps[2];
            shell.Scenario.AddParallelBranchCommand.Execute(parallel);
            StudioScenarioBranchViewModel firstAddedParallelBranch = parallel.ParallelBranches[^1];
            firstAddedParallelBranch.AddStepCommand!.Execute(null);
            string topLevelParallelStepId = firstAddedParallelBranch.Steps[0].Id;
            StudioScenarioStepViewModel nestedParallel = loop.NestedSteps[2];
            nestedParallel.ActionId = "parallel";
            foreach (StudioScenarioSettingViewModel obsoleteSetting in nestedParallel.Settings.ToArray()) nestedParallel.Settings.Remove(obsoleteSetting);
            nestedParallel.AddParallelBranchCommand!.Execute(null);
            nestedParallel.ParallelBranches.Single().AddStepCommand!.Execute(null);
            string nestedParallelStepId = nestedParallel.ParallelBranches.Single().Steps[0].Id;
            Assert.NotEqual(topLevelParallelStepId, nestedParallelStepId);
            using (JsonDocument nestedDraft = JsonDocument.Parse(shell.Scenario.ScenarioJson))
            {
                JsonElement children = nestedDraft.RootElement.GetProperty("steps")[1].GetProperty("settings").GetProperty("steps");
                Assert.Equal(3, children.GetArrayLength());
                Assert.True(children[0].GetProperty("customMetadata").GetProperty("keep").GetBoolean());
                Assert.Equal("loop-delay-edited", children[0].GetProperty("id").GetString());
                Assert.Equal(2, children[1].GetProperty("settings").GetProperty("steps").GetArrayLength());
                Assert.Equal(nestedParallelStepId, children[2].GetProperty("settings").GetProperty("branches")[0][0].GetProperty("id").GetString());
            }
            Assert.True(parallel.IsParallel);
            Assert.Equal(3, parallel.ParallelBranches.Count);
            Assert.Equal("branch-a-wait", parallel.ParallelBranches[0].Steps[0].Id);
            shell.Scenario.SelectedStep = parallel;
            shell.Scenario.AddParallelBranchCommand.Execute(parallel);
            StudioScenarioBranchViewModel addedBranch = parallel.ParallelBranches[^1];
            addedBranch.AddStepCommand!.Execute(null);
            addedBranch.Steps[0].Id = "branch-c-wait";
            StudioScenarioStepViewModel branchLoop = addedBranch.Steps[0];
            branchLoop.ActionId = "loop";
            StudioScenarioSettingViewModel iterationsSetting = branchLoop.Settings.Single(setting => setting.Name == "delayMs");
            iterationsSetting.Name = "iterations";
            Assert.Equal("1", iterationsSetting.ValueText);
            branchLoop.AddNestedStepCommand!.Execute(null);
            string branchLoopChildId = branchLoop.NestedSteps.Single().Id;
            using (JsonDocument branchDraft = JsonDocument.Parse(shell.Scenario.ScenarioJson))
            {
                JsonElement branches = branchDraft.RootElement.GetProperty("steps")[2].GetProperty("settings").GetProperty("branches");
                Assert.Equal(4, branches.GetArrayLength());
                Assert.Equal("keep-a", branches[0][0].GetProperty("extension").GetString());
                Assert.Equal(topLevelParallelStepId, branches[2][0].GetProperty("id").GetString());
                Assert.Equal("branch-c-wait", branches[3][0].GetProperty("id").GetString());
                Assert.Equal(branchLoopChildId, branches[3][0].GetProperty("settings").GetProperty("steps")[0].GetProperty("id").GetString());
            }
            shell.Scenario.SelectedStep = loop;
            await shell.Scenario.SaveCommand.ExecuteAsync(null).ConfigureAwait(true);
            Assert.True(shell.Scenario.CanRunScenario);
            await shell.Scenario.RunCommand.ExecuteAsync(null).ConfigureAwait(true);

            Assert.True(shell.Scenario.LastRunLabel == "Passed", shell.Scenario.Result + Environment.NewLine + shell.Scenario.LastRunDetail + Environment.NewLine + string.Join(Environment.NewLine, shell.Scenario.RunHistory.Select(row => $"{row.Path} {row.Status} {row.FailureCode}")));
            Assert.Contains("ended with status Passed", shell.Scenario.Result, StringComparison.Ordinal);
            Assert.False(shell.Scenario.Result.StartsWith("{", StringComparison.Ordinal));
            Assert.True(shell.Scenario.RunHistory.Count >= 5);
            Assert.All(shell.Scenario.RunHistory, row => Assert.Equal("Succeeded", row.Status));
            Assert.Contains(shell.Scenario.RunHistory, row => row.StepId == "loop-delay-edited");
            Assert.Contains(shell.Scenario.RunHistory, row => row.StepId == "branch-c-wait");
            Assert.Contains(shell.Scenario.RunHistory, row => row.StepId == branchLoopChildId);
            Assert.Contains(shell.Scenario.RunHistory, row => row.StepId == nestedParallelStepId);
            Assert.Contains(shell.Scenario.RunHistory, row => row.StepId == "check-count");
            Assert.Contains($"{shell.Scenario.RunHistory.Count} actual step result(s)", shell.Scenario.RunHistorySummary, StringComparison.Ordinal);
            Assert.Contains($"{shell.Scenario.RunHistory.Count} step result(s)", shell.Scenario.LastRunDetail, StringComparison.Ordinal);

            shell.SelectModuleCommand.Execute("scenarios");
            MainWindow window = new(shell) { Width = 1536, Height = 1024 };
            window.Show();
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            ListBox history = window.GetVisualDescendants().OfType<ListBox>()
                .Single(list => ReferenceEquals(list.ItemsSource, shell.Scenario.RunHistory));
            Assert.Equal(shell.Scenario.RunHistory.Count, history.ItemCount);
            Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), text => text.Text == shell.Scenario.RunHistorySummary);
            Expander loopBodyEditor = Assert.Single(window.GetVisualDescendants().OfType<Expander>(),
                expander => Equals(expander.Header, "Loop body (child actions)"));
            Assert.False(loopBodyEditor.IsExpanded);
            using global::Avalonia.Media.Imaging.WriteableBitmap frame = window.CaptureRenderedFrame() ??
                throw new InvalidOperationException("The production scenario run history did not produce a rendered frame.");
            string output = Path.Combine(repository, "docs", "studio", "avalonia-migration", "screenshots", "scenarios-run-history-headless.png");
            frame.Save(output, global::Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);

            loopBodyEditor.IsExpanded = true;
            Dispatcher.UIThread.RunJobs();
            Assert.Contains(window.GetVisualDescendants().OfType<Button>(), button => Equals(button.Content, "+ Add delay step") &&
                ReferenceEquals(button.Command, shell.Scenario.AddNestedStepCommand));
            Expander[] nestedParallelEditors = window.GetVisualDescendants().OfType<Expander>()
                .Where(expander => Equals(expander.Header, "Nested parallel branches (additional level)")).ToArray();
            Assert.NotEmpty(nestedParallelEditors);
            Assert.All(nestedParallelEditors, editor => Assert.False(editor.IsExpanded));
            Expander[] nestedLoopEditors = window.GetVisualDescendants().OfType<Expander>()
                .Where(expander => Equals(expander.Header, "Nested loop body (additional level)")).ToArray();
            Assert.NotEmpty(nestedLoopEditors);
            Assert.All(nestedLoopEditors, editor => Assert.False(editor.IsExpanded));
            foreach (Expander editor in nestedLoopEditors) editor.IsExpanded = true;
            foreach (Expander editor in nestedParallelEditors) editor.IsExpanded = true;
            Dispatcher.UIThread.RunJobs();
            Assert.Contains(window.GetVisualDescendants().OfType<Button>(), button => Equals(button.Content, "+ Add delay") &&
                ReferenceEquals(button.Command, innerLoop.AddNestedStepCommand));
            Assert.Contains(window.GetVisualDescendants().OfType<Button>(), button => Equals(button.Content, "+ Add branch") &&
                ReferenceEquals(button.Command, nestedParallel.AddParallelBranchCommand));

            shell.Scenario.SelectedStep = parallel;
            Dispatcher.UIThread.RunJobs();
            Expander parallelBranchesEditor = Assert.Single(window.GetVisualDescendants().OfType<Expander>(),
                expander => Equals(expander.Header, "Parallel branches (concurrent actions)"));
            Assert.False(parallelBranchesEditor.IsExpanded);
            parallelBranchesEditor.IsExpanded = true;
            Dispatcher.UIThread.RunJobs();
            Assert.Contains(window.GetVisualDescendants().OfType<Button>(), button => Equals(button.Content, "+ Add branch") &&
                ReferenceEquals(button.Command, shell.Scenario.AddParallelBranchCommand));
            StudioScenarioStepViewModel editableBranchStep = firstAddedParallelBranch.Steps[0];
            StudioScenarioStepViewModel selectedTopLevelRow = shell.Scenario.SelectedWorkflowStep!;
            Assert.Contains(window.GetVisualDescendants().OfType<Button>(), button => Equals(button.Content, "Edit") &&
                ReferenceEquals(button.Command, editableBranchStep.SelectCommand));
            editableBranchStep.SelectCommand!.Execute(null);
            Assert.Same(editableBranchStep, shell.Scenario.SelectedStep);
            Assert.Same(selectedTopLevelRow, shell.Scenario.SelectedWorkflowStep);
            window.Close();

            JsonObject deepestLoop = new()
            {
                ["id"] = "depth-16",
                ["action"] = "loop",
                ["settings"] = new JsonObject { ["iterations"] = 1, ["steps"] = new JsonArray() }
            };
            for (int depth = 15; depth >= 0; depth--)
                deepestLoop = new JsonObject
                {
                    ["id"] = $"depth-{depth}",
                    ["action"] = "loop",
                    ["settings"] = new JsonObject { ["iterations"] = 1, ["steps"] = new JsonArray(deepestLoop) }
                };
            string depthLimitedScenarioPath = Path.Combine(temporaryDirectory, "depth-limit.json");
            JsonObject depthLimitedScenario = new()
            {
                ["schemaVersion"] = "1.0", ["id"] = "depth-limit", ["timeoutMs"] = 1000, ["stepBudget"] = 100,
                ["steps"] = new JsonArray(deepestLoop)
            };
            await File.WriteAllTextAsync(depthLimitedScenarioPath, depthLimitedScenario.ToJsonString()).ConfigureAwait(true);
            await shell.Scenario.LoadScenarioAsync(depthLimitedScenarioPath).ConfigureAwait(true);
            StudioScenarioStepViewModel depthLimitedParent = shell.Scenario.Steps.Single();
            for (int depth = 0; depth < 15; depth++) depthLimitedParent = depthLimitedParent.NestedSteps.Single();
            Assert.True(depthLimitedParent.AddNestedStepCommand!.CanExecute(null));
            StudioScenarioStepViewModel depthLimitedLoop = depthLimitedParent.NestedSteps.Single();
            Assert.False(depthLimitedLoop.AddNestedStepCommand!.CanExecute(null));
        }
        finally
        {
            try
            {
                if (shell.Workspace.IsRunning) await shell.Workspace.StopCommand.ExecuteAsync(null).ConfigureAwait(true);
            }
            finally
            {
                if (Directory.Exists(temporaryDirectory)) Directory.Delete(temporaryDirectory, recursive: true);
            }
        }
    }

    /// <summary>Imports inert report data, inspects result details, exports JUnit, and captures Test Sessions.</summary>
    [AvaloniaFact]
    public async Task ProductionTestSessionsRouteImportsAndExportsReportData()
    {
        using IHost host = StudioComposition.CreateHost();
        await host.StartAsync().ConfigureAwait(true);
        EnsureHeadlessPlatform();
        StudioShellViewModel shell = host.Services.GetRequiredService<StudioShellViewModel>();
        string repository = FindRepositoryRoot();
        string temporaryDirectory = Path.Combine(Path.GetTempPath(), $"simukit-avalonia-reports-{Guid.NewGuid():N}");
        Directory.CreateDirectory(temporaryDirectory);
        string importPath = Path.Combine(temporaryDirectory, "imported-report.json");
        string exportPath = Path.Combine(temporaryDirectory, "exported-report.xml");
        const string reportJson = """
            {"schemaVersion":"1.0","reportId":"external-fixture-01","source":"imported-simukit-json","createdAt":"2026-12-13T10:00:00Z","outcome":"Failed","originalSource":"fixture","sessionId":null,"devices":[{"id":"cash-acceptor","name":"Cash Acceptor","transport":"Serial"}],"cases":[{"name":"cash assertion","status":"Failed","durationMilliseconds":125,"failureCode":"ASSERT_MISMATCH","failureMessage":"Expected 50, received 40","expected":"50","actual":"40"},{"name":"health check","status":"Passed","durationMilliseconds":20,"failureCode":null,"failureMessage":null,"expected":null,"actual":null}],"traceCounts":{"transport.message":3},"droppedTraceRecords":0,"traceStartSequence":1,"traceEndSequence":3,"failureCode":"ASSERT_MISMATCH"}
            """;
        File.WriteAllText(importPath, reportJson);
        try
        {
            PumpUntilComplete(shell.Workspace.ImportTestReportFileAsync(importPath));
            Assert.Equal("imported-simukit-json", shell.Workspace.SelectedTestReport?.Source);
            Assert.Equal("1 / 2", shell.Workspace.ReportPassSummary);
            Assert.Equal("0.15 s", shell.Workspace.ReportDurationSummary);
            Assert.Equal("3", shell.Workspace.ReportMessageSummary);
            Assert.True(shell.Workspace.ReportHasFailures);
            Assert.Equal("Expected 50, received 40", shell.Workspace.SelectedReportCase?.FailureMessage);
            Assert.Contains("No tests were executed", shell.Workspace.Status, StringComparison.Ordinal);
            shell.SelectModuleCommand.Execute("reports");
            Assert.True(shell.IsReportsSelected);

            MainWindow window = new(shell) { Width = 1536, Height = 1024 };
            window.Show();
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), text => Equals(text.Text, "Test Sessions"));
            Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), text => Equals(text.Text, "cash assertion"));
            ListBox cases = window.GetVisualDescendants().OfType<ListBox>()
                .Single(list => list.ItemCount == 2);
            Assert.Equal(2, cases.ItemCount);
            Assert.Contains(window.GetVisualDescendants().OfType<Button>(), button => Equals(button.Content, "Import report") && ReferenceEquals(button.Command, shell.Workspace.ImportTestReportCommand));
            Assert.Contains(window.GetVisualDescendants().OfType<Button>(), button => Equals(button.Content, "Export report") && ReferenceEquals(button.Command, shell.Workspace.ExportTestReportCommand));

            using (global::Avalonia.Media.Imaging.WriteableBitmap frame = window.CaptureRenderedFrame() ??
                throw new InvalidOperationException("The production Test Sessions route did not produce a rendered frame."))
            {
                Assert.Equal(new PixelSize(1536, 1024), frame.PixelSize);
                string output = Path.Combine(repository, "docs", "studio", "avalonia-migration", "screenshots", "test-sessions-headless.png");
                Directory.CreateDirectory(Path.GetDirectoryName(output)!);
                frame.Save(output, global::Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
            }

            shell.Workspace.ReportExportFormat = "JUnit XML";
            PumpUntilComplete(shell.Workspace.ExportTestReportFileAsync(exportPath, "junit"));
            Assert.Contains("Exported imported-simukit-json report as JUNIT", shell.Workspace.Status, StringComparison.Ordinal);
            string exported = File.ReadAllText(exportPath);
            Assert.Contains("tests=\"2\"", exported, StringComparison.Ordinal);
            Assert.Contains("failures=\"1\"", exported, StringComparison.Ordinal);
            Assert.Contains("cash assertion", exported, StringComparison.Ordinal);
            window.Close();
        }
        finally
        {
            if (Directory.Exists(temporaryDirectory)) Directory.Delete(temporaryDirectory, recursive: true);
        }
    }

    /// <summary>Exercises production live trace filtering, metadata export and display-only clearing.</summary>
    [AvaloniaFact]
    public async Task ProductionLogsTracesRouteFiltersExportsAndClearsDisplayOnly()
    {
        using IHost host = StudioComposition.CreateHost();
        await host.StartAsync().ConfigureAwait(true);
        EnsureHeadlessPlatform();
        StudioShellViewModel shell = host.Services.GetRequiredService<StudioShellViewModel>();
        string repository = FindRepositoryRoot();
        string workspace = Path.Combine(repository, "profiles", "server-demo.json");
        PumpUntilComplete(shell.Workspace.LoadAsync(workspace));
        PumpUntilComplete(shell.Workspace.StartCommand.ExecuteAsync(null));
        Assert.True(shell.Workspace.IsRunning);
        shell.Workspace.HttpRequestMethod = "GET";
        shell.Workspace.HttpRequestPath = "/api/status";
        PumpUntilComplete(shell.Workspace.SendHttpRequestCommand.ExecuteAsync(null));
        Assert.Contains("Actual HTTP request completed", shell.Workspace.HttpRequestStatus, StringComparison.Ordinal);
        Assert.NotEmpty(shell.Workspace.VisibleTraffic);
        shell.SelectModuleCommand.Execute("traffic");
        Assert.True(shell.IsTrafficSelected);

        MainWindow window = new(shell) { Width = 1536, Height = 1024 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), text => Equals(text.Text, "Logs & Traces"));
        ListBox trace = window.GetVisualDescendants().OfType<ListBox>().Single(list => list.Name == "TraceList");
        Assert.Equal(shell.Workspace.VisibleTrafficCount, trace.ItemCount);
        Assert.Contains(shell.Workspace.TrafficSimulatorOptions, option => option != "All Simulators");
        Assert.Contains(shell.Workspace.TrafficMessageTypeOptions, option => option != "All types");
        Assert.Contains(window.GetVisualDescendants().OfType<Button>(), button => Equals(button.Content, "Export trace") && ReferenceEquals(button.Command, shell.Workspace.ExportTrafficCommand));
        Assert.Contains(window.GetVisualDescendants().OfType<Button>(), button => Equals(button.Content, "Clear display") && ReferenceEquals(button.Command, shell.Workspace.ClearDisplayedTrafficCommand));
        Assert.Contains(window.GetVisualDescendants().OfType<Button>(), button => Equals(button.Content, "Clear simulator history…") && ReferenceEquals(button.Command, shell.Workspace.ClearSimulatorTraceHistoryCommand));
        shell.Workspace.SelectedTrafficRecord = shell.Workspace.VisibleTraffic.Last();
        Dispatcher.UIThread.RunJobs();

        using (global::Avalonia.Media.Imaging.WriteableBitmap frame = window.CaptureRenderedFrame() ??
            throw new InvalidOperationException("The production Logs & Traces route did not produce a rendered frame."))
        {
            Assert.Equal(new PixelSize(1536, 1024), frame.PixelSize);
            string output = Path.Combine(repository, "docs", "studio", "avalonia-migration", "screenshots", "logs-traces-headless.png");
            Directory.CreateDirectory(Path.GetDirectoryName(output)!);
            frame.Save(output, global::Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
        }

        int allRecords = shell.Workspace.VisibleTrafficCount;
        shell.Workspace.SelectedTrafficSimulator = shell.Workspace.TrafficSimulatorOptions.First(option => option != "All Simulators");
        Assert.InRange(shell.Workspace.VisibleTrafficCount, 1, allRecords);
        string selectedType = shell.Workspace.VisibleTraffic[0].Kind;
        shell.Workspace.SelectedTrafficMessageType = selectedType;
        Assert.All(shell.Workspace.VisibleTraffic, record => Assert.Equal(selectedType, record.Kind));
        shell.Workspace.TrafficFilter = shell.Workspace.VisibleTraffic[0].Sequence.ToString(System.Globalization.CultureInfo.InvariantCulture);
        Assert.Single(shell.Workspace.VisibleTraffic);

        string temporaryDirectory = Path.Combine(Path.GetTempPath(), $"simukit-avalonia-traces-{Guid.NewGuid():N}");
        Directory.CreateDirectory(temporaryDirectory);
        try
        {
            string exportPath = Path.Combine(temporaryDirectory, "filtered.csv");
            PumpUntilComplete(shell.Workspace.ExportTrafficFileAsync(exportPath, "csv"));
            string csv = File.ReadAllText(exportPath);
            Assert.Contains("SessionId,Sequence,Timestamp", csv, StringComparison.Ordinal);
            Assert.Contains("metadata only", shell.Workspace.Status, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(shell.Workspace.HttpResponseBody, csv, StringComparison.Ordinal);

            int retainedSimulatorRecords = shell.Workspace.Session!.Trace.Length;
            shell.Workspace.ClearDisplayedTrafficCommand.Execute(null);
            Assert.Empty(shell.Workspace.VisibleTraffic);
            Assert.Equal(retainedSimulatorRecords, shell.Workspace.Session.Trace.Length);
            Assert.Contains("were not changed", shell.Workspace.Status, StringComparison.Ordinal);
        }
        finally
        {
            if (Directory.Exists(temporaryDirectory)) Directory.Delete(temporaryDirectory, recursive: true);
            window.Close();
            PumpUntilComplete(shell.Workspace.StopCommand.ExecuteAsync(null));
        }
    }

    /// <summary>Verifies saved fault editing stays separate from live session activation and clearing.</summary>
    [AvaloniaFact]
    public async Task ProductionFaultInjectionRouteActivatesAndClearsRuntimeWithoutChangingProfileDefinition()
    {
        using IHost host = StudioComposition.CreateHost();
        await host.StartAsync().ConfigureAwait(true);
        EnsureHeadlessPlatform();
        StudioShellViewModel shell = host.Services.GetRequiredService<StudioShellViewModel>();
        string repository = FindRepositoryRoot();
        PumpUntilComplete(shell.Workspace.LoadAsync(Path.Combine(repository, "profiles", "server-demo.json")));
        shell.Workspace.SelectedProfile = shell.Workspace.Profiles.Single(profile => profile.Reference == "payment-terminal.json");
        StudioFaultDefinitionViewModel fault = shell.Workspace.FaultDefinitions.Single(item => item.Id == "slow-payment");
        Assert.False(fault.Enabled);
        Assert.Contains(shell.Workspace.AvailableFaultStrategies, strategy => strategy.Id == fault.StrategyId);
        PumpUntilComplete(shell.Workspace.StartCommand.ExecuteAsync(null));
        Assert.True(shell.Workspace.IsRunning);
        shell.SelectModuleCommand.Execute("faults");
        Assert.True(shell.IsFaultsSelected);

        MainWindow window = new(shell) { Width = 1536, Height = 1024 };
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), text => Equals(text.Text, "Fault Injection"));
            Assert.Contains(window.GetVisualDescendants().OfType<Button>(), button => Equals(button.Content, "＋ Add fault") && ReferenceEquals(button.Command, shell.Workspace.AddFaultDefinitionCommand));

            PumpUntilComplete(shell.Workspace.ActivateRuntimeFaultCommand.ExecuteAsync(fault));
            Assert.True(shell.Workspace.SelectedSimulator!.Faults.Single(item => item.Id == fault.Id).Enabled,
                $"{shell.Workspace.Status} Simulator={shell.Workspace.SelectedSimulator.Id}; selected={string.Join(',', shell.Workspace.SelectedSimulator.Faults.Select(item => $"{item.Id}:{item.Enabled}"))}; session={string.Join(',', shell.Workspace.Session!.Simulators.Single().Faults.Select(item => $"{item.Id}:{item.Enabled}"))}");
            Assert.False(JsonNode.Parse(shell.Workspace.SelectedProfile!.Json)!["faults"]!.AsArray()
                .Single(item => item!["id"]!.GetValue<string>() == fault.Id)!["enabled"]!.GetValue<bool>());
            Assert.Equal(1, shell.Workspace.ActiveRuntimeFaultCount);

            using (global::Avalonia.Media.Imaging.WriteableBitmap frame = window.CaptureRenderedFrame() ??
                throw new InvalidOperationException("The production Fault Injection route did not produce a rendered frame."))
            {
                Assert.Equal(new PixelSize(1536, 1024), frame.PixelSize);
                string output = Path.Combine(repository, "docs", "studio", "avalonia-migration", "screenshots", "fault-injection-headless.png");
                Directory.CreateDirectory(Path.GetDirectoryName(output)!);
                frame.Save(output, global::Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
            }

            PumpUntilComplete(shell.Workspace.ClearRuntimeFaultCommand.ExecuteAsync(fault));
            Assert.False(shell.Workspace.SelectedSimulator!.Faults.Single(item => item.Id == fault.Id).Enabled);
            Assert.False(JsonNode.Parse(shell.Workspace.SelectedProfile!.Json)!["faults"]!.AsArray()
                .Single(item => item!["id"]!.GetValue<string>() == fault.Id)!["enabled"]!.GetValue<bool>());
            Assert.Contains("saved profile definition was retained", shell.Workspace.Status, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            window.Close();
            PumpUntilComplete(shell.Workspace.StopCommand.ExecuteAsync(null));
        }
    }

    /// <summary>Renders the real extension catalog and verifies its commands use the production plugin manager.</summary>
    [AvaloniaFact]
    public async Task ProductionPluginManagerRouteListsRegisteredExtensionsAndCapturesPng()
    {
        using IHost host = StudioComposition.CreateHost();
        await host.StartAsync().ConfigureAwait(true);
        EnsureHeadlessPlatform();
        StudioShellViewModel shell = host.Services.GetRequiredService<StudioShellViewModel>();
        Assert.NotEmpty(shell.PluginManager.PluginDescriptors);
        Assert.NotEmpty(shell.PluginManager.Extensions);
        shell.PluginManager.SelectedExtension = shell.PluginManager.Extensions.Single(extension => extension.Id == "virtualport.serialloom");
        shell.PluginManager.LoadSettingsSchemaCommand.Execute(null);
        Assert.Equal(2, shell.PluginManager.SettingsForm.Fields.Count);
        shell.SelectModuleCommand.Execute("plugins");
        Assert.True(shell.IsPluginsSelected);

        MainWindow window = new(shell) { Width = 1536, Height = 1024 };
        window.Show();
        try
        {
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), text => Equals(text.Text, "Plugin Manager"));
            Assert.Contains(window.GetVisualDescendants().OfType<Button>(), button => Equals(button.Content, "Trust plugin directory…") && ReferenceEquals(button.Command, shell.PluginManager.TrustPluginDirectoryCommand));
            Assert.Contains(window.GetVisualDescendants().OfType<Button>(), button => Equals(button.Content, "Load settings schema") && ReferenceEquals(button.Command, shell.PluginManager.LoadSettingsSchemaCommand));
            string fullPluginId = shell.PluginManager.PluginDescriptors.OrderByDescending(plugin => plugin.Id.Length).First().Id;
            Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), text => Equals(text.Text, fullPluginId) &&
                Equals(ToolTip.GetTip(text), fullPluginId) &&
                Equals(global::Avalonia.Automation.AutomationProperties.GetName(text), fullPluginId));
            using global::Avalonia.Media.Imaging.WriteableBitmap frame = window.CaptureRenderedFrame() ??
                throw new InvalidOperationException("The production Plugin Manager route did not produce a rendered frame.");
            Assert.Equal(new PixelSize(1536, 1024), frame.PixelSize);
            string output = Path.Combine(FindRepositoryRoot(), "docs", "studio", "avalonia-migration", "screenshots", "plugins-headless.png");
            Directory.CreateDirectory(Path.GetDirectoryName(output)!);
            frame.Save(output, global::Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
        }
        finally { window.Close(); }
    }

    /// <summary>Renders nested array schema controls and verifies their commands update the form JSON.</summary>
    [AvaloniaFact]
    public async Task PluginSettingsSchemaFormRendersNestedArrayControls()
    {
        using IHost host = StudioComposition.CreateHost();
        await host.StartAsync().ConfigureAwait(true);
        EnsureHeadlessPlatform();
        StudioShellViewModel shell = host.Services.GetRequiredService<StudioShellViewModel>();
        shell.PluginManager.SettingsForm.Load(
            """{"type":"object","properties":{"matrix":{"type":"array","items":{"type":"array","items":{"type":"integer","minimum":0,"maximum":9}}},"endpoints":{"type":"array","items":{"type":"object","required":["host"],"properties":{"host":{"type":"string"},"port":{"type":"integer","minimum":1,"maximum":65535},"tls":{"type":"object","x-secret":true,"properties":{"enabled":{"type":"boolean"}}}}}},"callbackAllowlist":{"type":"object","propertyNames":{"pattern":"^[a-zA-Z0-9][a-zA-Z0-9._-]*$"},"additionalProperties":{"type":"string","format":"uri"}}}}""",
            "{}");
        shell.SelectModuleCommand.Execute("plugins");
        MainWindow window = new(shell) { Width = 1536, Height = 1024 };
        window.Show();
        try
        {
            Dispatcher.UIThread.RunJobs();
            SettingsSchemaArrayViewModel matrix = shell.PluginManager.SettingsForm.ArrayFields.Single(field => field.Name == "matrix");
            SettingsSchemaArrayViewModel endpoints = shell.PluginManager.SettingsForm.ArrayFields.Single(field => field.Name == "endpoints");
            Button addRootItem = Assert.Single(window.GetVisualDescendants().OfType<Button>(), button =>
                Equals(button.Content, "+ Add item") && ReferenceEquals(button.Command, matrix.AddItemCommand));
            addRootItem.Command!.Execute(null);
            Dispatcher.UIThread.RunJobs();
            SettingsSchemaArrayItemViewModel nested = Assert.Single(matrix.Items);
            Button addNestedItem = Assert.Single(window.GetVisualDescendants().OfType<Button>(), button =>
                Equals(button.Content, "+ Nested item") && ReferenceEquals(button.Command, nested.AddItemCommand));
            addNestedItem.Command!.Execute(null);
            Dispatcher.UIThread.RunJobs();
            Assert.Single(nested.Items);
            using JsonDocument saved = JsonDocument.Parse(shell.PluginManager.SettingsForm.SettingsJson);
            Assert.Equal(0, saved.RootElement.GetProperty("matrix")[0][0].GetInt32());

            endpoints.AddItemCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();
            SettingsSchemaArrayItemViewModel endpoint = Assert.Single(endpoints.Items);
            SettingsFieldViewModel hostField = endpoint.ObjectForm!.Fields.Single(field => field.Name == "host");
            Assert.Equal("host", hostField.Name);
            TextBox hostEditor = Assert.Single(window.GetVisualDescendants().OfType<TextBox>(), editor => ReferenceEquals(editor.DataContext, hostField));
            Assert.Equal("host", Avalonia.Automation.AutomationProperties.GetName(hostEditor));
            hostEditor.Text = "gateway.local";
            Dispatcher.UIThread.RunJobs();
            using JsonDocument objectSaved = JsonDocument.Parse(shell.PluginManager.SettingsForm.SettingsJson);
            Assert.Equal("gateway.local", objectSaved.RootElement.GetProperty("endpoints")[0].GetProperty("host").GetString());
            SettingsSchemaObjectViewModel tls = Assert.Single(endpoint.ObjectForm.ObjectFields);
            SettingsFieldViewModel tlsEnabled = Assert.Single(tls.Form.Fields);
            Assert.Equal('●', tlsEnabled.PasswordCharacter);
            TextBox tlsEnabledEditor = Assert.Single(window.GetVisualDescendants().OfType<TextBox>(), editor => ReferenceEquals(editor.DataContext, tlsEnabled));
            Assert.Equal('●', tlsEnabledEditor.PasswordChar);
            tlsEnabledEditor.Text = "true";
            Dispatcher.UIThread.RunJobs();
            using JsonDocument nestedObjectSaved = JsonDocument.Parse(shell.PluginManager.SettingsForm.SettingsJson);
            Assert.True(nestedObjectSaved.RootElement.GetProperty("endpoints")[0].GetProperty("tls").GetProperty("enabled").GetBoolean());

            SettingsSchemaMapViewModel callbackMap = Assert.Single(shell.PluginManager.SettingsForm.MapFields);
            Button addCallback = Assert.Single(window.GetVisualDescendants().OfType<Button>(), button =>
                Equals(button.Content, "+ Add entry") && ReferenceEquals(button.Command, callbackMap.AddEntryCommand));
            addCallback.Command!.Execute(null);
            SettingsSchemaMapEntryViewModel callback = Assert.Single(callbackMap.Entries);
            Dispatcher.UIThread.RunJobs();
            TextBox callbackKeyEditor = Assert.Single(window.GetVisualDescendants().OfType<TextBox>(), editor =>
                Equals(Avalonia.Automation.AutomationProperties.GetName(editor), "Map key"));
            TextBox callbackValueEditor = Assert.Single(window.GetVisualDescendants().OfType<TextBox>(), editor =>
                Equals(Avalonia.Automation.AutomationProperties.GetName(editor), "Map value"));
            callbackKeyEditor.Text = "payment-hook";
            callbackValueEditor.Text = "https://hooks.example.test/payment";
            Dispatcher.UIThread.RunJobs();
            using JsonDocument mapSaved = JsonDocument.Parse(shell.PluginManager.SettingsForm.SettingsJson);
            Assert.Equal("https://hooks.example.test/payment", mapSaved.RootElement.GetProperty("callbackAllowlist").GetProperty("payment-hook").GetString());
            using global::Avalonia.Media.Imaging.WriteableBitmap frame = window.CaptureRenderedFrame() ??
                throw new InvalidOperationException("The production Plugin Manager route did not render object array controls.");
            string screenshot = Path.Combine(FindRepositoryRoot(), "docs", "studio", "avalonia-migration", "screenshots", "plugins-object-array-headless.png");
            Directory.CreateDirectory(Path.GetDirectoryName(screenshot)!);
            frame.Save(screenshot, global::Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
        }
        finally { window.Close(); }
    }

    /// <summary>Renders the HTTP transport's schema-backed callback target map.</summary>
    [AvaloniaFact]
    public async Task PluginSettingsSchemaFormRendersHttpCallbackAllowlistMap()
    {
        using IHost host = StudioComposition.CreateHost();
        await host.StartAsync().ConfigureAwait(true);
        EnsureHeadlessPlatform();
        StudioShellViewModel shell = host.Services.GetRequiredService<StudioShellViewModel>();
        string repository = FindRepositoryRoot();
        string schema = File.ReadAllText(Path.Combine(repository, "schemas", "transport-http-settings.schema.json"));
        shell.PluginManager.SettingsForm.Load(schema, """{"callbackAllowlist":{"payment-hook":"https://hooks.example.test/payment"}}""");
        shell.SelectModuleCommand.Execute("plugins");
        MainWindow window = new(shell) { Width = 1536, Height = 1024 };
        window.Show();
        try
        {
            Dispatcher.UIThread.RunJobs();
            SettingsFieldViewModel hostField = shell.PluginManager.SettingsForm.Fields.Single(field => field.Name == "host");
            Assert.Equal(new[] { "127.0.0.1", "::1" }, hostField.AllowedValues);
            SettingsSchemaMapViewModel callbackMap = Assert.Single(shell.PluginManager.SettingsForm.MapFields);
            Assert.Equal("callbackAllowlist", callbackMap.Name);
            SettingsSchemaMapEntryViewModel callback = Assert.Single(callbackMap.Entries);
            Assert.Equal("payment-hook", callback.Name);
            Assert.Equal("https://hooks.example.test/payment", callback.Value.Value);
            TextBox keyEditor = Assert.Single(window.GetVisualDescendants().OfType<TextBox>(), editor =>
                Equals(Avalonia.Automation.AutomationProperties.GetName(editor), "Map key"));
            TextBox valueEditor = Assert.Single(window.GetVisualDescendants().OfType<TextBox>(), editor =>
                Equals(Avalonia.Automation.AutomationProperties.GetName(editor), "Map value"));
            Assert.Equal("payment-hook", keyEditor.Text);
            Assert.Equal("https://hooks.example.test/payment", valueEditor.Text);
            Button addEntry = Assert.Single(window.GetVisualDescendants().OfType<Button>(), button =>
                Equals(button.Content, "+ Add entry") && ReferenceEquals(button.Command, callbackMap.AddEntryCommand));
            Assert.True(addEntry.IsEnabled);
            using global::Avalonia.Media.Imaging.WriteableBitmap frame = window.CaptureRenderedFrame() ??
                throw new InvalidOperationException("The production HTTP settings form did not render its callback map.");
            string screenshot = Path.Combine(repository, "docs", "studio", "avalonia-migration", "screenshots", "plugins-callback-allowlist-headless.png");
            Directory.CreateDirectory(Path.GetDirectoryName(screenshot)!);
            frame.Save(screenshot, global::Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
        }
        finally { window.Close(); }
    }

    /// <summary>Renders actual Serial settings and enforces their physical-port conditional requirement.</summary>
    [AvaloniaFact]
    public async Task PluginSettingsSchemaFormEnforcesSerialPortModeCondition()
    {
        using IHost host = StudioComposition.CreateHost();
        await host.StartAsync().ConfigureAwait(true);
        EnsureHeadlessPlatform();
        StudioShellViewModel shell = host.Services.GetRequiredService<StudioShellViewModel>();
        string repository = FindRepositoryRoot();
        string schema = File.ReadAllText(Path.Combine(repository, "schemas", "transport-serial-settings.schema.json"));
        shell.PluginManager.SettingsForm.Load(schema, """{"portMode":"virtual"}""");
        shell.SelectModuleCommand.Execute("plugins");
        MainWindow window = new(shell) { Width = 1536, Height = 1024 };
        window.Show();
        try
        {
            Dispatcher.UIThread.RunJobs();
            SettingsFieldViewModel mode = shell.PluginManager.SettingsForm.Fields.Single(field => field.Name == "portMode");
            SettingsFieldViewModel portName = shell.PluginManager.SettingsForm.Fields.Single(field => field.Name == "portName");
            Assert.Equal(new[] { "physical", "virtual" }, mode.AllowedValues);
            Assert.True(shell.PluginManager.SettingsForm.Validate());
            mode.Value = "physical";
            Assert.False(shell.PluginManager.SettingsForm.Validate());
            Assert.Contains("portName", shell.PluginManager.SettingsForm.ValidationMessage, StringComparison.Ordinal);
            portName.Value = "COM3";
            Assert.True(shell.PluginManager.SettingsForm.Validate());
            using JsonDocument settings = JsonDocument.Parse(shell.PluginManager.SettingsForm.SettingsJson);
            Assert.Equal("COM3", settings.RootElement.GetProperty("portName").GetString());
            Dispatcher.UIThread.RunJobs();

            using global::Avalonia.Media.Imaging.WriteableBitmap frame = window.CaptureRenderedFrame() ??
                throw new InvalidOperationException("The production Serial settings form did not render.");
            string screenshot = Path.Combine(repository, "docs", "studio", "avalonia-migration", "screenshots", "plugins-serial-settings-headless.png");
            Directory.CreateDirectory(Path.GetDirectoryName(screenshot)!);
            frame.Save(screenshot, global::Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
        }
        finally { window.Close(); }
    }

    /// <summary>Loads the registered packet protocol schema and renders a type selector for its integer/string value.</summary>
    [AvaloniaFact]
    public async Task PluginSettingsSchemaFormEditsPacketProtocolUnionTypedValue()
    {
        using IHost host = StudioComposition.CreateHost();
        await host.StartAsync().ConfigureAwait(true);
        EnsureHeadlessPlatform();
        StudioShellViewModel shell = host.Services.GetRequiredService<StudioShellViewModel>();
        shell.PluginManager.SelectedExtension = shell.PluginManager.Extensions.Single(extension => extension.Id == "protocol.packet");
        shell.PluginManager.LoadSettingsSchemaCommand.Execute(null);
        Assert.Contains("Loaded schema for protocol.packet", shell.PluginManager.Status, StringComparison.Ordinal);
        shell.SelectModuleCommand.Execute("plugins");
        MainWindow window = new(shell) { Width = 1536, Height = 1024 };
        window.Show();
        try
        {
            Dispatcher.UIThread.RunJobs();
            SettingsSchemaArrayViewModel fields = shell.PluginManager.SettingsForm.ArrayFields.Single(field => field.Name == "fields");
            fields.AddItemCommand.Execute(null);
            SettingsSchemaFormViewModel field = fields.Items.Single().ObjectForm!;
            field.Fields.Single(input => input.Name == "name").Value = "literal";
            field.Fields.Single(input => input.Name == "offset").Value = "0";
            SettingsFieldViewModel fieldType = field.Fields.Single(input => input.Name == "type");
            fieldType.Value = "uint8";
            field.Fields.Single(input => input.Name == "source").Value = "constant";
            SettingsFieldViewModel constantValue = field.Fields.Single(input => input.Name == "constantValue");
            Assert.True(constantValue.HasTypeChoices);
            constantValue.Type = "string";
            constantValue.Value = "A";
            Assert.True(shell.PluginManager.SettingsForm.Validate());
            fieldType.Value = "ascii";
            Assert.True(shell.PluginManager.SettingsForm.Validate());
            SettingsFieldViewModel source = field.Fields.Single(input => input.Name == "source");
            source.Value = "length";
            Assert.Equal(new[] { "uint8", "uint16", "uint32" }, fieldType.AllowedValues);
            Assert.False(shell.PluginManager.SettingsForm.Validate());
            fieldType.Value = "uint16";
            field.Fields.Single(input => input.Name == "lengthOf").Value = "payload";
            Assert.True(shell.PluginManager.SettingsForm.Validate());
            foreach (ScrollViewer scroll in window.GetVisualDescendants().OfType<ScrollViewer>())
                scroll.Offset = new Avalonia.Vector(scroll.Offset.X, scroll.Extent.Height);
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            ComboBox typeSelector = Assert.Single(window.GetVisualDescendants().OfType<ComboBox>(), combo =>
                Equals(Avalonia.Automation.AutomationProperties.GetName(combo), "Scalar type") &&
                combo.ItemsSource is IEnumerable<string> options && options.SequenceEqual(new[] { "integer", "string" }));
            Assert.Equal("string", typeSelector.SelectedItem);

            using JsonDocument settings = JsonDocument.Parse(shell.PluginManager.SettingsForm.SettingsJson);
            JsonElement packetField = settings.RootElement.GetProperty("fields")[0];
            Assert.Equal("uint16", packetField.GetProperty("type").GetString());
            Assert.Equal("payload", packetField.GetProperty("lengthOf").GetString());
            Dispatcher.UIThread.RunJobs();
            using global::Avalonia.Media.Imaging.WriteableBitmap frame = window.CaptureRenderedFrame() ??
                throw new InvalidOperationException("The packet protocol settings form did not render.");
            string screenshot = Path.Combine(FindRepositoryRoot(), "docs", "studio", "avalonia-migration", "screenshots", "plugins-packet-union-settings-headless.png");
            Directory.CreateDirectory(Path.GetDirectoryName(screenshot)!);
            frame.Save(screenshot, global::Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
        }
        finally { window.Close(); }
    }

    /// <summary>Renders object-valued provider maps with schema forms or advanced JSON editors as available.</summary>
    [AvaloniaFact]
    public async Task PluginSettingsSchemaFormRendersObjectMapValues()
    {
        using IHost host = StudioComposition.CreateHost();
        await host.StartAsync().ConfigureAwait(true);
        EnsureHeadlessPlatform();
        StudioShellViewModel shell = host.Services.GetRequiredService<StudioShellViewModel>();
        shell.PluginManager.SettingsForm.Load(
            """{"type":"object","properties":{"providerSettings":{"type":"object","additionalProperties":{"type":"object"}},"typedProviders":{"type":"object","additionalProperties":{"type":"object","properties":{"enabled":{"type":"boolean"}}}}}}""",
            """{"providerSettings":{"virtualport.serialloom":{"baudRate":115200}},"typedProviders":{"mock":{"enabled":false}}}""");
        shell.SelectModuleCommand.Execute("plugins");
        MainWindow window = new(shell) { Width = 1536, Height = 1024 };
        window.Show();
        try
        {
            Dispatcher.UIThread.RunJobs();
            SettingsSchemaMapEntryViewModel provider = Assert.Single(shell.PluginManager.SettingsForm.MapFields.Single(map => map.Name == "providerSettings").Entries);
            Assert.True(provider.UsesJsonObjectEditor);
            TextBox providerEditor = Assert.Single(window.GetVisualDescendants().OfType<TextBox>(), editor =>
                ReferenceEquals(editor.DataContext, provider) && Equals(Avalonia.Automation.AutomationProperties.GetName(editor), "Map object value"));
            providerEditor.Text = "{\"baudRate\":9600}";
            SettingsSchemaMapEntryViewModel typedProvider = Assert.Single(shell.PluginManager.SettingsForm.MapFields.Single(map => map.Name == "typedProviders").Entries);
            SettingsFieldViewModel enabled = Assert.Single(typedProvider.StructuredObject!.Form.Fields);
            TextBox enabledEditor = Assert.Single(window.GetVisualDescendants().OfType<TextBox>(), editor => ReferenceEquals(editor.DataContext, enabled));
            enabledEditor.Text = "true";
            Dispatcher.UIThread.RunJobs();
            using JsonDocument settings = JsonDocument.Parse(shell.PluginManager.SettingsForm.SettingsJson);
            Assert.Equal(9600, settings.RootElement.GetProperty("providerSettings").GetProperty("virtualport.serialloom").GetProperty("baudRate").GetInt32());
            Assert.True(settings.RootElement.GetProperty("typedProviders").GetProperty("mock").GetProperty("enabled").GetBoolean());
            using global::Avalonia.Media.Imaging.WriteableBitmap frame = window.CaptureRenderedFrame() ??
                throw new InvalidOperationException("The production Plugin Manager route did not render object map values.");
            string screenshot = Path.Combine(FindRepositoryRoot(), "docs", "studio", "avalonia-migration", "screenshots", "plugins-object-maps-headless.png");
            Directory.CreateDirectory(Path.GetDirectoryName(screenshot)!);
            frame.Save(screenshot, global::Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
        }
        finally { window.Close(); }
    }

    /// <summary>Runs non-invasive provider diagnostics and renders the production virtual-port manager route.</summary>
    [AvaloniaFact]
    public async Task ProductionVirtualPortsRouteShowsProviderCapabilitiesAndCapturesPng()
    {
        using IHost host = StudioComposition.CreateHost();
        await host.StartAsync().ConfigureAwait(true);
        EnsureHeadlessPlatform();
        StudioShellViewModel shell = host.Services.GetRequiredService<StudioShellViewModel>();
        PumpUntilComplete(shell.ProviderManager.RefreshCommand.ExecuteAsync(null));
        Assert.Contains(shell.ProviderManager.Providers, provider => provider.Id == "virtualport.existing");
        Assert.Contains(shell.ProviderManager.Providers, provider => provider.Id == "virtualport.serialloom");
        Assert.Contains("No external endpoint was opened or modified", shell.ProviderManager.Status, StringComparison.Ordinal);
        shell.SelectModuleCommand.Execute("ports");
        Assert.True(shell.IsPortsSelected);

        MainWindow window = new(shell) { Width = 1536, Height = 1024 };
        window.Show();
        try
        {
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), text => Equals(text.Text, "Virtual Port Manager"));
            Assert.Contains(window.GetVisualDescendants().OfType<Button>(), button => Equals(button.Content, "Create pair") && ReferenceEquals(button.Command, shell.ProviderManager.CreatePairCommand));
            Assert.Contains(window.GetVisualDescendants().OfType<Button>(), button => Equals(button.Content, "Reserve pair") && ReferenceEquals(button.Command, shell.ProviderManager.ReservePairCommand));
            Assert.Contains(window.GetVisualDescendants().OfType<Button>(), button => Equals(button.Content, "Release selected") && ReferenceEquals(button.Command, shell.ProviderManager.ReleasePairCommand));
            using global::Avalonia.Media.Imaging.WriteableBitmap frame = window.CaptureRenderedFrame() ??
                throw new InvalidOperationException("The production Virtual Ports route did not produce a rendered frame.");
            Assert.Equal(new PixelSize(1536, 1024), frame.PixelSize);
            string output = Path.Combine(FindRepositoryRoot(), "docs", "studio", "avalonia-migration", "screenshots", "virtual-ports-headless.png");
            Directory.CreateDirectory(Path.GetDirectoryName(output)!);
            frame.Save(output, global::Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
        }
        finally { window.Close(); }
    }

    /// <summary>Loads the persistent Settings page and captures its production Avalonia rendering.</summary>
    [AvaloniaFact]
    public async Task ProductionSettingsRouteRendersBoundPreferencesAndCommands()
    {
        using IHost host = StudioComposition.CreateHost();
        await host.StartAsync().ConfigureAwait(true);
        EnsureHeadlessPlatform();
        StudioShellViewModel shell = host.Services.GetRequiredService<StudioShellViewModel>();
        string repository = FindRepositoryRoot();
        shell.SelectModuleCommand.Execute("settings");
        Assert.True(shell.IsSettingsSelected);

        MainWindow window = new(shell) { Width = 1536, Height = 1024 };
        window.Show();
        try
        {
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), text => Equals(text.Text, "Settings"));
            Assert.Contains(window.GetVisualDescendants().OfType<Button>(), button => Equals(button.Content, "Save settings") && ReferenceEquals(button.Command, shell.Settings.SaveCommand));
            Assert.Contains(window.GetVisualDescendants().OfType<Button>(), button => Equals(button.Content, "Reset to defaults") && ReferenceEquals(button.Command, shell.Settings.ResetCommand));
            Assert.Contains(window.GetVisualDescendants().OfType<CheckBox>(), checkBox => Equals(checkBox.Content, "Confirm before clearing simulator history") && Equals(checkBox.IsChecked, true));
            CheckBox highContrast = Assert.Single(window.GetVisualDescendants().OfType<CheckBox>(), checkBox => Equals(checkBox.Content, "High contrast palette"));
            Assert.False(highContrast.IsChecked);
            NumericUpDown fontScale = Assert.Single(window.GetVisualDescendants().OfType<NumericUpDown>(), control =>
                control.DataContext is StudioShellViewModel && control.Value == 100);
            TextBlock heading = Assert.Single(window.GetVisualDescendants().OfType<TextBlock>(), text => Equals(text.Text, "Settings"));
            Assert.Equal(28, heading.FontSize);
            fontScale.Value = 125;
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(35, heading.FontSize);
            using (global::Avalonia.Media.Imaging.WriteableBitmap scaledFrame = window.CaptureRenderedFrame() ??
                throw new InvalidOperationException("The Settings route did not render its enlarged font scale."))
                scaledFrame.Save(Path.Combine(repository, "docs", "studio", "avalonia-migration", "screenshots", "settings-font-scale-125-headless.png"),
                    global::Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
            fontScale.Value = 100;
            Dispatcher.UIThread.RunJobs();
            using global::Avalonia.Media.Imaging.WriteableBitmap frame = window.CaptureRenderedFrame() ??
                throw new InvalidOperationException("The production Settings route did not produce a rendered frame.");
            Assert.Equal(new PixelSize(1536, 1024), frame.PixelSize);
            string output = Path.Combine(repository, "docs", "studio", "avalonia-migration", "screenshots", "settings-headless.png");
            Directory.CreateDirectory(Path.GetDirectoryName(output)!);
            frame.Save(output, global::Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);

            highContrast.IsChecked = true;
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(global::Avalonia.Media.Color.Parse("#FFFF00"), App.Current!.Resources["StudioPrimary"]);
            Assert.Equal(global::Avalonia.Media.Color.Parse("#FFFFFF"), App.Current.Resources["StudioBorder"]);
            Assert.Equal(global::Avalonia.Media.Color.Parse("#000000"), App.Current.Resources["StudioPrimaryForeground"]);
            Assert.Equal(global::Avalonia.Media.Color.Parse("#FFFF00"),
                App.Current.Styles.OfType<global::Avalonia.Themes.Fluent.FluentTheme>().Single().Palettes[global::Avalonia.Styling.ThemeVariant.Dark].Accent);
            using (global::Avalonia.Media.Imaging.WriteableBitmap contrastFrame = window.CaptureRenderedFrame() ??
                throw new InvalidOperationException("The Settings route did not render its high-contrast palette."))
            {
                string contrastCapture = Path.Combine(repository, "docs", "studio", "avalonia-migration", "screenshots", "settings-high-contrast-headless.png");
                contrastFrame.Save(contrastCapture, global::Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
            }
            highContrast.IsChecked = false;
            shell.Settings.Theme = "Light";
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Assert.Equal(global::Avalonia.Styling.ThemeVariant.Light, App.Current!.RequestedThemeVariant);
            using global::Avalonia.Media.Imaging.WriteableBitmap lightFrame = window.CaptureRenderedFrame() ??
                throw new InvalidOperationException("The Settings route did not render its light theme update.");
            lightFrame.Save(Path.Combine(repository, "docs", "studio", "avalonia-migration", "screenshots", "settings-light-headless.png"),
                global::Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
            shell.Settings.Theme = "Dark";
        }
        finally { window.Close(); }
    }

    /// <summary>Verifies versioned settings persist across service instances without storing secrets.</summary>
    [AvaloniaFact]
    public async Task StudioUserSettingsPersistAcrossReloadAndResetToDefaults()
    {
        string directory = Path.Combine(Path.GetTempPath(), $"simukit-user-settings-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, "settings.json");
        try
        {
            StudioUserSettingsService service = new(path);
            StudioUserSettings settings = new()
            {
                Theme = "Light",
                HighContrast = true,
                FontScalePercent = 125,
                DefaultWorkspaceLocation = Path.Combine(directory, "workspace.json"),
                RecentWorkspaces = ["/tmp/workspace.json", "/tmp/workspace.json"],
                RecentSimulatorProfiles = ["payment-terminal.json"],
                PluginDiscoveryDirectories = [Path.Combine(directory, "plugins")],
                PreferredVirtualPortProvider = "virtualport.existing",
                DefaultSimulationTimeoutSeconds = 90,
                LoggingLevel = "Warning",
                CommunicationHistoryLimit = 500,
                TrafficAutoScroll = false,
                WindowWidth = 1400,
                WindowHeight = 900
            };
            await service.SaveAsync(settings).ConfigureAwait(true);

            StudioUserSettingsService reloaded = new(path);
            StudioUserSettings persisted = await reloaded.LoadAsync().ConfigureAwait(true);
            Assert.Equal("Light", persisted.Theme);
            Assert.True(persisted.HighContrast);
            Assert.Equal(125, persisted.FontScalePercent);
            Assert.Equal(90, persisted.DefaultSimulationTimeoutSeconds);
            Assert.Equal("virtualport.existing", persisted.PreferredVirtualPortProvider);
            Assert.False(persisted.TrafficAutoScroll);
            Assert.Equal(1400, persisted.WindowWidth);
            Assert.Single(persisted.RecentWorkspaces);
            Assert.Equal(settings.PluginDiscoveryDirectories, persisted.PluginDiscoveryDirectories);

            StudioUserSettings reset = await reloaded.ResetAsync().ConfigureAwait(true);
            Assert.Equal("Dark", reset.Theme);
            Assert.False(reset.HighContrast);
            Assert.Equal(100, reset.FontScalePercent);
            Assert.Equal(2_000, reset.CommunicationHistoryLimit);
            StudioUserSettings resetReload = await new StudioUserSettingsService(path).LoadAsync().ConfigureAwait(true);
            Assert.Equal("Dark", resetReload.Theme);
            Assert.False(resetReload.HighContrast);
            Assert.Equal(100, resetReload.FontScalePercent);
            Assert.Equal(30, resetReload.DefaultSimulationTimeoutSeconds);
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true); }
    }

    /// <summary>Retains malformed settings for diagnosis and rejects unsafe values before atomic replacement.</summary>
    [AvaloniaFact]
    public async Task StudioUserSettingsRecoverMalformedDocumentAndRejectInvalidValues()
    {
        string directory = Path.Combine(Path.GetTempPath(), $"simukit-user-settings-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, "settings.json");
        const string malformed = "{invalid json";
        try
        {
            await File.WriteAllTextAsync(path, malformed).ConfigureAwait(true);
            StudioUserSettingsService service = new(path);
            Assert.Equal(new StudioUserSettings(), await service.LoadAsync().ConfigureAwait(true));
            Assert.Contains("original file was preserved", service.LastLoadDiagnostic, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(malformed, await File.ReadAllTextAsync(path).ConfigureAwait(true));
            await Assert.ThrowsAsync<InvalidDataException>(() => service.SaveAsync(new StudioUserSettings { CommunicationHistoryLimit = int.MaxValue })).ConfigureAwait(true);
            await Assert.ThrowsAsync<InvalidDataException>(() => service.SaveAsync(new StudioUserSettings { FontScalePercent = 151 })).ConfigureAwait(true);
            Assert.Equal(malformed, await File.ReadAllTextAsync(path).ConfigureAwait(true));
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true); }
    }

    /// <summary>Verifies saving preferences applies supported defaults to their production ViewModels.</summary>
    [AvaloniaFact]
    public async Task StudioSettingsViewModelAppliesSavedPreferencesToWorkspaceScenarioAndProviderServices()
    {
        using IHost host = StudioComposition.CreateHost();
        await host.StartAsync().ConfigureAwait(true);
        string directory = Path.Combine(Path.GetTempPath(), $"simukit-settings-vm-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            StudioShellViewModel shell = host.Services.GetRequiredService<StudioShellViewModel>();
            StudioUserSettingsService store = new(Path.Combine(directory, "settings.json"));
            StudioSettingsViewModel viewModel = new(store, shell.Workspace, shell.ProviderManager, shell.Scenario, shell.PluginManager);
            await viewModel.LoadAsync().ConfigureAwait(true);
            viewModel.Theme = "Light";
            viewModel.HighContrast = true;
            viewModel.FontScalePercent = 125;
            viewModel.DefaultWorkspaceLocation = Path.Combine(directory, "startup.json");
            viewModel.PluginDiscoveryDirectoriesText = Path.Combine(directory, "plugins");
            viewModel.PreferredVirtualPortProvider = "virtualport.existing";
            viewModel.DefaultSimulationTimeoutSeconds = 75;
            viewModel.LoggingLevel = "Warning";
            viewModel.CommunicationHistoryLimit = 600;
            viewModel.TrafficAutoScroll = false;
            viewModel.ConfirmDestructiveActions = false;
            string? appliedTheme = null;
            bool appliedHighContrast = false;
            int appliedFontScale = 100;
            viewModel.AppearanceChanged += (theme, contrast, scale) => { appliedTheme = theme; appliedHighContrast = contrast; appliedFontScale = scale; };
            await viewModel.SaveCommand.ExecuteAsync(null).ConfigureAwait(true);

            Assert.Equal(600, shell.Workspace.TrafficHistoryLimit);
            Assert.False(shell.Workspace.TrafficAutoScroll);
            Assert.False(shell.Workspace.ConfirmDestructiveActions);
            Assert.False(store.Current.ConfirmDestructiveActions);
            Assert.True(store.Current.HighContrast);
            Assert.Equal("Light", appliedTheme);
            Assert.True(appliedHighContrast);
            Assert.Equal(125, store.Current.FontScalePercent);
            Assert.Equal(125, appliedFontScale);
            Assert.Equal(75_000, shell.Scenario.DefaultTimeoutMilliseconds);
            Assert.Equal("virtualport.existing", shell.ProviderManager.SelectedProviderId);
            Assert.Equal(Path.Combine(directory, "plugins"), shell.PluginManager.PreferredPluginDirectory);
            Assert.Equal("Warning", store.Current.LoggingLevel);
            Assert.Contains("Settings saved", viewModel.Status, StringComparison.Ordinal);
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true); }
    }

    /// <summary>Verifies the Avalonia async trust dialog path gates plugin loading on explicit approval.</summary>
    [AvaloniaFact]
    public async Task PluginManagerAwaitsExplicitTrustBeforeLoadingPluginCode()
    {
        using IHost host = StudioComposition.CreateHost();
        await host.StartAsync().ConfigureAwait(true);
        StudioShellViewModel shell = host.Services.GetRequiredService<StudioShellViewModel>();
        FakePluginManager plugins = new();
        FakePluginTrustDialogs dialogs = new() { IsApproved = true };
        PluginManagerViewModel viewModel = new(plugins, dialogs, shell.Workspace, System.Collections.Immutable.ImmutableDictionary<Uri, JsonElement>.Empty);
        viewModel.PreferredPluginDirectory = Path.Combine(Path.GetTempPath(), "simukit-trusted-plugin-preference");

        await viewModel.TrustPluginDirectoryCommand.ExecuteAsync(null).ConfigureAwait(true);

        Assert.Equal(viewModel.PreferredPluginDirectory, dialogs.InitialDirectory);
        Assert.Equal("trusted-plugin-directory", dialogs.SelectedDirectory);
        Assert.Equal(1, dialogs.ConfirmationCount);
        Assert.Equal("trusted-plugin-directory", plugins.LoadedDirectory);
        Assert.Equal(new[] { "sample.plugin" }, plugins.LoadedPluginIds);
        Assert.Contains(plugins.Plugins, plugin => plugin.Id == "sample.plugin");
    }

    /// <summary>Verifies declined plugin trust never invokes the executable plugin loader.</summary>
    [AvaloniaFact]
    public async Task PluginManagerDoesNotLoadPluginCodeWhenTrustIsDeclined()
    {
        using IHost host = StudioComposition.CreateHost();
        await host.StartAsync().ConfigureAwait(true);
        StudioShellViewModel shell = host.Services.GetRequiredService<StudioShellViewModel>();
        FakePluginManager plugins = new();
        FakePluginTrustDialogs dialogs = new() { IsApproved = false };
        PluginManagerViewModel viewModel = new(plugins, dialogs, shell.Workspace, System.Collections.Immutable.ImmutableDictionary<Uri, JsonElement>.Empty);

        await viewModel.TrustPluginDirectoryCommand.ExecuteAsync(null).ConfigureAwait(true);

        Assert.Equal(1, dialogs.ConfirmationCount);
        Assert.Null(plugins.LoadedDirectory);
        Assert.Empty(plugins.LoadedPluginIds);
        Assert.Empty(plugins.Plugins);
        Assert.Contains("trust was not approved", viewModel.Status, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Exercises live variable, event and fault operations against an active production simulation.</summary>
    [AvaloniaFact]
    public async Task ProductionLiveControlsOperateOnActiveSimulatorAndCapturePng()
    {
        using IHost host = StudioComposition.CreateHost();
        await host.StartAsync().ConfigureAwait(true);
        EnsureHeadlessPlatform();
        StudioShellViewModel shell = host.Services.GetRequiredService<StudioShellViewModel>();
        string repository = FindRepositoryRoot();
        string sourceProfiles = Path.Combine(repository, "profiles");
        string tempWorkspaceFolder = Path.Combine(Path.GetTempPath(), $"simukit-live-controls-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempWorkspaceFolder);
        JsonObject workspaceProfile = JsonNode.Parse(File.ReadAllText(Path.Combine(sourceProfiles, "simulator.json")))!.AsObject();
        JsonObject cashProfile = JsonNode.Parse(File.ReadAllText(Path.Combine(sourceProfiles, "cash-acceptor.json")))!.AsObject();
        JsonObject transport = cashProfile["transport"]!.AsObject();
        transport["plugin"] = "transport.memory";
        transport["settings"] = new JsonObject();
        transport.Remove("virtualPort");
        JsonObject behavior = cashProfile["behavior"]!.AsObject();
        behavior["initialState"] = "Enabled";
        behavior["variables"]!["totalAccepted"] = 100;
        behavior["variables"]!["banknoteCount"] = 2;
        JsonObject paymentProfile = JsonNode.Parse(File.ReadAllText(Path.Combine(sourceProfiles, "payment-terminal.json")))!.AsObject();
        File.WriteAllText(Path.Combine(tempWorkspaceFolder, "simulator.json"), workspaceProfile.ToJsonString());
        File.WriteAllText(Path.Combine(tempWorkspaceFolder, "cash-acceptor.json"), cashProfile.ToJsonString());
        File.WriteAllText(Path.Combine(tempWorkspaceFolder, "payment-terminal.json"), paymentProfile.ToJsonString());
        string workspace = Path.Combine(tempWorkspaceFolder, "simulator.json");
        PumpUntilComplete(shell.Workspace.LoadAsync(workspace));
        shell.SelectModuleCommand.Execute("events");
        Assert.True(shell.IsLiveControlsSelected);

        MainWindow window = new(shell) { Width = 1536, Height = 1024 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), text => Equals(text.Text, "Live Simulator Controls"));
        Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), text => Equals(text.Text, "No active simulation"));
        Button startSimulation = window.GetVisualDescendants().OfType<Button>().Single(button => Equals(button.Content, "Start simulation"));
        Assert.Same(shell.Workspace.StartCommand, startSimulation.Command);
        PumpUntilComplete(shell.Workspace.StartCommand.ExecuteAsync(null));
        Assert.True(shell.Workspace.IsRunning);
        Assert.Equal("cash-acceptor", shell.Workspace.SelectedSimulator?.Id);
        Assert.Equal("Enabled", shell.Workspace.SelectedSimulator?.State);
        Assert.Equal("InsertBanknote", shell.Workspace.SelectedEventId);
        StudioLiveEventParameterViewModel denomination = Assert.Single(shell.Workspace.LiveEventParameters);
        Assert.Equal("50", denomination.AllowedValues[3]);
        denomination.Value = "50";
        Button executeEvent = window.GetVisualDescendants().OfType<Button>().Single(button => Equals(button.Content, "▶ Execute event"));
        Assert.Same(shell.Workspace.TriggerEventCommand, executeEvent.Command);
        PumpUntilComplete(shell.Workspace.TriggerEventCommand.ExecuteAsync(null));
        Assert.Contains("Triggered event 'InsertBanknote'", shell.Workspace.Status, StringComparison.Ordinal);
        Assert.True(shell.Workspace.LiveEventParameters.Count > 0,
            $"Live event inputs cleared after dispatch: selectedSimulator={shell.Workspace.SelectedSimulator?.Id ?? "<none>"}, event={shell.Workspace.SelectedEventId ?? "<none>"}, sessionSimulators={string.Join(",", shell.Workspace.Session?.Simulators.Select(item => item.Id) ?? [])}, profileEvents={string.Join(",", shell.Workspace.SimulatorEvents.Select(item => item.Id))}, status={shell.Workspace.Status}");
        Assert.Equal("50", Assert.Single(shell.Workspace.LiveEventParameters).Value);
        Assert.Equal(150, shell.Workspace.SelectedSimulator!.Variables["totalAccepted"].GetInt32());
        Assert.Equal(3, shell.Workspace.SelectedSimulator.Variables["banknoteCount"].GetInt32());

        shell.Workspace.VariableName = "totalAccepted";
        shell.Workspace.VariableValueJson = "150";
        Button setVariable = window.GetVisualDescendants().OfType<Button>().Single(button => Equals(button.Content, "Set variable"));
        Assert.Same(shell.Workspace.SetVariableCommand, setVariable.Command);
        PumpUntilComplete(shell.Workspace.SetVariableCommand.ExecuteAsync(null));
        Assert.Equal(150, shell.Workspace.SelectedSimulator!.Variables["totalAccepted"].GetInt32());

        StudioFaultSnapshot fault = Assert.Single(shell.Workspace.SelectedSimulator.Faults);
        Assert.False(fault.Enabled);
        Button toggleFault = window.GetVisualDescendants().OfType<Button>().Single(button => Equals(button.Content, "Toggle"));
        Assert.Same(shell.Workspace.ToggleFaultCommand, toggleFault.Command);
        PumpUntilComplete(shell.Workspace.ToggleFaultCommand.ExecuteAsync(fault));
        Assert.True(Assert.Single(shell.Workspace.SelectedSimulator!.Faults).Enabled);
        Button clearFaults = window.GetVisualDescendants().OfType<Button>().Single(button => Equals(button.Content, "Clear active faults"));
        Assert.Same(shell.Workspace.ClearSelectedSimulatorFaultsCommand, clearFaults.Command);
        PumpUntilComplete(shell.Workspace.ClearSelectedSimulatorFaultsCommand.ExecuteAsync(null));
        Assert.False(Assert.Single(shell.Workspace.SelectedSimulator!.Faults).Enabled);
        Assert.True(shell.Workspace.IsRunning);
        Assert.Equal("cash-acceptor", shell.Workspace.SelectedLiveSimulatorId);
        Assert.True(shell.Workspace.HasSelectedSimulatorEvents);
        Assert.True(executeEvent.IsEnabled);
        Assert.True(setVariable.IsEnabled);
        Assert.True(clearFaults.IsEnabled);

        Dispatcher.UIThread.RunJobs();
        Assert.True(shell.Workspace.IsRunning);
        Assert.True(shell.Workspace.HasSelectedSimulatorEvents);
        Assert.True(executeEvent.IsEnabled);
        Assert.True(setVariable.IsEnabled);
        Assert.True(clearFaults.IsEnabled);
        Assert.Equal("cash-acceptor", shell.Workspace.SelectedSimulator?.Id);
        Assert.Equal("cash-acceptor", shell.Workspace.SelectedLiveSimulatorId);
        ComboBox liveSimulatorSelector = window.GetVisualDescendants().OfType<ComboBox>()
            .Single(comboBox => comboBox.Name == "LiveSimulatorSelector");
        Assert.Equal("cash-acceptor", (liveSimulatorSelector.SelectedItem as StudioRuntimeSimulatorOption)?.Id);
        StudioRuntimeSimulatorOption paymentOption = shell.Workspace.RuntimeSimulatorOptions.Single(option => option.Id == "payment-terminal");
        liveSimulatorSelector.SelectedItem = paymentOption;
        Dispatcher.UIThread.RunJobs();
        string paymentEndpoint = shell.Workspace.Session!.Simulators.Single(Simulator => Simulator.Id == "payment-terminal").Endpoint;
        Assert.Equal("payment-terminal", shell.Workspace.SelectedSimulator?.Id);
        Assert.Equal(paymentEndpoint, shell.Workspace.SelectedSimulator?.Endpoint);
        Assert.Equal(paymentEndpoint, window.GetVisualDescendants().OfType<TextBox>().Single(textBox => textBox.Name == "LiveSimulatorEndpoint").Text);
        liveSimulatorSelector.SelectedItem = shell.Workspace.RuntimeSimulatorOptions.Single(option => option.Id == "cash-acceptor");
        Dispatcher.UIThread.RunJobs();
        string cashEndpoint = shell.Workspace.Session.Simulators.Single(Simulator => Simulator.Id == "cash-acceptor").Endpoint;
        Assert.Equal("cash-acceptor", shell.Workspace.SelectedSimulator?.Id);
        Assert.Equal(cashEndpoint, window.GetVisualDescendants().OfType<TextBox>().Single(textBox => textBox.Name == "LiveSimulatorEndpoint").Text);
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Assert.True(executeEvent.IsEnabled);
        Assert.Equal(global::Avalonia.Media.Color.Parse("#1478F2"),
            Assert.IsType<global::Avalonia.Media.SolidColorBrush>(executeEvent.Background).Color);
        Assert.True(setVariable.IsEnabled);
        Assert.True(clearFaults.IsEnabled);
        using global::Avalonia.Media.Imaging.WriteableBitmap frame = window.CaptureRenderedFrame() ??
            throw new InvalidOperationException("The production Live Simulator Controls route did not produce a rendered frame.");
        Assert.Equal(new PixelSize(1536, 1024), frame.PixelSize);
        string output = Path.Combine(FindRepositoryRoot(), "docs", "studio", "avalonia-migration", "screenshots", "live-controls-headless.png");
        Directory.CreateDirectory(Path.GetDirectoryName(output)!);
        frame.Save(output, global::Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
        window.Close();
        PumpUntilComplete(shell.Workspace.StopCommand.ExecuteAsync(null));
        Directory.Delete(tempWorkspaceFolder, recursive: true);
    }

    /// <summary>Projects a declared enum parameter into a typed live event input and JSON payload.</summary>
    [AvaloniaFact]
    public async Task LiveEventParameterInputsFollowTheSelectedProfileSchema()
    {
        using IHost host = StudioComposition.CreateHost();
        await host.StartAsync().ConfigureAwait(true);
        StudioShellViewModel shell = host.Services.GetRequiredService<StudioShellViewModel>();
        string workspace = Path.Combine(FindRepositoryRoot(), "profiles", "simulator.json");
        PumpUntilComplete(shell.Workspace.LoadAsync(workspace));
        shell.Workspace.SelectedProfile = shell.Workspace.Profiles.Single(profile => profile.Reference == "cash-acceptor.json");
        shell.Workspace.SelectedSimulator = new StudioSimulatorSnapshot("cash-acceptor", "Cash Acceptor", "Enabled", "COM10",
            ImmutableDictionary<string, JsonElement>.Empty, ImmutableArray.Create("InsertBanknote"), ImmutableArray<StudioFaultSnapshot>.Empty);

        StudioLiveEventParameterViewModel parameter = Assert.Single(shell.Workspace.LiveEventParameters);
        Assert.Equal("denomination", parameter.Name);
        Assert.Equal(["5", "10", "20", "50", "100", "200"], parameter.AllowedValues);
        parameter.Value = "50";
        using JsonDocument payload = JsonDocument.Parse(shell.Workspace.EventParametersJson);
        Assert.Equal(JsonValueKind.Number, payload.RootElement.GetProperty("denomination").ValueKind);
        Assert.Equal(50, payload.RootElement.GetProperty("denomination").GetInt32());
    }

    /// <summary>Exercises graphical HTTP route matching, isolated preview, and active endpoint request.</summary>
    [AvaloniaFact]
    public async Task ProductionHttpEditorShowsConfiguredRulesAndTestsActiveEndpoint()
    {
        using IHost host = StudioComposition.CreateHost();
        await host.StartAsync().ConfigureAwait(true);
        EnsureHeadlessPlatform();
        StudioShellViewModel shell = host.Services.GetRequiredService<StudioShellViewModel>();
        string workspace = Path.Combine(FindRepositoryRoot(), "profiles", "server-demo.json");
        PumpUntilComplete(shell.Workspace.LoadAsync(workspace));
        Assert.True(shell.Workspace.IsHttpProfile);
        Assert.NotEmpty(shell.Workspace.Rules);
        Assert.Contains("<assigned on start>", shell.Workspace.HttpEffectiveEndpointPreview, StringComparison.Ordinal);
        shell.SelectModuleCommand.Execute("http");
        Assert.True(shell.IsHttpEditorSelected);

        MainWindow window = new(shell) { Width = 1536, Height = 1024 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        Button send = window.GetVisualDescendants().OfType<Button>()
            .Single(button => Equals(button.Content, "Send actual HTTP request"));
        Assert.Same(shell.Workspace.SendHttpRequestCommand, send.Command);
        Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), text => Equals(text.Text, "Route definitions"));
        ListBox routes = window.GetVisualDescendants().OfType<ListBox>().Single(list => list.ItemsSource == shell.Workspace.Rules);
        Assert.Same(shell.Workspace.SelectedRule, routes.SelectedItem);
        int routeCount = shell.Workspace.Rules.Count;
        Button addRoute = window.GetVisualDescendants().OfType<Button>().Single(button => Equals(button.Content, "Add route"));
        Assert.Same(shell.Workspace.AddRuleCommand, addRoute.Command);
        addRoute.Command!.Execute(addRoute.CommandParameter);
        StudioRuleViewModel newRoute = Assert.IsType<StudioRuleViewModel>(shell.Workspace.SelectedRule);
        newRoute.Id = "avalonia-http-route";
        newRoute.MatcherValue = "GET /api/avalonia";
        newRoute.ResponseStatusCode = 202;
        newRoute.ResponseBody = "Accepted";
        CheckBox conditions = window.GetVisualDescendants().OfType<CheckBox>()
            .Single(checkBox => Equals(checkBox.Content, "Request headers, query and body conditions"));
        conditions.IsChecked = true;
        Dispatcher.UIThread.RunJobs();
        Button addHeader = window.GetVisualDescendants().OfType<Button>().Single(button => Equals(button.Content, "Add header condition"));
        addHeader.Command!.Execute(addHeader.CommandParameter);
        newRoute.RequestHeaders[^1].Name = "x-avalonia-mode";
        newRoute.RequestHeaders[^1].Value = "safe";
        Button addQuery = window.GetVisualDescendants().OfType<Button>().Single(button => Equals(button.Content, "Add query condition"));
        addQuery.Command!.Execute(addQuery.CommandParameter);
        newRoute.RequestQuery[^1].Name = "version";
        newRoute.RequestQuery[^1].Value = "1";
        Button addBody = window.GetVisualDescendants().OfType<Button>().Single(button => Equals(button.Content, "Add body condition"));
        addBody.Command!.Execute(addBody.CommandParameter);
        newRoute.BodyConditions[^1].JsonPath = "$.amount";
        newRoute.BodyConditions[^1].Operation = "greaterThan";
        newRoute.BodyConditions[^1].ValueJson = "1";
        CheckBox responseHeaderEditor = window.GetVisualDescendants().OfType<CheckBox>()
            .Single(checkBox => Equals(checkBox.Content, "Response headers"));
        responseHeaderEditor.IsChecked = true;
        Dispatcher.UIThread.RunJobs();
        Button addResponseHeader = window.GetVisualDescendants().OfType<Button>().Single(button => Equals(button.Content, "Add response header"));
        addResponseHeader.Command!.Execute(addResponseHeader.CommandParameter);
        newRoute.ResponseHeaders[^1].Name = "x-avalonia-result";
        newRoute.ResponseHeaders[^1].Value = "accepted";
        newRoute.RequestContentType = "application/json";
        newRoute.ResponseBodyIsJson = true;
        Assert.False(newRoute.IsResponseBodyValid);
        Assert.Contains("response body must be valid JSON", shell.Workspace.RuleDesignerStatus, StringComparison.OrdinalIgnoreCase);
        newRoute.ResponseBody = "{\"result\":\"Accepted\"}";
        Assert.True(newRoute.IsResponseBodyValid);
        using (JsonDocument routeJson = JsonDocument.Parse(shell.Workspace.ProfileJson))
        {
            JsonElement route = routeJson.RootElement.GetProperty("rules").EnumerateArray()
                .Single(item => item.GetProperty("id").GetString() == "avalonia-http-route");
            Assert.Equal("/api/avalonia", route.GetProperty("match").GetProperty("path").GetString());
            Assert.Equal("safe", route.GetProperty("match").GetProperty("headers").GetProperty("x-avalonia-mode").GetString());
            Assert.Equal("1", route.GetProperty("match").GetProperty("query").GetProperty("version").GetString());
            Assert.Equal("application/json", route.GetProperty("match").GetProperty("contentType").GetString());
            Assert.Equal("$.amount", route.GetProperty("match").GetProperty("body")[0].GetProperty("jsonPath").GetString());
            Assert.Equal(202, route.GetProperty("response").GetProperty("statusCode").GetInt32());
            Assert.Equal("accepted", route.GetProperty("response").GetProperty("headers").GetProperty("x-avalonia-result").GetString());
            Assert.Equal(JsonValueKind.Object, route.GetProperty("response").GetProperty("body").ValueKind);
            Assert.Equal("Accepted", route.GetProperty("response").GetProperty("body").GetProperty("result").GetString());
        }
        shell.Workspace.HttpRequestMethod = "GET";
        shell.Workspace.HttpRequestPath = "/api/avalonia?version=1";
        shell.Workspace.HttpRequestHeadersJson = "{\"x-avalonia-mode\":\"safe\",\"content-type\":\"application/json\"}";
        shell.Workspace.HttpRequestBody = "{\"amount\":2}";
        Button previewRoute = window.GetVisualDescendants().OfType<Button>().Single(button => Equals(button.Content, "Evaluate route offline"));
        Assert.Same(shell.Workspace.PreviewHttpRequestCommand, previewRoute.Command);
        PumpUntilComplete(shell.Workspace.PreviewHttpRequestCommand.ExecuteAsync(null));
        Assert.Contains("Rule matched", shell.Workspace.RulePreviewStatus, StringComparison.Ordinal);
        Assert.Equal("/api/avalonia", shell.Workspace.RulePreviewPath);
        using (JsonDocument previewQuery = JsonDocument.Parse(shell.Workspace.RulePreviewQueryJson))
            Assert.Equal("1", previewQuery.RootElement.GetProperty("version")[0].GetString());
        Button deleteRoute = window.GetVisualDescendants().OfType<Button>().Single(button => Equals(button.Content, "Delete route"));
        Assert.Same(shell.Workspace.DeleteRuleCommand, deleteRoute.Command);
        deleteRoute.Command!.Execute(deleteRoute.CommandParameter);
        Assert.Equal(routeCount, shell.Workspace.Rules.Count);
        conditions.IsChecked = false;
        responseHeaderEditor.IsChecked = false;

        PumpUntilComplete(shell.Workspace.StartCommand.ExecuteAsync(null));
        Assert.True(shell.Workspace.IsRunning);
        shell.Workspace.HttpRequestPath = "/api/status";
        shell.Workspace.HttpRequestHeadersJson = "{}";
        shell.Workspace.HttpRequestBody = string.Empty;
        PumpUntilComplete(shell.Workspace.SendHttpRequestCommand.ExecuteAsync(null));
        Assert.Contains("Actual HTTP request completed", shell.Workspace.HttpRequestStatus, StringComparison.Ordinal);
        Assert.False(string.IsNullOrWhiteSpace(shell.Workspace.HttpResponseBody));
        Assert.Equal(shell.Workspace.HttpEndpoint, shell.Workspace.HttpEffectiveEndpointPreview);

        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        using global::Avalonia.Media.Imaging.WriteableBitmap frame = window.CaptureRenderedFrame() ??
            throw new InvalidOperationException("The production HTTP editor did not produce a rendered frame.");
        Assert.Equal(new PixelSize(1536, 1024), frame.PixelSize);
        string output = Path.Combine(FindRepositoryRoot(), "docs", "studio", "avalonia-migration", "screenshots", "http-editor-headless.png");
        Directory.CreateDirectory(Path.GetDirectoryName(output)!);
        frame.Save(output, global::Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
        window.Close();
        PumpUntilComplete(shell.Workspace.StopCommand.ExecuteAsync(null));
    }

    /// <summary>Runs the production graphical Rules &amp; Responses route and verifies canonical profile synchronization.</summary>
    [AvaloniaFact]
    public async Task ProductionRulesDesignerAddsAndSynchronizesRuleThroughGraphicalRoute()
    {
        using IHost host = StudioComposition.CreateHost();
        await host.StartAsync().ConfigureAwait(true);
        EnsureHeadlessPlatform();
        StudioShellViewModel shell = host.Services.GetRequiredService<StudioShellViewModel>();
        string workspace = Path.Combine(FindRepositoryRoot(), "profiles", "simulator.json");
        PumpUntilComplete(shell.Workspace.LoadAsync(workspace));
        shell.Workspace.SelectedProfile = shell.Workspace.Profiles.First(profile => profile.Reference == "cash-acceptor.json");
        shell.SelectModuleCommand.Execute("rules");

        MainWindow window = new(shell) { Width = 1536, Height = 1024 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        Button addRule = window.GetVisualDescendants().OfType<Button>().Single(button => button.Name == "AddRuleButton");
        Assert.Same(shell.Workspace.AddRuleCommand, addRule.Command);
        int before = shell.Workspace.Rules.Count;
        addRule.Command!.Execute(addRule.CommandParameter);
        Assert.Equal(before + 1, shell.Workspace.Rules.Count);
        StudioRuleViewModel selected = Assert.IsType<StudioRuleViewModel>(shell.Workspace.SelectedRule);
        string previewRuleId = selected.Id;
        JsonObject ruleRoot = JsonNode.Parse(shell.Workspace.ProfileJson)!.AsObject();
        JsonObject newRule = ruleRoot["rules"]!.AsArray().OfType<JsonObject>().Single(item => item["id"]?.GetValue<string>() == previewRuleId);
        newRule["match"] = JsonNode.Parse("{\"method\":\"GET\",\"path\":\"/health\",\"headers\":{\"x-mode\":\"safe\"},\"query\":{\"version\":\"1\"},\"contentType\":\"application/json\"}");
        shell.Workspace.ProfileJson = ruleRoot.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
        selected = Assert.Single(shell.Workspace.Rules, rule => rule.Id == previewRuleId);
        shell.Workspace.SelectedRule = selected;
        selected.Id = "avalonia-rule-check";
        ComboBox matcherTypeSelector = window.GetVisualDescendants().OfType<ComboBox>().Single(comboBox => comboBox.Name == "RuleMatcherTypeSelector");
        Assert.Equal(shell.Workspace.RuleMatcherTypes, matcherTypeSelector.ItemsSource);
        matcherTypeSelector.SelectedItem = "http";
        Assert.Equal("http", selected.MatcherType);
        selected.MatcherValue = "GET /health";
        global::Avalonia.Controls.Expander httpConstraintsExpander = window.GetVisualDescendants().OfType<global::Avalonia.Controls.Expander>()
            .Single(expander => expander.Name == "RuleHttpConstraintsExpander");
        Assert.True(httpConstraintsExpander.IsVisible);
        Assert.False(httpConstraintsExpander.IsExpanded);
        httpConstraintsExpander.IsExpanded = true;
        Dispatcher.UIThread.RunJobs();
        TextBox requestContentTypeEditor = window.GetVisualDescendants().OfType<TextBox>().Single(textBox => textBox.Name == "RuleRequestContentTypeEditor");
        requestContentTypeEditor.Text = "application/json";
        Button addRequestHeader = window.GetVisualDescendants().OfType<Button>().Single(button => button.Name == "AddRuleRequestHeaderButton");
        Assert.Same(shell.Workspace.AddHttpRequestHeaderCommand, addRequestHeader.Command);
        addRequestHeader.Command!.Execute(addRequestHeader.CommandParameter);
        Dispatcher.UIThread.RunJobs();
        StudioHttpMatchValueViewModel addedRequestHeader = selected.RequestHeaders[^1];
        window.GetVisualDescendants().OfType<TextBox>().Single(textBox => textBox.Name == "RuleRequestHeaderNameEditor" && ReferenceEquals(textBox.DataContext, addedRequestHeader)).Text = "x-client";
        window.GetVisualDescendants().OfType<TextBox>().Single(textBox => textBox.Name == "RuleRequestHeaderValueEditor" && ReferenceEquals(textBox.DataContext, addedRequestHeader)).Text = "studio";
        Button addRequestQuery = window.GetVisualDescendants().OfType<Button>().Single(button => button.Name == "AddRuleRequestQueryButton");
        Assert.Same(shell.Workspace.AddHttpRequestQueryCommand, addRequestQuery.Command);
        addRequestQuery.Command!.Execute(addRequestQuery.CommandParameter);
        Dispatcher.UIThread.RunJobs();
        StudioHttpMatchValueViewModel addedRequestQuery = selected.RequestQuery[^1];
        window.GetVisualDescendants().OfType<TextBox>().Single(textBox => textBox.Name == "RuleRequestQueryNameEditor" && ReferenceEquals(textBox.DataContext, addedRequestQuery)).Text = "mode";
        window.GetVisualDescendants().OfType<TextBox>().Single(textBox => textBox.Name == "RuleRequestQueryValueEditor" && ReferenceEquals(textBox.DataContext, addedRequestQuery)).Text = "fast";
        Button addBodyCondition = window.GetVisualDescendants().OfType<Button>().Single(button => button.Name == "AddRuleBodyConditionButton");
        Assert.Same(shell.Workspace.AddHttpBodyConditionCommand, addBodyCondition.Command);
        addBodyCondition.Command!.Execute(addBodyCondition.CommandParameter);
        Dispatcher.UIThread.RunJobs();
        StudioHttpBodyConditionViewModel addedBodyCondition = Assert.Single(selected.BodyConditions);
        window.GetVisualDescendants().OfType<TextBox>().Single(textBox => textBox.Name == "RuleBodyConditionPathEditor" && ReferenceEquals(textBox.DataContext, addedBodyCondition)).Text = "$.ready";
        ComboBox bodyConditionOperation = window.GetVisualDescendants().OfType<ComboBox>().Single(comboBox => comboBox.Name == "RuleBodyConditionOperationSelector" && ReferenceEquals(comboBox.DataContext, addedBodyCondition));
        Assert.Equal(addedBodyCondition.Operations, bodyConditionOperation.ItemsSource);
        bodyConditionOperation.SelectedItem = "equals";
        window.GetVisualDescendants().OfType<TextBox>().Single(textBox => textBox.Name == "RuleBodyConditionValueEditor" && ReferenceEquals(textBox.DataContext, addedBodyCondition)).Text = "true";
        using (JsonDocument graphicalHttpMatch = JsonDocument.Parse(shell.Workspace.ProfileJson))
        {
            JsonElement savedMatch = graphicalHttpMatch.RootElement.GetProperty("rules").EnumerateArray()
                .Single(item => item.GetProperty("id").GetString() == selected.Id).GetProperty("match");
            Assert.Equal("application/json", savedMatch.GetProperty("contentType").GetString());
            Assert.Equal("studio", savedMatch.GetProperty("headers").GetProperty("x-client").GetString());
            Assert.Equal("fast", savedMatch.GetProperty("query").GetProperty("mode").GetString());
            Assert.Equal("$.ready", savedMatch.GetProperty("body")[0].GetProperty("jsonPath").GetString());
            Assert.True(savedMatch.GetProperty("body")[0].GetProperty("value").GetBoolean());
        }
        string validHttpMatchProfile = shell.Workspace.ProfileJson;
        addRequestHeader.Command!.Execute(addRequestHeader.CommandParameter);
        Dispatcher.UIThread.RunJobs();
        StudioHttpMatchValueViewModel duplicateRequestHeader = selected.RequestHeaders[^1];
        window.GetVisualDescendants().OfType<TextBox>().Single(textBox => textBox.Name == "RuleRequestHeaderNameEditor" && ReferenceEquals(textBox.DataContext, duplicateRequestHeader)).Text = "x-mode";
        window.GetVisualDescendants().OfType<TextBox>().Single(textBox => textBox.Name == "RuleRequestHeaderValueEditor" && ReferenceEquals(textBox.DataContext, duplicateRequestHeader)).Text = "duplicate";
        Assert.Contains("duplicated", shell.Workspace.RuleDesignerStatus, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(validHttpMatchProfile, shell.Workspace.ProfileJson);
        Button removeDuplicateRequestHeader = window.GetVisualDescendants().OfType<Button>()
            .Single(button => button.Name == "RemoveRuleRequestHeaderButton" && ReferenceEquals(button.CommandParameter, duplicateRequestHeader));
        Assert.Same(shell.Workspace.RemoveHttpRequestHeaderCommand, removeDuplicateRequestHeader.Command);
        removeDuplicateRequestHeader.Command!.Execute(removeDuplicateRequestHeader.CommandParameter);
        Dispatcher.UIThread.RunJobs();
        Assert.DoesNotContain(duplicateRequestHeader, selected.RequestHeaders);
        Assert.Equal(validHttpMatchProfile, shell.Workspace.ProfileJson);
        CheckBox ruleEnabled = window.GetVisualDescendants().OfType<CheckBox>().Single(checkBox => checkBox.Name == "RuleEnabledCheckBox");
        Assert.Same(selected, shell.Workspace.SelectedRule);
        Assert.True(ruleEnabled.IsChecked);
        ruleEnabled.IsChecked = false;
        Assert.False(selected.IsEnabled);
        using (JsonDocument disabledRuleProfile = JsonDocument.Parse(shell.Workspace.ProfileJson))
            Assert.False(disabledRuleProfile.RootElement.GetProperty("rules").EnumerateArray().Single(item => item.GetProperty("id").GetString() == selected.Id).GetProperty("enabled").GetBoolean());
        ruleEnabled.IsChecked = true;
        Assert.True(selected.IsEnabled);
        global::Avalonia.Controls.Expander defaultResponseExpander = window.GetVisualDescendants().OfType<global::Avalonia.Controls.Expander>()
            .Single(expander => Equals(expander.Header, "Default response"));
        Assert.False(defaultResponseExpander.IsExpanded);
        defaultResponseExpander.IsExpanded = true;
        Dispatcher.UIThread.RunJobs();
        CheckBox configureDefaultResponse = window.GetVisualDescendants().OfType<CheckBox>().Single(checkBox => checkBox.Name == "ConfigureDefaultResponseCheckBox");
        Assert.True(configureDefaultResponse.IsChecked);
        Assert.Equal("binary", shell.Workspace.DefaultResponseFormat);
        Assert.Equal("15", shell.Workspace.DefaultResponseValue);
        Assert.True(window.GetVisualDescendants().OfType<Grid>().Single(grid => grid.Name == "DefaultResponseBinaryFields").IsVisible);
        Assert.False(window.GetVisualDescendants().OfType<StackPanel>().Single(panel => panel.Name == "DefaultResponseJsonFields").IsVisible);
        configureDefaultResponse.IsChecked = false;
        Assert.False(shell.Workspace.HasDefaultResponse);
        using (JsonDocument removedDefaultResponse = JsonDocument.Parse(shell.Workspace.ProfileJson))
            Assert.False(removedDefaultResponse.RootElement.TryGetProperty("defaultResponse", out _));
        configureDefaultResponse.IsChecked = true;
        Assert.True(shell.Workspace.HasDefaultResponse);
        ComboBox defaultResponseFormat = window.GetVisualDescendants().OfType<ComboBox>().Single(comboBox => comboBox.Name == "DefaultResponseFormatSelector");
        Assert.Equal(shell.Workspace.RuleResponseFormats, defaultResponseFormat.ItemsSource);
        defaultResponseFormat.SelectedItem = "json";
        Dispatcher.UIThread.RunJobs();
        Assert.True(window.GetVisualDescendants().OfType<StackPanel>().Single(panel => panel.Name == "DefaultResponseJsonFields").IsVisible);
        Assert.False(window.GetVisualDescendants().OfType<Grid>().Single(grid => grid.Name == "DefaultResponseBinaryFields").IsVisible);
        shell.Workspace.DefaultResponseStatusCode = 418;
        shell.Workspace.DefaultResponseContentType = "application/json";
        shell.Workspace.DefaultResponseBodyIsJson = true;
        shell.Workspace.DefaultResponseBody = "{\"fallback\":true}";
        shell.Workspace.DefaultResponseDelayMs = 12;
        using (JsonDocument defaultResponseProfile = JsonDocument.Parse(shell.Workspace.ProfileJson))
        {
            JsonElement fallback = defaultResponseProfile.RootElement.GetProperty("defaultResponse");
            Assert.Equal(418, fallback.GetProperty("statusCode").GetInt32());
            Assert.True(fallback.GetProperty("body").GetProperty("fallback").GetBoolean());
            Assert.Equal(12, fallback.GetProperty("delayMs").GetInt32());
        }
        string validDefaultProfile = shell.Workspace.ProfileJson;
        shell.Workspace.DefaultResponseBody = "{\"fallback\":";
        Assert.True(shell.Workspace.HasInvalidDefaultResponseBody);
        Assert.True(window.GetVisualDescendants().OfType<TextBlock>().Single(block => block.Name == "DefaultResponseBodyValidation").IsVisible);
        Assert.Equal(validDefaultProfile, shell.Workspace.ProfileJson);
        shell.Workspace.DefaultResponseBody = "{\"fallback\":true}";
        Assert.False(shell.Workspace.HasInvalidDefaultResponseBody);
        selected.ResponseJson = "{\"statusCode\":204}";
        selected.ResponseStatusCode = 202;
        selected.ResponseContentType = "text/plain";
        selected.ResponseBody = "Accepted";
        selected.ResponseDelayMs = 25;
        Button addRuleResponseHeader = window.GetVisualDescendants().OfType<Button>().Single(button => button.Name == "AddRuleResponseHeaderButton");
        Assert.Same(shell.Workspace.AddHttpResponseHeaderCommand, addRuleResponseHeader.Command);
        addRuleResponseHeader.Command!.Execute(addRuleResponseHeader.CommandParameter);
        StudioHttpResponseHeaderViewModel responseHeader = Assert.Single(selected.ResponseHeaders);
        responseHeader.Name = "x-avalonia-result";
        responseHeader.Value = "accepted";
        Dispatcher.UIThread.RunJobs();
        using (JsonDocument jsonResponse = JsonDocument.Parse(selected.ResponseJson))
        {
            Assert.Equal(202, jsonResponse.RootElement.GetProperty("statusCode").GetInt32());
            Assert.Equal("text/plain", jsonResponse.RootElement.GetProperty("contentType").GetString());
            Assert.Equal("Accepted", jsonResponse.RootElement.GetProperty("body").GetString());
            Assert.Equal(25, jsonResponse.RootElement.GetProperty("delayMs").GetInt32());
        }
        Button removeRuleResponseHeader = window.GetVisualDescendants().OfType<Button>().Single(button => button.Name == "RemoveRuleResponseHeaderButton");
        Assert.Same(responseHeader, removeRuleResponseHeader.CommandParameter);
        Assert.Same(shell.Workspace.RemoveHttpResponseHeaderCommand, removeRuleResponseHeader.Command);
        using (JsonDocument profileWithResponseHeader = JsonDocument.Parse(shell.Workspace.ProfileJson))
        {
            JsonElement savedJsonResponse = profileWithResponseHeader.RootElement.GetProperty("rules").EnumerateArray()
                .Single(item => item.GetProperty("id").GetString() == selected.Id).GetProperty("response");
            Assert.Equal("accepted", savedJsonResponse.GetProperty("headers").GetProperty("x-avalonia-result").GetString());
        }
        CheckBox jsonBodyToggle = window.GetVisualDescendants().OfType<CheckBox>().Single(checkBox => checkBox.Name == "RuleResponseBodyIsJsonCheckBox");
        Assert.Equal(selected.ResponseBodyIsJson, jsonBodyToggle.IsChecked);
        jsonBodyToggle.IsChecked = true;
        selected.ResponseBody = "{\"accepted\":true}";
        Assert.True(selected.IsResponseBodyValid);
        using (JsonDocument structuredResponseBody = JsonDocument.Parse(selected.ResponseJson))
            Assert.True(structuredResponseBody.RootElement.GetProperty("body").GetProperty("accepted").GetBoolean());
        string lastValidResponse = selected.ResponseJson;
        string lastValidProfile = shell.Workspace.ProfileJson;
        selected.ResponseBody = "{\"accepted\":";
        Assert.False(selected.IsResponseBodyValid);
        Assert.True(window.GetVisualDescendants().OfType<TextBlock>().Single(block => block.Name == "RuleResponseBodyValidation").IsVisible);
        Assert.Equal(lastValidResponse, selected.ResponseJson);
        Assert.Equal(lastValidProfile, shell.Workspace.ProfileJson);
        selected.ResponseBody = "{\"accepted\":true}";
        Assert.False(window.GetVisualDescendants().OfType<TextBlock>().Single(block => block.Name == "RuleResponseBodyValidation").IsVisible);
        selected.ResponseFormat = "binary";
        selected.ResponseEncoding = "hex";
        selected.ResponseValue = "0A 0B";
        selected.ResponseDelayMs = 75;
        selected.ApplyFraming = false;
        ComboBox transitionSelector = window.GetVisualDescendants().OfType<ComboBox>().Single(comboBox => comboBox.Name == "RuleTransitionStateSelector");
        Assert.Equal(shell.Workspace.RuleTransitionStateOptions, transitionSelector.ItemsSource);
        transitionSelector.SelectedItem = "Enabled";
        Assert.Equal("Enabled", selected.TransitionTo);
        transitionSelector.SelectedItem = string.Empty;
        Assert.Empty(selected.TransitionTo);
        transitionSelector.SelectedItem = "Enabled";
        Assert.Equal("Enabled", selected.TransitionTo);
        Dispatcher.UIThread.RunJobs();
        global::Avalonia.Controls.Expander ruleOptions = window.GetVisualDescendants().OfType<global::Avalonia.Controls.Expander>()
            .Single(expander => Equals(expander.Header, "Conditions and actions"));
        ruleOptions.IsExpanded = true;
        Dispatcher.UIThread.RunJobs();
        Assert.False(window.GetVisualDescendants().OfType<StackPanel>().Single(panel => panel.Name == "JsonResponseFields").IsVisible);
        Assert.True(window.GetVisualDescendants().OfType<Grid>().Single(grid => grid.Name == "BinaryResponseFields").IsVisible);
        Button addCondition = window.GetVisualDescendants().OfType<Button>().Single(button => button.Name == "AddRuleConditionButton");
        addCondition.Command!.Execute(addCondition.CommandParameter);
        StudioRuleConditionViewModel selectedCondition = selected.Conditions[0];
        Dispatcher.UIThread.RunJobs();
        ComboBox conditionKindSelector = window.GetVisualDescendants().OfType<ComboBox>().Single(comboBox => comboBox.Name == "RuleConditionKindSelector" && ReferenceEquals(comboBox.DataContext, selectedCondition));
        Assert.Equal(selectedCondition.Kinds, conditionKindSelector.ItemsSource);
        conditionKindSelector.SelectedItem = "state";
        Assert.False(selectedCondition.IsVariableCondition);
        ComboBox stateNameSelector = window.GetVisualDescendants().OfType<ComboBox>().Single(comboBox => comboBox.Name == "RuleStateConditionNameSelector" && ReferenceEquals(comboBox.DataContext, selectedCondition));
        Assert.Equal(shell.Workspace.BehaviorStateNames, stateNameSelector.ItemsSource);
        stateNameSelector.SelectedItem = "Disabled";
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("Disabled", selectedCondition.Name);
        Assert.Equal("Disabled", stateNameSelector.SelectedItem);
        ComboBox conditionOperationSelector = window.GetVisualDescendants().OfType<ComboBox>().Single(comboBox => comboBox.Name == "RuleConditionOperationSelector" && ReferenceEquals(comboBox.DataContext, selectedCondition));
        Assert.Equal(selectedCondition.Operations, conditionOperationSelector.ItemsSource);
        Assert.False(conditionOperationSelector.IsVisible);
        selected.Conditions[0].Name = "Disabled";
        Button addAction = window.GetVisualDescendants().OfType<Button>().Single(button => button.Name == "AddRuleActionButton");
        addAction.Command!.Execute(addAction.CommandParameter);
        Dispatcher.UIThread.RunJobs();
        StudioRuleActionViewModel selectedRuleAction = selected.Actions[0];
        ComboBox ruleActionTypeSelector = window.GetVisualDescendants().OfType<ComboBox>()
            .Single(comboBox => comboBox.Name == "RuleActionTypeSelector" && ReferenceEquals(comboBox.DataContext, selectedRuleAction));
        Assert.Contains("setVariable", Assert.IsAssignableFrom<IReadOnlyList<string>>(ruleActionTypeSelector.ItemsSource));
        ruleActionTypeSelector.SelectedItem = "setVariable";
        ComboBox ruleActionVariableSelector = window.GetVisualDescendants().OfType<ComboBox>()
            .Single(comboBox => comboBox.Name == "RuleActionVariableSelector" && ReferenceEquals(comboBox.DataContext, selectedRuleAction));
        Assert.Equal(shell.Workspace.BehaviorVariableNames, ruleActionVariableSelector.ItemsSource);
        ruleActionVariableSelector.SelectedItem = "totalAccepted";
        Assert.Equal("totalAccepted", selectedRuleAction.Variable);
        ruleActionTypeSelector.SelectedItem = "send";
        Dispatcher.UIThread.RunJobs();
        ComboBox sendEncodingSelector = window.GetVisualDescendants().OfType<ComboBox>()
            .Single(comboBox => comboBox.Name == "RuleActionEncodingSelector" && ReferenceEquals(comboBox.DataContext, selectedRuleAction));
        Assert.True(sendEncodingSelector.IsVisible);
        Assert.Equal(new[] { "hex", "ascii", "utf8", "base64" }, sendEncodingSelector.ItemsSource);
        sendEncodingSelector.SelectedItem = "utf8";
        selectedRuleAction.ValueJson = "\"ACK\"";
        using (JsonDocument sendActionProfile = JsonDocument.Parse(shell.Workspace.ProfileJson))
        {
            JsonElement savedSendAction = sendActionProfile.RootElement.GetProperty("rules").EnumerateArray()
                .Single(item => item.GetProperty("id").GetString() == selected.Id).GetProperty("actions")[0];
            Assert.Equal("send", savedSendAction.GetProperty("type").GetString());
            Assert.Equal("utf8", savedSendAction.GetProperty("encoding").GetString());
            Assert.Equal("ACK", savedSendAction.GetProperty("value").GetString());
        }
        ruleActionTypeSelector.SelectedItem = "callback";
        Dispatcher.UIThread.RunJobs();
        TextBox callbackTargetEditor = window.GetVisualDescendants().OfType<TextBox>()
            .Single(textBox => ReferenceEquals(textBox.DataContext, selectedRuleAction) && textBox.PlaceholderText == "Callback target");
        Assert.True(callbackTargetEditor.IsVisible);
        callbackTargetEditor.Text = "diagnostics.callback";
        using (JsonDocument callbackActionProfile = JsonDocument.Parse(shell.Workspace.ProfileJson))
        {
            JsonElement savedCallbackAction = callbackActionProfile.RootElement.GetProperty("rules").EnumerateArray()
                .Single(item => item.GetProperty("id").GetString() == selected.Id).GetProperty("actions")[0];
            Assert.Equal("callback", savedCallbackAction.GetProperty("type").GetString());
            Assert.Equal("diagnostics.callback", savedCallbackAction.GetProperty("target").GetString());
        }
        ruleActionTypeSelector.SelectedItem = "script";
        Dispatcher.UIThread.RunJobs();
        TextBox scriptExpressionEditor = window.GetVisualDescendants().OfType<TextBox>()
            .Single(textBox => ReferenceEquals(textBox.DataContext, selectedRuleAction) && textBox.PlaceholderText == "Script expression");
        Assert.True(scriptExpressionEditor.IsVisible);
        scriptExpressionEditor.Text = "simukitContext.variables.totalAccepted + 1";
        Assert.True(ruleActionVariableSelector.IsVisible);
        using (JsonDocument scriptActionProfile = JsonDocument.Parse(shell.Workspace.ProfileJson))
        {
            JsonElement savedScriptAction = scriptActionProfile.RootElement.GetProperty("rules").EnumerateArray()
                .Single(item => item.GetProperty("id").GetString() == selected.Id).GetProperty("actions")[0];
            Assert.Equal("script", savedScriptAction.GetProperty("type").GetString());
            Assert.Equal("totalAccepted", savedScriptAction.GetProperty("variable").GetString());
            Assert.Equal("simukitContext.variables.totalAccepted + 1", savedScriptAction.GetProperty("expression").GetString());
        }
        ruleActionTypeSelector.SelectedItem = "setVariable";
        Dispatcher.UIThread.RunJobs();
        selectedRuleAction.ValueJson = "1";
        selected.Actions[0].ValueJson = "1";
        shell.Workspace.AddRuleConditionCommand.Execute(null);
        StudioRuleConditionViewModel variableCondition = selected.Conditions[1];
        Assert.True(variableCondition.IsVariableCondition);
        Dispatcher.UIThread.RunJobs();
        Assert.True(window.GetVisualDescendants().OfType<ComboBox>().Single(comboBox => comboBox.Name == "RuleConditionOperationSelector" && ReferenceEquals(comboBox.DataContext, variableCondition)).IsVisible);
        ComboBox variableNameSelector = window.GetVisualDescendants().OfType<ComboBox>().Single(comboBox => comboBox.Name == "RuleVariableConditionNameSelector" && ReferenceEquals(comboBox.DataContext, variableCondition));
        Assert.Equal(shell.Workspace.BehaviorVariableNames, variableNameSelector.ItemsSource);
        variableNameSelector.SelectedItem = "totalAccepted";
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("totalAccepted", variableCondition.Name);
        Assert.Equal("totalAccepted", variableNameSelector.SelectedItem);
        shell.Workspace.AddRuleActionCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        StudioRuleActionViewModel stateAction = selected.Actions[1];
        ComboBox stateActionType = window.GetVisualDescendants().OfType<ComboBox>()
            .Single(comboBox => comboBox.Name == "RuleActionTypeSelector" && ReferenceEquals(comboBox.DataContext, stateAction));
        stateActionType.SelectedItem = "setState";
        Dispatcher.UIThread.RunJobs();
        ComboBox stateActionTarget = window.GetVisualDescendants().OfType<ComboBox>()
            .Single(comboBox => comboBox.Name == "RuleActionStateSelector" && ReferenceEquals(comboBox.DataContext, stateAction));
        Assert.Equal(shell.Workspace.BehaviorStateNames, stateActionTarget.ItemsSource);
        stateActionTarget.SelectedItem = "Jammed";
        Assert.Equal("Jammed", stateAction.StateName);
        using (JsonDocument stateActionProfile = JsonDocument.Parse(shell.Workspace.ProfileJson))
        {
            JsonElement savedStateAction = stateActionProfile.RootElement.GetProperty("rules").EnumerateArray()
                .Single(item => item.GetProperty("id").GetString() == selected.Id).GetProperty("actions")[1];
            Assert.Equal("setState", savedStateAction.GetProperty("type").GetString());
            Assert.Equal("Jammed", savedStateAction.GetProperty("value").GetString());
        }
        Assert.False(window.GetVisualDescendants().OfType<ComboBox>().Single(comboBox => comboBox.Name == "RuleActionVariableSelector" && ReferenceEquals(comboBox.DataContext, stateAction)).IsVisible);
        Button removeCondition = window.GetVisualDescendants().OfType<Button>().Last(button => button.Name == "RemoveRuleConditionButton");
        Assert.Same(shell.Workspace.SelectedRule!.Conditions[1], removeCondition.CommandParameter);
        removeCondition.Command!.Execute(removeCondition.CommandParameter);
        Button removeAction = window.GetVisualDescendants().OfType<Button>().Last(button => button.Name == "RemoveRuleActionButton");
        Assert.Same(shell.Workspace.SelectedRule.Actions[1], removeAction.CommandParameter);
        removeAction.Command!.Execute(removeAction.CommandParameter);
        Assert.Single(shell.Workspace.SelectedRule.Conditions);
        Assert.Single(shell.Workspace.SelectedRule.Actions);
        Assert.Equal("setVariable", shell.Workspace.SelectedRule.Actions[0].Type);
        Assert.Equal("totalAccepted", shell.Workspace.SelectedRule.Actions[0].Variable);
        Dispatcher.UIThread.RunJobs();
        using JsonDocument profile = JsonDocument.Parse(shell.Workspace.ProfileJson);
        JsonElement rule = profile.RootElement.GetProperty("rules").EnumerateArray()
            .Single(item => item.GetProperty("id").GetString() == "avalonia-rule-check");
        Assert.Equal("GET", rule.GetProperty("match").GetProperty("method").GetString());
        Assert.Equal("/health", rule.GetProperty("match").GetProperty("path").GetString());
        Assert.Equal("hex", rule.GetProperty("response").GetProperty("encoding").GetString());
        Assert.Equal("0A 0B", rule.GetProperty("response").GetProperty("value").GetString());
        Assert.Equal(75, rule.GetProperty("response").GetProperty("delayMs").GetInt32());
        Assert.Equal("Enabled", rule.GetProperty("transitionTo").GetString());
        Assert.False(rule.GetProperty("response").GetProperty("applyFraming").GetBoolean());
        Assert.Equal("Disabled", rule.GetProperty("conditions")[0].GetProperty("state").GetString());
        Assert.Equal("totalAccepted", rule.GetProperty("actions")[0].GetProperty("variable").GetString());

        Button runPreview = window.GetVisualDescendants().OfType<Button>().Single(button => button.Name == "RunRulePreviewButton");
        Assert.Same(shell.Workspace.RunRulePreviewCommand, runPreview.Command);
        global::Avalonia.Controls.Expander sampleRequestExpander = window.GetVisualDescendants().OfType<global::Avalonia.Controls.Expander>()
            .Single(expander => expander.Name == "RulePreviewSampleExpander");
        Assert.False(sampleRequestExpander.IsExpanded);
        sampleRequestExpander.IsExpanded = true;
        Dispatcher.UIThread.RunJobs();
        Assert.True(window.GetVisualDescendants().OfType<TextBox>().Single(textBox => textBox.Name == "RulePreviewMethodEditor").IsVisible);
        Assert.True(window.GetVisualDescendants().OfType<TextBox>().Single(textBox => textBox.Name == "RulePreviewPathEditor").IsVisible);
        Button headerRunPreview = window.GetVisualDescendants().OfType<Button>().Single(button => button.Name == "RunRulePreviewHeaderButton");
        Assert.Same(shell.Workspace.RunRulePreviewCommand, headerRunPreview.Command);
        shell.Workspace.RulePreviewMethod = "GET";
        shell.Workspace.RulePreviewPath = "/health";
        shell.Workspace.RulePreviewPayloadJson = "{\"ready\":true}";
        shell.Workspace.RulePreviewContentType = "application/json";
        shell.Workspace.RulePreviewState = "Disabled";
        shell.Workspace.RulePreviewHeadersJson = "{\"x-mode\":\"safe\",\"x-client\":\"studio\"}";
        shell.Workspace.RulePreviewQueryJson = "{\"version\":\"1\",\"mode\":\"fast\"}";
        PumpUntilComplete(((CommunityToolkit.Mvvm.Input.IAsyncRelayCommand)headerRunPreview.Command!).ExecuteAsync(null));
        Assert.True(shell.Workspace.RulePreviewStatus.Contains("Rule matched", StringComparison.Ordinal), shell.Workspace.RulePreviewStatus);
        Assert.Contains("Response HEX: 0A0B", shell.Workspace.RulePreviewStatus, StringComparison.Ordinal);
        shell.Workspace.RulePreviewHeadersJson = "{\"x-mode\":\"wrong\"}";
        PumpUntilComplete(shell.Workspace.RunRulePreviewCommand.ExecuteAsync(null));
        Assert.Contains("No rule matched", shell.Workspace.RulePreviewStatus, StringComparison.Ordinal);
        shell.Workspace.RulePreviewPath = "/not-found";
        shell.Workspace.RulePreviewHeadersJson = "{\"x-mode\":\"safe\"}";
        PumpUntilComplete(shell.Workspace.RunRulePreviewCommand.ExecuteAsync(null));
        Assert.Contains("No rule matched", shell.Workspace.RulePreviewStatus, StringComparison.Ordinal);
        Assert.Contains("Response HEX:", shell.Workspace.RulePreviewStatus, StringComparison.Ordinal);
        shell.Workspace.RulePreviewPath = "/health";
        shell.Workspace.RulePreviewHeadersJson = "{\"x-mode\":\"safe\",\"x-client\":\"studio\"}";
        PumpUntilComplete(shell.Workspace.RunRulePreviewCommand.ExecuteAsync(null));
        Assert.Contains("Rule matched", shell.Workspace.RulePreviewStatus, StringComparison.Ordinal);

        selected.ResponseFormat = "json";
        defaultResponseExpander.IsExpanded = false;
        sampleRequestExpander.IsExpanded = false;
        httpConstraintsExpander.IsExpanded = false;
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        using global::Avalonia.Media.Imaging.WriteableBitmap frame = window.CaptureRenderedFrame() ??
            throw new InvalidOperationException("The production Rules & Responses route did not produce a rendered frame.");
        Assert.Equal(new PixelSize(1536, 1024), frame.PixelSize);
        string output = Path.Combine(FindRepositoryRoot(), "docs", "studio", "avalonia-migration", "screenshots", "rules-designer-headless.png");
        Directory.CreateDirectory(Path.GetDirectoryName(output)!);
        frame.Save(output, global::Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
        window.Close();
    }

    /// <summary>Exercises the production State Machines route and captures its graphical profile editor.</summary>
    [AvaloniaFact]
    public async Task ProductionStateDesignerCreatesStateAndTransitionThroughGraphicalRoute()
    {
        using IHost host = StudioComposition.CreateHost();
        await host.StartAsync().ConfigureAwait(true);
        EnsureHeadlessPlatform();
        StudioShellViewModel shell = host.Services.GetRequiredService<StudioShellViewModel>();
        string workspace = Path.Combine(FindRepositoryRoot(), "profiles", "simulator.json");
        PumpUntilComplete(shell.Workspace.LoadAsync(workspace));
        shell.Workspace.SelectedProfile = shell.Workspace.Profiles.First(profile => profile.Reference == "cash-acceptor.json");
        shell.SelectModuleCommand.Execute("states");

        MainWindow window = new(shell) { Width = 1536, Height = 1024 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        Assert.True(shell.IsStateDesignerSelected);
        Assert.NotEmpty(shell.Workspace.BehaviorStates);
        TextBox randomSeedEditor = Assert.IsType<TextBox>(window.GetVisualDescendants().Single(control => control.Name == "BehaviorRandomSeedEditor"));
        Assert.Equal("15111065706836454659", randomSeedEditor.Text);
        Point randomSeedPosition = randomSeedEditor.TranslatePoint(new Point(0, 0), window) ??
            throw new InvalidOperationException("Could not locate the graphical behavior seed editor in the production window.");
        Assert.InRange(randomSeedPosition.Y + randomSeedEditor.Bounds.Height, 0, window.Height);
        randomSeedEditor.Text = "42";
        Dispatcher.UIThread.RunJobs();
        using (JsonDocument seedProfile = JsonDocument.Parse(shell.Workspace.ProfileJson))
            Assert.Equal(42UL, seedProfile.RootElement.GetProperty("behavior").GetProperty("randomSeed").GetUInt64());
        randomSeedEditor.Text = "15111065706836454659";
        Dispatcher.UIThread.RunJobs();
        Assert.Contains(window.GetVisualDescendants().OfType<Border>(), border => border.DataContext is StudioBehaviorStateViewModel);
        StudioBehaviorVariableViewModel totalAccepted = shell.Workspace.BehaviorVariables.Single(variable => variable.Name == "totalAccepted");
        ComboBox variableType = window.GetVisualDescendants().OfType<ComboBox>().Single(comboBox => comboBox.Name == "BehaviorVariableType" && ReferenceEquals(comboBox.DataContext, totalAccepted));
        Assert.Equal(totalAccepted.DataTypes, variableType.ItemsSource);
        Assert.Equal(totalAccepted.DataType, variableType.SelectedItem);
        StudioBehaviorVariableViewModel banknoteCount = shell.Workspace.BehaviorVariables.Single(variable => variable.Name == "banknoteCount");
        Button deleteReferencedVariable = window.GetVisualDescendants().OfType<Button>().Single(button => button.Name == "DeleteBehaviorVariableRowButton" && ReferenceEquals(button.CommandParameter, banknoteCount));
        Assert.Same(shell.Workspace.DeleteBehaviorVariableCommand, deleteReferencedVariable.Command);
        deleteReferencedVariable.Command!.Execute(deleteReferencedVariable.CommandParameter);
        Assert.Contains(banknoteCount, shell.Workspace.BehaviorVariables);
        Assert.Contains("references", shell.Workspace.BehaviorDesignerStatus, StringComparison.OrdinalIgnoreCase);
        shell.Workspace.AddBehaviorVariableCommand.Execute(null);
        StudioBehaviorVariableViewModel disposableVariable = Assert.IsType<StudioBehaviorVariableViewModel>(shell.Workspace.SelectedBehaviorVariable);
        Dispatcher.UIThread.RunJobs();
        Button deleteNewVariable = window.GetVisualDescendants().OfType<Button>().Single(button => button.Name == "DeleteBehaviorVariableRowButton" && ReferenceEquals(button.CommandParameter, disposableVariable));
        deleteNewVariable.Command!.Execute(disposableVariable);
        Assert.DoesNotContain(disposableVariable, shell.Workspace.BehaviorVariables);
        Canvas diagram = Assert.IsType<Canvas>(window.GetVisualDescendants().OfType<Canvas>().Single(canvas => canvas.Name == "StateDiagramCanvas"));
        Assert.Equal(shell.Workspace.BehaviorStates.Count + shell.Workspace.StateTransitions.Count, diagram.Children.Count);
        Button zoomIn = window.GetVisualDescendants().OfType<Button>().Single(button => button.Name == "ZoomInStateDiagramButton");
        Button zoomOut = window.GetVisualDescendants().OfType<Button>().Single(button => button.Name == "ZoomOutStateDiagramButton");
        Button resetDiagramView = window.GetVisualDescendants().OfType<Button>().Single(button => button.Name == "ResetStateDiagramViewButton");
        zoomIn.RaiseEvent(new global::Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
        TransformGroup diagramTransform = Assert.IsType<TransformGroup>(diagram.RenderTransform);
        Assert.Equal(1.2, Assert.IsType<ScaleTransform>(diagramTransform.Children[0]).ScaleX, 3);
        zoomOut.RaiseEvent(new global::Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        resetDiagramView.RaiseEvent(new global::Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(1, Assert.IsType<ScaleTransform>(Assert.IsType<TransformGroup>(diagram.RenderTransform).Children[0]).ScaleX);

        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        using (global::Avalonia.Media.Imaging.WriteableBitmap frame = window.CaptureRenderedFrame() ??
            throw new InvalidOperationException("The production State Machines route did not produce a rendered frame."))
        {
            Assert.Equal(new PixelSize(1536, 1024), frame.PixelSize);
            string output = Path.Combine(FindRepositoryRoot(), "docs", "studio", "avalonia-migration", "screenshots", "state-designer-headless.png");
            Directory.CreateDirectory(Path.GetDirectoryName(output)!);
            frame.Save(output, global::Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
        }
        using (global::Avalonia.Media.Imaging.WriteableBitmap seedFrame = window.CaptureRenderedFrame() ??
            throw new InvalidOperationException("The production State Machines route did not render its visible seed editor."))
            seedFrame.Save(Path.Combine(FindRepositoryRoot(), "docs", "studio", "avalonia-migration", "screenshots", "state-designer-random-seed-headless.png"),
                global::Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);

        StudioSimulatorEventViewModel eventForActionEdit = shell.Workspace.SimulatorEvents[0];
        shell.Workspace.SelectedSimulatorEvent = eventForActionEdit;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("InsertBanknote", eventForActionEdit.Id);
        Button clearEventRequiredState = window.GetVisualDescendants().OfType<Button>().Single(button => button.Name == "ClearEventRequiredStateButton");
        Assert.Same(shell.Workspace.ClearSimulatorEventRequiredStateCommand, clearEventRequiredState.Command);
        Assert.True(clearEventRequiredState.Command!.CanExecute(null));
        clearEventRequiredState.Command.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.Empty(eventForActionEdit.RequiredState);
        Assert.False(clearEventRequiredState.Command.CanExecute(null));
        using (JsonDocument anyStateEvent = JsonDocument.Parse(shell.Workspace.ProfileJson))
        {
            JsonElement savedEvent = anyStateEvent.RootElement.GetProperty("events").EnumerateArray().Single(item => item.GetProperty("id").GetString() == eventForActionEdit.Id);
            Assert.False(savedEvent.TryGetProperty("requiredState", out _));
        }
        eventForActionEdit.RequiredState = "Enabled";
        Dispatcher.UIThread.RunJobs();
        Assert.True(clearEventRequiredState.Command.CanExecute(null));
        Assert.Single(eventForActionEdit.Parameters);
        JsonObject parameterJson = JsonNode.Parse(eventForActionEdit.ParametersJson)!.AsObject();
        parameterJson["denomination"]!["vendorExtension"] = "preserved";
        eventForActionEdit.ParametersJson = parameterJson.ToJsonString();
        StudioEventParameterViewModel denomination = Assert.Single(eventForActionEdit.Parameters);
        Assert.Equal("denomination", denomination.Name);
        Assert.Equal("integer", denomination.DataType);
        Assert.Contains("vendorExtension", denomination.Original.ToJsonString(), StringComparison.Ordinal);
        Assert.Equal(["string", "integer", "number", "boolean"], denomination.DataTypes);
        Assert.Equal(["5", "10", "20", "50", "100", "200"], denomination.AllowedValueOptions.Select(option => option.Text));
        denomination.DataType = "number";
        Assert.Equal("number", denomination.DataType);
        denomination.AllowedValuesJson = "[5,10,20,50,100,200,500]";
        Assert.True(denomination.HasAllowedValues);
        denomination.HasAllowedValues = false;
        Assert.False(denomination.HasAllowedValues);
        using (JsonDocument unrestrictedParameter = JsonDocument.Parse(eventForActionEdit.ParametersJson))
            Assert.False(unrestrictedParameter.RootElement.GetProperty("denomination").TryGetProperty("allowedValues", out _));
        denomination.HasAllowedValues = true;
        Assert.True(denomination.HasAllowedValues);
        JsonObject synchronizedParameter = JsonNode.Parse(eventForActionEdit.ParametersJson)!.AsObject();
        Assert.Equal("number", synchronizedParameter["denomination"]!["type"]!.GetValue<string>());
        Assert.Equal("preserved", synchronizedParameter["denomination"]!["vendorExtension"]!.GetValue<string>());
        Assert.Contains("500", synchronizedParameter["denomination"]!["allowedValues"]!.ToJsonString(), StringComparison.Ordinal);
        denomination.AddAllowedValueCommand.Execute(null);
        StudioEventAllowedValueViewModel additionalAllowedValue = denomination.AllowedValueOptions[^1];
        Dispatcher.UIThread.RunJobs();
        Button addAllowedValue = window.GetVisualDescendants().OfType<Button>().Single(button => button.Name == "AddAllowedEventValueButton");
        Assert.Same(denomination.AddAllowedValueCommand, addAllowedValue.Command);
        Button removeAllowedValue = window.GetVisualDescendants().OfType<Button>().Single(button => button.Name == "RemoveAllowedEventValueButton" && ReferenceEquals(button.CommandParameter, additionalAllowedValue));
        Assert.Same(denomination.RemoveAllowedValueCommand, removeAllowedValue.Command);
        string lastValidAllowedValuesJson = denomination.AllowedValuesJson;
        additionalAllowedValue.Text = "invalid";
        Assert.Contains("valid number", denomination.AllowedValuesStatus, StringComparison.Ordinal);
        Assert.Equal(lastValidAllowedValuesJson, denomination.AllowedValuesJson);
        additionalAllowedValue.Text = "750";
        Assert.Empty(denomination.AllowedValuesStatus);
        using (JsonDocument updatedAllowedValues = JsonDocument.Parse(eventForActionEdit.ParametersJson))
        {
            JsonElement allowedValues = updatedAllowedValues.RootElement.GetProperty("denomination").GetProperty("allowedValues");
            Assert.Equal(750, allowedValues[allowedValues.GetArrayLength() - 1].GetInt32());
        }
        denomination.RemoveAllowedValueCommand.Execute(additionalAllowedValue);
        Assert.DoesNotContain("750", eventForActionEdit.ParametersJson, StringComparison.Ordinal);
        Button addEventParameter = window.GetVisualDescendants().OfType<Button>().Single(button => Equals(button.Content, "Add parameter"));
        Assert.Same(shell.Workspace.AddSimulatorEventParameterCommand, addEventParameter.Command);
        addEventParameter.Command!.Execute(addEventParameter.CommandParameter);
        StudioEventParameterViewModel newParameter = eventForActionEdit.Parameters[^1];
        Dispatcher.UIThread.RunJobs();
        Button removeEventParameter = window.GetVisualDescendants().OfType<Button>().Single(button => button.Name == "RemoveSimulatorEventParameterButton" && ReferenceEquals(button.CommandParameter, newParameter));
        Assert.Same(shell.Workspace.RemoveSimulatorEventParameterCommand, removeEventParameter.Command);
        removeEventParameter.Command!.Execute(removeEventParameter.CommandParameter);
        Assert.Single(eventForActionEdit.Parameters);
        Assert.Same(denomination, eventForActionEdit.Parameters[0]);
        StudioRuleActionViewModel sendAction = eventForActionEdit.Actions.Single(action => action.Type == "send");
        Dispatcher.UIThread.RunJobs();
        TextBox sendTargetEditor = window.GetVisualDescendants().OfType<TextBox>().Single(textBox => ReferenceEquals(textBox.DataContext, sendAction) && textBox.PlaceholderText?.Contains("send target", StringComparison.Ordinal) == true);
        sendTargetEditor.Text = "simulator.outbound";
        Dispatcher.UIThread.RunJobs();
        using (JsonDocument targetUpdatedProfile = JsonDocument.Parse(shell.Workspace.ProfileJson))
        {
            JsonElement savedSendAction = targetUpdatedProfile.RootElement.GetProperty("events").EnumerateArray().Single(item => item.GetProperty("id").GetString() == eventForActionEdit.Id)
                .GetProperty("actions").EnumerateArray().Single(item => item.GetProperty("type").GetString() == "send");
            Assert.Equal("simulator.outbound", savedSendAction.GetProperty("target").GetString());
            Assert.Equal("hex", savedSendAction.GetProperty("encoding").GetString());
            Assert.Equal("02 10 ${hex8(parameters.denomination)} 03", savedSendAction.GetProperty("value").GetString());
        }
        sendTargetEditor.Text = string.Empty;
        Dispatcher.UIThread.RunJobs();

        int actionCountBeforeCallback = eventForActionEdit.Actions.Count;
        shell.Workspace.AddSimulatorEventActionCommand.Execute(null);
        StudioRuleActionViewModel callbackAction = eventForActionEdit.Actions[^1];
        Dispatcher.UIThread.RunJobs();
        ComboBox callbackTypeSelector = window.GetVisualDescendants().OfType<ComboBox>()
            .Single(comboBox => comboBox.Name == "SimulatorEventActionTypeSelector" && ReferenceEquals(comboBox.DataContext, callbackAction));
        callbackTypeSelector.SelectedItem = "callback";
        Dispatcher.UIThread.RunJobs();
        window.GetVisualDescendants().OfType<TextBox>().Single(textBox => textBox.Name == "SimulatorEventActionTargetEditor" && ReferenceEquals(textBox.DataContext, callbackAction)).Text = "audit.record";
        window.GetVisualDescendants().OfType<TextBox>().Single(textBox => textBox.Name == "SimulatorEventActionValueEditor" && ReferenceEquals(textBox.DataContext, callbackAction)).Text = "{\"event\":\"insert\"}";
        using (JsonDocument callbackEventProfile = JsonDocument.Parse(shell.Workspace.ProfileJson))
        {
            JsonElement savedCallback = callbackEventProfile.RootElement.GetProperty("events").EnumerateArray()
                .Single(item => item.GetProperty("id").GetString() == eventForActionEdit.Id).GetProperty("actions").EnumerateArray()
                .Single(item => item.GetProperty("type").GetString() == "callback");
            Assert.Equal("audit.record", savedCallback.GetProperty("target").GetString());
            Assert.Equal("insert", savedCallback.GetProperty("body").GetProperty("event").GetString());
        }
        Button removeCallbackAction = window.GetVisualDescendants().OfType<Button>()
            .Single(button => button.Name == "RemoveSimulatorEventActionButton" && ReferenceEquals(button.CommandParameter, callbackAction));
        removeCallbackAction.Command!.Execute(callbackAction);
        Assert.Equal(actionCountBeforeCallback, eventForActionEdit.Actions.Count);

        shell.Workspace.AddSimulatorEventActionCommand.Execute(null);
        StudioRuleActionViewModel scheduledAction = eventForActionEdit.Actions[^1];
        Dispatcher.UIThread.RunJobs();
        ComboBox scheduledTypeSelector = window.GetVisualDescendants().OfType<ComboBox>()
            .Single(comboBox => comboBox.Name == "SimulatorEventActionTypeSelector" && ReferenceEquals(comboBox.DataContext, scheduledAction));
        scheduledTypeSelector.SelectedItem = "scheduleEvent";
        Dispatcher.UIThread.RunJobs();
        Assert.True(window.GetVisualDescendants().OfType<TextBox>()
            .Single(textBox => textBox.Name == "SimulatorEventActionTargetEditor" && ReferenceEquals(textBox.DataContext, scheduledAction)).IsVisible);
        Assert.True(window.GetVisualDescendants().OfType<TextBox>()
            .Single(textBox => textBox.Name == "SimulatorEventActionDelayEditor" && ReferenceEquals(textBox.DataContext, scheduledAction)).IsVisible);
        window.GetVisualDescendants().OfType<TextBox>().Single(textBox => textBox.Name == "SimulatorEventActionTargetEditor" && ReferenceEquals(textBox.DataContext, scheduledAction)).Text = "JamSimulator";
        window.GetVisualDescendants().OfType<TextBox>().Single(textBox => textBox.Name == "SimulatorEventActionValueEditor" && ReferenceEquals(textBox.DataContext, scheduledAction)).Text = "{}";
        window.GetVisualDescendants().OfType<TextBox>().Single(textBox => textBox.Name == "SimulatorEventActionDelayEditor" && ReferenceEquals(textBox.DataContext, scheduledAction)).Text = "500";
        using (JsonDocument scheduledActionProfile = JsonDocument.Parse(shell.Workspace.ProfileJson))
        {
            JsonElement savedScheduledAction = scheduledActionProfile.RootElement.GetProperty("events").EnumerateArray()
                .Single(item => item.GetProperty("id").GetString() == eventForActionEdit.Id).GetProperty("actions").EnumerateArray()
                .Single(item => item.GetProperty("type").GetString() == "scheduleEvent");
            Assert.Equal("JamSimulator", savedScheduledAction.GetProperty("event").GetString());
            Assert.Equal(500, savedScheduledAction.GetProperty("delayMs").GetInt32());
            Assert.Equal(JsonValueKind.Object, savedScheduledAction.GetProperty("parameters").ValueKind);
        }
        shell.Workspace.RemoveSimulatorEventActionCommand.Execute(scheduledAction);
        Assert.Equal(actionCountBeforeCallback, eventForActionEdit.Actions.Count);

        int originalActionCount = eventForActionEdit.Actions.Count;
        Button addEventAction = window.GetVisualDescendants().OfType<Button>().Single(button => Equals(button.Content, "Add action"));
        Assert.Same(shell.Workspace.AddSimulatorEventActionCommand, addEventAction.Command);
        addEventAction.Command!.Execute(addEventAction.CommandParameter);
        StudioRuleActionViewModel addedAction = eventForActionEdit.Actions[^1];
        Dispatcher.UIThread.RunJobs();
        ComboBox eventActionTypeSelector = window.GetVisualDescendants().OfType<ComboBox>()
            .Single(comboBox => comboBox.Name == "SimulatorEventActionTypeSelector" && ReferenceEquals(comboBox.DataContext, addedAction));
        Assert.Contains("setState", Assert.IsAssignableFrom<IReadOnlyList<string>>(eventActionTypeSelector.ItemsSource));
        eventActionTypeSelector.SelectedItem = "setState";
        Dispatcher.UIThread.RunJobs();
        ComboBox eventActionStateSelector = window.GetVisualDescendants().OfType<ComboBox>()
            .Single(comboBox => comboBox.Name == "SimulatorEventActionStateSelector" && ReferenceEquals(comboBox.DataContext, addedAction));
        Assert.True(eventActionStateSelector.IsVisible);
        Assert.Equal(shell.Workspace.BehaviorStateNames, eventActionStateSelector.ItemsSource);
        eventActionStateSelector.SelectedItem = "Enabled";
        Assert.Equal("Enabled", addedAction.StateName);
        shell.Workspace.AddSimulatorEventActionCommand.Execute(null);
        StudioRuleActionViewModel actionToRemove = eventForActionEdit.Actions[^1];
        Dispatcher.UIThread.RunJobs();
        Assert.False(shell.Workspace.MoveSimulatorEventActionUpCommand.CanExecute(eventForActionEdit.Actions[0]));
        Assert.False(shell.Workspace.MoveSimulatorEventActionDownCommand.CanExecute(actionToRemove));
        Assert.True(shell.Workspace.MoveSimulatorEventActionUpCommand.CanExecute(addedAction));
        Button moveEventActionUp = window.GetVisualDescendants().OfType<Button>().Single(button => button.Name == "MoveSimulatorEventActionUpButton" && ReferenceEquals(button.CommandParameter, addedAction));
        Assert.Same(shell.Workspace.MoveSimulatorEventActionUpCommand, moveEventActionUp.Command);
        moveEventActionUp.Command!.Execute(moveEventActionUp.CommandParameter);
        Assert.Equal(originalActionCount - 1, eventForActionEdit.Actions.IndexOf(addedAction));
        using (JsonDocument reorderedEvent = JsonDocument.Parse(shell.Workspace.ProfileJson))
        {
            JsonElement savedEvent = reorderedEvent.RootElement.GetProperty("events").EnumerateArray().Single(item => item.GetProperty("id").GetString() == eventForActionEdit.Id);
            Assert.Equal("setState", savedEvent.GetProperty("actions")[originalActionCount - 1].GetProperty("type").GetString());
        }
        Dispatcher.UIThread.RunJobs();
        Button moveEventActionDown = window.GetVisualDescendants().OfType<Button>().Single(button => button.Name == "MoveSimulatorEventActionDownButton" && ReferenceEquals(button.CommandParameter, addedAction));
        Assert.Same(shell.Workspace.MoveSimulatorEventActionDownCommand, moveEventActionDown.Command);
        moveEventActionDown.Command!.Execute(moveEventActionDown.CommandParameter);
        Assert.Equal(originalActionCount, eventForActionEdit.Actions.IndexOf(addedAction));
        Button removeEventAction = window.GetVisualDescendants().OfType<Button>().Single(button => button.Name == "RemoveSimulatorEventActionButton" && ReferenceEquals(button.CommandParameter, actionToRemove));
        Assert.Same(shell.Workspace.RemoveSimulatorEventActionCommand, removeEventAction.Command);
        removeEventAction.Command!.Execute(removeEventAction.CommandParameter);
        Assert.Equal(originalActionCount + 1, eventForActionEdit.Actions.Count);
        Assert.Contains(addedAction, eventForActionEdit.Actions);
        Assert.False(shell.Workspace.MoveSimulatorEventActionDownCommand.CanExecute(addedAction));

        int stateCount = shell.Workspace.BehaviorStates.Count;
        int transitionCount = shell.Workspace.StateTransitions.Count;
        Button addState = window.GetVisualDescendants().OfType<Button>().Single(button => Equals(button.Content, "+ Add state"));
        Assert.Same(shell.Workspace.AddBehaviorStateCommand, addState.Command);
        addState.Command!.Execute(addState.CommandParameter);
        Assert.Equal(stateCount + 1, shell.Workspace.BehaviorStates.Count);
        Dispatcher.UIThread.RunJobs();
        StudioBehaviorStateViewModel added = Assert.IsType<StudioBehaviorStateViewModel>(shell.Workspace.SelectedBehaviorState);
        TextBox stateNameEditor = window.GetVisualDescendants().OfType<TextBox>().Single(textBox => textBox.Name == "SelectedStateNameEditor");
        string originalAddedStateName = added.Name;
        stateNameEditor.Text = "TemporaryState";
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("TemporaryState", added.Name);
        using (JsonDocument renamedStateProfile = JsonDocument.Parse(shell.Workspace.ProfileJson))
            Assert.Contains("TemporaryState", renamedStateProfile.RootElement.GetProperty("behavior").GetProperty("states").EnumerateArray().Select(state => state.GetString()));
        stateNameEditor.Text = originalAddedStateName;
        Dispatcher.UIThread.RunJobs();
        int transitionsAfterStateAdded = shell.Workspace.StateTransitions.Count;
        double priorX = added.X;
        _ = diagram.Children.OfType<Border>().Single(border => ReferenceEquals(border.DataContext, added));
        added.X += 45;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(priorX + 45, added.X);
        Border positionedNode = diagram.Children.OfType<Border>().Single(border => ReferenceEquals(border.DataContext, added));
        Assert.Equal(added.X, Canvas.GetLeft(positionedNode));
        using (JsonDocument profileBeforeLayout = JsonDocument.Parse(shell.Workspace.ProfileJson))
            Assert.DoesNotContain("x", profileBeforeLayout.RootElement.GetProperty("behavior").GetProperty("states").EnumerateArray().Last().GetRawText(), StringComparison.OrdinalIgnoreCase);

        Button addTransition = window.GetVisualDescendants().OfType<Button>().Single(button => Equals(button.Content, "+ Transition"));
        Assert.Same(shell.Workspace.AddStateTransitionCommand, addTransition.Command);
        addTransition.Command!.Execute(addTransition.CommandParameter);
        Assert.Equal(transitionsAfterStateAdded + 1, shell.Workspace.StateTransitions.Count);
        Assert.True(transitionsAfterStateAdded >= transitionCount);
        StudioSimulatorEventViewModel transitionEvent = Assert.IsType<StudioSimulatorEventViewModel>(shell.Workspace.SelectedSimulatorEvent);
        Assert.Contains(shell.Workspace.SimulatorEvents, item => ReferenceEquals(item, transitionEvent));
        StudioBehaviorTransitionViewModel createdTransition = Assert.Single(shell.Workspace.StateTransitions, item => ReferenceEquals(item.SimulatorEvent, transitionEvent));
        Assert.Same(transitionEvent.Actions.Single(action => action.Type == "setState"), createdTransition.Action);
        ListBox transitionList = window.GetVisualDescendants().OfType<ListBox>().Single(list => list.Name == "StateTransitionsList");
        transitionList.ScrollIntoView(createdTransition);
        Dispatcher.UIThread.RunJobs();
        Button deleteTransition = window.GetVisualDescendants().OfType<Button>().Single(button => button.Name == "DeleteStateTransitionRowButton" && ReferenceEquals(button.CommandParameter, createdTransition));
        Assert.Same(shell.Workspace.DeleteStateTransitionCommand, deleteTransition.Command);
        deleteTransition.Command!.Execute(createdTransition);
        Assert.Contains(transitionEvent, shell.Workspace.SimulatorEvents);
        Assert.DoesNotContain(transitionEvent.Actions, action => action.Type == "setState");
        Assert.DoesNotContain(shell.Workspace.StateTransitions, item => ReferenceEquals(item.SimulatorEvent, transitionEvent));
        Assert.Contains("event remains configured", shell.Workspace.BehaviorDesignerStatus, StringComparison.Ordinal);
        StudioRuleViewModel enabledRule = shell.Workspace.Rules.Single(rule => rule.Id == "enable");
        StudioBehaviorTransitionViewModel ruleTransition = Assert.Single(shell.Workspace.StateTransitions, item => ReferenceEquals(item.Rule, enabledRule));
        transitionList.ScrollIntoView(ruleTransition);
        Dispatcher.UIThread.RunJobs();
        Button deleteRuleTransition = window.GetVisualDescendants().OfType<Button>().Single(button => button.Name == "DeleteStateTransitionRowButton" && ReferenceEquals(button.CommandParameter, ruleTransition));
        deleteRuleTransition.Command!.Execute(ruleTransition);
        Assert.Contains(enabledRule, shell.Workspace.Rules);
        Assert.Empty(enabledRule.TransitionTo);
        Assert.NotEmpty(enabledRule.Actions);
        Assert.DoesNotContain(shell.Workspace.StateTransitions, item => ReferenceEquals(item.Rule, enabledRule));
        Button validate = window.GetVisualDescendants().OfType<Button>().Single(button => Equals(button.Content, "Validate model"));
        validate.Command!.Execute(validate.CommandParameter);
        Assert.Contains("passed", shell.Workspace.BehaviorDesignerStatus, StringComparison.OrdinalIgnoreCase);

        window.Close();
    }

    /// <summary>Runs the production graphical Protocol Designer, packet editing and codec preview paths.</summary>
    [AvaloniaFact]
    public async Task ProductionProtocolDesignerEditsPacketAndRunsEncodeDecodePreview()
    {
        using IHost host = StudioComposition.CreateHost();
        await host.StartAsync().ConfigureAwait(true);
        EnsureHeadlessPlatform();
        StudioShellViewModel shell = host.Services.GetRequiredService<StudioShellViewModel>();
        string workspace = Path.Combine(FindRepositoryRoot(), "profiles", "simulator.json");
        PumpUntilComplete(shell.Workspace.LoadAsync(workspace));
        shell.Workspace.SelectedProfile = shell.Workspace.Profiles.First(profile => profile.Reference == "cash-acceptor.json");
        shell.Workspace.ProtocolAdapterId = "protocol.packet";
        shell.SelectModuleCommand.Execute("protocol");

        MainWindow window = new(shell,
            host.Services.GetRequiredService<StudioEditorCatalog>(),
            host.Services.GetRequiredService<AvaloniaStudioEditorPresenterCatalog>(),
            host.Services.GetRequiredService<SerialEditorDocumentSessionFactory>())
        { Width = 1536, Height = 1024 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();

        Button addField = window.GetVisualDescendants().OfType<Button>().Single(button => button.Name == "AddProtocolFieldButton");
        Assert.Same(shell.Workspace.AddProtocolFieldCommand, addField.Command);
        addField.Command!.Execute(addField.CommandParameter);
        Dispatcher.UIThread.RunJobs();
        Assert.True(shell.Workspace.ProtocolFields.Count == 1,
            $"Add field did not run: {shell.Workspace.ProtocolDesignerStatus}; adapter={shell.Workspace.ProtocolAdapterId}; profile={shell.Workspace.SelectedProfile?.Reference ?? "<none>"}");
        StudioProtocolFieldViewModel field = Assert.Single(shell.Workspace.ProtocolFields);
        ComboBox offsetModeSelector = window.GetVisualDescendants().OfType<ComboBox>().Single(comboBox => comboBox.Name == "ProtocolFieldOffsetMode");
        Assert.Equal(StudioProtocolFieldViewModel.OffsetModes, offsetModeSelector.ItemsSource);
        Assert.Equal("absolute", offsetModeSelector.SelectedItem);
        TextBox fieldName = window.GetVisualDescendants().OfType<TextBox>().Single(textBox => textBox.Name == "ProtocolFieldName");
        fieldName.Text = "STX";
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("STX", field.NameValue);
        ComboBox sourceSelector = window.GetVisualDescendants().OfType<ComboBox>().Single(comboBox => comboBox.Name == "ProtocolFieldSource");
        sourceSelector.SelectedItem = "constant";
        Dispatcher.UIThread.RunJobs();
        TextBox constantValue = window.GetVisualDescendants().OfType<TextBox>().Single(textBox => textBox.Name == "ProtocolConstantValue");
        constantValue.Text = "2";
        Dispatcher.UIThread.RunJobs();
        shell.Workspace.ProtocolChecksumAlgorithm = "sum8";
        shell.Workspace.ProtocolChecksumOffset = 5;
        Button applyChecksum = window.GetVisualDescendants().OfType<Button>().Single(button => button.Name == "ApplyProtocolChecksumButton");
        Assert.Same(shell.Workspace.ApplyProtocolChecksumCommand, applyChecksum.Command);
        applyChecksum.Command!.Execute(applyChecksum.CommandParameter);
        Assert.Equal(6, shell.Workspace.ProtocolPacketLength);
        shell.Workspace.FramingStartBytes = "AA55";
        shell.Workspace.FramingEndBytes = "7E";
        shell.Workspace.FramingMaximumFrameSize = 2048;
        Button applyFraming = window.GetVisualDescendants().OfType<Button>().Single(button => button.Name == "ApplyDelimiterFramingButton");
        Assert.Same(shell.Workspace.ApplyDelimiterFramingCommand, applyFraming.Command);
        applyFraming.Command!.Execute(applyFraming.CommandParameter);
        using (JsonDocument framingProfile = JsonDocument.Parse(shell.Workspace.ProfileJson))
        {
            JsonElement framingSettings = framingProfile.RootElement.GetProperty("framing").GetProperty("settings");
            Assert.Equal("AA55", framingSettings.GetProperty("startBytes").GetString());
            Assert.Equal("7E", framingSettings.GetProperty("endBytes").GetString());
            Assert.Equal(2048, framingSettings.GetProperty("maximumFrameSize").GetInt32());
        }
        shell.Workspace.FramingAdapterId = "framing.length-prefix";
        shell.Workspace.FramingLengthFieldOffset = 1;
        shell.Workspace.FramingLengthFieldWidth = 4;
        shell.Workspace.FramingLengthByteOrder = "littleEndian";
        shell.Workspace.FramingLengthIncludesPrefix = true;
        shell.Workspace.FramingLengthMaximumFrameSize = 4096;
        Button applyLengthPrefix = window.GetVisualDescendants().OfType<Button>().Single(button => button.Name == "ApplyLengthPrefixFramingButton");
        Assert.Same(shell.Workspace.ApplyLengthPrefixFramingCommand, applyLengthPrefix.Command);
        applyLengthPrefix.Command!.Execute(applyLengthPrefix.CommandParameter);
        using (JsonDocument lengthPrefixProfile = JsonDocument.Parse(shell.Workspace.ProfileJson))
        {
            JsonElement settings = lengthPrefixProfile.RootElement.GetProperty("framing").GetProperty("settings");
            Assert.Equal(1, settings.GetProperty("lengthFieldOffset").GetInt32());
            Assert.Equal(4, settings.GetProperty("lengthFieldWidth").GetInt32());
            Assert.Equal("littleEndian", settings.GetProperty("byteOrder").GetString());
            Assert.True(settings.GetProperty("lengthIncludesPrefix").GetBoolean());
            Assert.Equal(4096, settings.GetProperty("maximumFrameSize").GetInt32());
        }
        shell.Workspace.FramingAdapterId = "framing.time-gap";
        shell.Workspace.FramingGapMilliseconds = 35;
        shell.Workspace.FramingTimeGapMaximumFrameSize = 8192;
        Button applyTimeGap = window.GetVisualDescendants().OfType<Button>().Single(button => button.Name == "ApplyTimeGapFramingButton");
        Assert.Same(shell.Workspace.ApplyTimeGapFramingCommand, applyTimeGap.Command);
        applyTimeGap.Command!.Execute(applyTimeGap.CommandParameter);
        using (JsonDocument timeGapProfile = JsonDocument.Parse(shell.Workspace.ProfileJson))
        {
            JsonElement settings = timeGapProfile.RootElement.GetProperty("framing").GetProperty("settings");
            Assert.Equal(35, settings.GetProperty("gapMilliseconds").GetInt32());
            Assert.Equal(8192, settings.GetProperty("maximumFrameSize").GetInt32());
        }
        shell.Workspace.FramingAdapterId = "framing.fixed";
        shell.Workspace.FramingFixedLength = 64;
        Button applyFixedLength = window.GetVisualDescendants().OfType<Button>().Single(button => button.Name == "ApplyFixedLengthFramingButton");
        Assert.Same(shell.Workspace.ApplyFixedLengthFramingCommand, applyFixedLength.Command);
        applyFixedLength.Command!.Execute(applyFixedLength.CommandParameter);
        using (JsonDocument fixedLengthProfile = JsonDocument.Parse(shell.Workspace.ProfileJson))
        {
            Assert.Equal(64, fixedLengthProfile.RootElement.GetProperty("framing").GetProperty("settings").GetProperty("frameLength").GetInt32());
        }
        shell.Workspace.FramingAdapterId = "framing.escaped-delimiter";
        shell.Workspace.FramingEscapedStartByte = "02";
        shell.Workspace.FramingEscapedEndByte = "03";
        shell.Workspace.FramingEscapeByte = "10";
        shell.Workspace.FramingEscapeXor = 32;
        shell.Workspace.FramingEscapedMaximumFrameSize = 4096;
        Button applyEscapedDelimiter = window.GetVisualDescendants().OfType<Button>().Single(button => button.Name == "ApplyEscapedDelimiterFramingButton");
        Assert.Same(shell.Workspace.ApplyEscapedDelimiterFramingCommand, applyEscapedDelimiter.Command);
        applyEscapedDelimiter.Command!.Execute(applyEscapedDelimiter.CommandParameter);
        using (JsonDocument escapedDelimiterProfile = JsonDocument.Parse(shell.Workspace.ProfileJson))
        {
            JsonElement settings = escapedDelimiterProfile.RootElement.GetProperty("framing").GetProperty("settings");
            Assert.Equal("02", settings.GetProperty("startByte").GetString());
            Assert.Equal("03", settings.GetProperty("endByte").GetString());
            Assert.Equal("10", settings.GetProperty("escapeByte").GetString());
            Assert.Equal(32, settings.GetProperty("escapeXor").GetInt32());
            Assert.Equal(4096, settings.GetProperty("maximumFrameSize").GetInt32());
        }
        addField.Command.Execute(addField.CommandParameter);
        Assert.Equal(2, shell.Workspace.ProtocolFields.Count);
        fieldName.Text = "command";
        TextBox fieldOffset = window.GetVisualDescendants().OfType<TextBox>().Single(textBox => textBox.Name == "ProtocolFieldOffset");
        fieldOffset.Text = "1";
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(1, shell.Workspace.ProtocolFields[1].OffsetValue);

        addField.Command.Execute(addField.CommandParameter);
        Assert.Equal(3, shell.Workspace.ProtocolFields.Count);
        fieldName.Text = "payloadLength";
        fieldOffset.Text = "2";
        sourceSelector.SelectedItem = "length";
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("length", shell.Workspace.ProtocolFields[2].SourceValue);

        addField.Command.Execute(addField.CommandParameter);
        Assert.Equal(4, shell.Workspace.ProtocolFields.Count);
        fieldName.Text = "payload";
        ComboBox fieldType = window.GetVisualDescendants().OfType<ComboBox>().Single(comboBox => comboBox.Name == "ProtocolFieldType");
        fieldType.SelectedItem = "bytes";
        Dispatcher.UIThread.RunJobs();
        ComboBox fieldLengthMode = window.GetVisualDescendants().OfType<ComboBox>().Single(comboBox => comboBox.Name == "ProtocolFieldLengthMode");
        Assert.Equal(StudioProtocolFieldViewModel.LengthModes, fieldLengthMode.ItemsSource);
        Assert.Equal("fixed", fieldLengthMode.SelectedItem);
        TextBox fieldLength = window.GetVisualDescendants().OfType<TextBox>().Single(textBox => textBox.Name == "ProtocolFieldLength");
        fieldLength.Text = "2";
        fieldOffset.Text = "3";
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(2, shell.Workspace.ProtocolFields[3].EncodedLength);
        ListBox fieldList = window.GetVisualDescendants().OfType<ListBox>().Single(listBox => listBox.Name == "ProtocolFieldList");
        fieldList.SelectedItem = shell.Workspace.ProtocolFields[2];
        Dispatcher.UIThread.RunJobs();
        ComboBox lengthOf = window.GetVisualDescendants().OfType<ComboBox>().Single(comboBox => comboBox.Name == "ProtocolLengthOf");
        Assert.Contains("payload", (IEnumerable<string>)lengthOf.ItemsSource!);
        lengthOf.SelectedItem = "payload";
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("payload", shell.Workspace.SelectedProtocolField?.LengthOfValue);
        fieldList.SelectedItem = shell.Workspace.ProtocolFields[3];
        Dispatcher.UIThread.RunJobs();
        ComboBox conditionField = window.GetVisualDescendants().OfType<ComboBox>().Single(comboBox => comboBox.Name == "ProtocolFieldConditionName");
        TextBox conditionValue = window.GetVisualDescendants().OfType<TextBox>().Single(textBox => textBox.Name == "ProtocolFieldConditionValue");
        Assert.True(conditionField.IsVisible);
        Assert.Contains("command", (IEnumerable<string>)conditionField.ItemsSource!);
        conditionField.SelectedItem = "command";
        conditionValue.Text = "16";
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("command", shell.Workspace.SelectedProtocolField?.ConditionFieldValue);
        Assert.True(shell.Workspace.SelectedProtocolField?.SupportsCondition);
        Assert.True(shell.Workspace.ProfileJson.Contains("when", StringComparison.Ordinal), $"{shell.Workspace.ProtocolDesignerStatus}; condition={shell.Workspace.SelectedProtocolField?.ConditionFieldValue}; final={shell.Workspace.SelectedProtocolField?.IsFinalPacketField}");
        using (JsonDocument conditionalProfile = JsonDocument.Parse(shell.Workspace.ProfileJson))
        {
            JsonElement when = conditionalProfile.RootElement.GetProperty("protocol").GetProperty("settings").GetProperty("fields")[3].GetProperty("when");
            Assert.Equal("command", when.GetProperty("field").GetString());
            Assert.Equal(16, when.GetProperty("equals").GetInt32());
        }
        conditionField.SelectedItem = null;
        Dispatcher.UIThread.RunJobs();

        addField.Command.Execute(addField.CommandParameter);
        Assert.Equal(5, shell.Workspace.ProtocolFields.Count);
        fieldName.Text = "end-marker";
        fieldOffset.Text = "6";
        sourceSelector.SelectedItem = "constant";
        Dispatcher.UIThread.RunJobs();
        Assert.False(conditionField.IsVisible);
        constantValue.Text = "3";
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(6, shell.Workspace.ProtocolSegments.Count);
        Assert.Collection(shell.Workspace.ProtocolSegments,
            segment => Assert.Equal("STX", segment.NameValue),
            segment => Assert.Equal("command", segment.NameValue),
            segment => Assert.Equal("payloadLength", segment.NameValue),
            segment => Assert.Equal("payload", segment.NameValue),
            segment => Assert.Equal("Checksum", segment.NameValue),
            segment => Assert.Equal("end-marker", segment.NameValue));
        Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), textBlock => textBlock.Text == "Constant: 2");
        Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), textBlock => textBlock.Text == "Constant: 3");
        Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), textBlock => textBlock.Text == "Checksum");
        Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), textBlock => textBlock.Text == "sum8 checksum");
        Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), textBlock => textBlock.Text == "Offset: 0");
        Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), textBlock => textBlock.Text == "Offset: 5");
        shell.Workspace.ProtocolSampleJson = "{\"command\":16,\"payload\":\"AAE=\"}";
        shell.Workspace.EncodeProtocolSampleCommand.Execute(null);
        Assert.Equal(7, shell.Workspace.ProtocolPreviewHex.Length / 2);
        Assert.Equal(7, shell.Workspace.ProtocolPreviewAscii.Length);
        Assert.Contains("encoded and decoded", shell.Workspace.ProtocolPreviewStatus, StringComparison.OrdinalIgnoreCase);

        shell.Workspace.ProtocolSampleHex = shell.Workspace.ProtocolPreviewHex;
        shell.Workspace.DecodeProtocolSampleCommand.Execute(null);
        using JsonDocument decoded = JsonDocument.Parse(shell.Workspace.ProtocolPreviewJson);
        Assert.Equal(2, decoded.RootElement.GetProperty("STX").GetInt32());
        Assert.Equal(16, decoded.RootElement.GetProperty("command").GetInt32());
        Assert.Equal(2, decoded.RootElement.GetProperty("payloadLength").GetInt32());
        Assert.Equal("AAE=", decoded.RootElement.GetProperty("payload").GetString());
        Assert.Equal(3, decoded.RootElement.GetProperty("end-marker").GetInt32());
        using JsonDocument profile = JsonDocument.Parse(shell.Workspace.ProfileJson);
        Assert.Equal("STX", profile.RootElement.GetProperty("protocol").GetProperty("settings").GetProperty("fields")[0].GetProperty("name").GetString());
        Assert.Equal("constant", profile.RootElement.GetProperty("protocol").GetProperty("settings").GetProperty("fields")[0].GetProperty("source").GetString());
        Assert.Equal("length", profile.RootElement.GetProperty("protocol").GetProperty("settings").GetProperty("fields")[2].GetProperty("source").GetString());
        Assert.Equal("bytes", profile.RootElement.GetProperty("protocol").GetProperty("settings").GetProperty("fields")[3].GetProperty("type").GetString());
        Assert.Equal("constant", profile.RootElement.GetProperty("protocol").GetProperty("settings").GetProperty("fields")[4].GetProperty("source").GetString());

        shell.Workspace.FramingAdapterId = "framing.composite";
        Dispatcher.UIThread.RunJobs();
        Assert.True(shell.Workspace.IsCompositeFramingSelected);
        Button addCompositeFrame = window.GetVisualDescendants().OfType<Button>().Single(button => button.Name == "AddCompositeFrameButton");
        Assert.Same(shell.Workspace.AddCompositeFrameDefinitionCommand, addCompositeFrame.Command);
        addCompositeFrame.Command!.Execute(addCompositeFrame.CommandParameter);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(3, shell.Workspace.CompositeFrameDefinitions.Count);
        TextBox compositeStartMarker = window.GetVisualDescendants().OfType<TextBox>().Single(textBox => textBox.Name == "CompositeStartMarker");
        compositeStartMarker.Text = "AA55";
        Dispatcher.UIThread.RunJobs();
        ComboBox compositeLengthWidth = window.GetVisualDescendants().OfType<ComboBox>().Single(comboBox => comboBox.Name == "CompositeLengthFieldWidth");
        compositeLengthWidth.SelectedItem = 2;
        Dispatcher.UIThread.RunJobs();
        using (JsonDocument compositeProfile = JsonDocument.Parse(shell.Workspace.ProfileJson))
        {
            JsonElement compositeSettings = compositeProfile.RootElement.GetProperty("framing").GetProperty("settings");
            Assert.Equal("data", compositeSettings.GetProperty("outboundFrame").GetString());
            Assert.Equal("AA55", compositeSettings.GetProperty("frames")[2].GetProperty("startMarker").GetString());
            Assert.Equal(2, compositeSettings.GetProperty("frames")[2].GetProperty("settings").GetProperty("lengthFieldWidth").GetInt32());
        }
        ComboBox childAdapter = window.GetVisualDescendants().OfType<ComboBox>().Single(comboBox => comboBox.Name == "CompositeChildAdapter");
        childAdapter.SelectedItem = "framing.escaped-delimiter";
        Dispatcher.UIThread.RunJobs();
        TextBox delimiterStart = window.GetVisualDescendants().OfType<TextBox>().Single(textBox => textBox.Name == "CompositeDelimiterStartByte");
        delimiterStart.Text = "A1";
        Dispatcher.UIThread.RunJobs();
        using (JsonDocument compositeProfile = JsonDocument.Parse(shell.Workspace.ProfileJson))
        {
            JsonElement childSettings = compositeProfile.RootElement.GetProperty("framing").GetProperty("settings").GetProperty("frames")[2].GetProperty("settings");
            Assert.Equal("A1", childSettings.GetProperty("startByte").GetString());
            Assert.Equal("03", childSettings.GetProperty("endByte").GetString());
            Assert.Equal("10", childSettings.GetProperty("escapeByte").GetString());
        }
        childAdapter.SelectedItem = "framing.fixed";
        Dispatcher.UIThread.RunJobs();
        TextBox fixedFrameLength = window.GetVisualDescendants().OfType<TextBox>().Single(textBox => textBox.Name == "CompositeFixedFrameLength");
        fixedFrameLength.Text = "24";
        Dispatcher.UIThread.RunJobs();
        using (JsonDocument compositeProfile = JsonDocument.Parse(shell.Workspace.ProfileJson))
        {
            Assert.Equal(24, compositeProfile.RootElement.GetProperty("framing").GetProperty("settings").GetProperty("frames")[2].GetProperty("settings").GetProperty("frameLength").GetInt32());
        }
        childAdapter.SelectedItem = "framing.delimiter";
        Dispatcher.UIThread.RunJobs();
        TextBox delimiterStartBytes = window.GetVisualDescendants().OfType<TextBox>().Single(textBox => textBox.Name == "CompositeDelimiterStartBytes");
        delimiterStartBytes.Text = "F2 01";
        Dispatcher.UIThread.RunJobs();
        using (JsonDocument compositeProfile = JsonDocument.Parse(shell.Workspace.ProfileJson))
        {
            JsonElement childSettings = compositeProfile.RootElement.GetProperty("framing").GetProperty("settings").GetProperty("frames")[2].GetProperty("settings");
            Assert.Equal("F201", childSettings.GetProperty("startBytes").GetString());
            Assert.Equal("03", childSettings.GetProperty("endBytes").GetString());
        }
        Button addPacketLayout = window.GetVisualDescendants().OfType<Button>().Single(button => button.Name == "AddPacketLayoutButton");
        Assert.Same(shell.Workspace.AddPacketLayoutCommand, addPacketLayout.Command);
        addPacketLayout.Command!.Execute(addPacketLayout.CommandParameter);
        Dispatcher.UIThread.RunJobs();
        Assert.True(shell.Workspace.IsNamedPacketLayoutMode);
        Assert.Single(shell.Workspace.PacketLayouts);
        shell.Workspace.SelectedPacketLayout!.DirectionValue = "response";
        shell.Workspace.SelectedPacketLayout.DiscriminatorValueJsonValue = "17";
        shell.Workspace.ProtocolChecksumAlgorithm = "xor8";
        Button applyLayoutChecksum = window.GetVisualDescendants().OfType<Button>().Single(button => button.Name == "ApplyProtocolChecksumButton");
        Assert.Same(shell.Workspace.ApplyProtocolChecksumCommand, applyLayoutChecksum.Command);
        applyLayoutChecksum.Command!.Execute(applyLayoutChecksum.CommandParameter);
        Dispatcher.UIThread.RunJobs();
        using (JsonDocument namedProfile = JsonDocument.Parse(shell.Workspace.ProfileJson))
        {
            JsonElement layout = namedProfile.RootElement.GetProperty("protocol").GetProperty("settings").GetProperty("layouts")[0];
            Assert.Equal("response", layout.GetProperty("direction").GetString());
            Assert.Equal(17, layout.GetProperty("discriminator").GetProperty("value").GetInt32());
            Assert.Equal("command", layout.GetProperty("fields")[1].GetProperty("name").GetString());
            Assert.Equal("xor8", layout.GetProperty("checksum").GetProperty("algorithm").GetString());
        }
        shell.Workspace.EncodeProtocolSampleCommand.Execute(null);
        Assert.Contains("encoded", shell.Workspace.ProtocolPreviewStatus, StringComparison.OrdinalIgnoreCase);
        addPacketLayout.Command.Execute(addPacketLayout.CommandParameter);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(2, shell.Workspace.PacketLayouts.Count);
        ComboBox packetLayoutSelector = window.GetVisualDescendants().OfType<ComboBox>().Single(comboBox => comboBox.Name == "PacketLayoutSelector");
        packetLayoutSelector.SelectedItem = shell.Workspace.PacketLayouts[0];
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("xor8", shell.Workspace.ProtocolChecksumAlgorithm);
        packetLayoutSelector.SelectedItem = shell.Workspace.PacketLayouts[1];
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("xor8", shell.Workspace.ProtocolChecksumAlgorithm);

        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        using global::Avalonia.Media.Imaging.WriteableBitmap frame = window.CaptureRenderedFrame() ??
            throw new InvalidOperationException("The production Protocol Designer did not produce a rendered frame.");
        Assert.Equal(new PixelSize(1536, 1024), frame.PixelSize);
        string output = Path.Combine(FindRepositoryRoot(), "docs", "studio", "avalonia-migration", "screenshots", "protocol-designer-headless.png");
        Directory.CreateDirectory(Path.GetDirectoryName(output)!);
        frame.Save(output, global::Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
        window.Close();
    }

    /// <summary>Commits a graphical serial change through its isolated session and persists unknown JSON fields.</summary>
    [AvaloniaFact]
    public async Task SerialEditorValidatesSessionBeforeAtomicWorkspaceSave()
    {
        string temporaryRoot = Path.Combine(Path.GetTempPath(), "simukit-serial-editor-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temporaryRoot);
        try
        {
            string workspacePath = Path.Combine(temporaryRoot, "workspace.json");
            string profilePath = Path.Combine(temporaryRoot, "serial.json");
            File.WriteAllText(workspacePath, """{"schemaVersion":"1.0","name":"Session test","settings":{},"simulators":[{"profile":"serial.json","enabled":true}]}""");
            File.WriteAllText(profilePath, """{"schemaVersion":"1.0","id":"serial-test","name":"Serial Test","futureRoot":{"preserve":true},"transport":{"plugin":"transport.serial","settings":{"portMode":"virtual","baudRate":9600,"dataBits":8,"parity":"None","stopBits":"One","handshake":"None","futureSetting":"keep"}}}""");

            using IHost host = StudioComposition.CreateHost();
            await host.StartAsync().ConfigureAwait(true);
            EnsureHeadlessPlatform();
            StudioShellViewModel shell = host.Services.GetRequiredService<StudioShellViewModel>();
            PumpUntilComplete(shell.Workspace.LoadAsync(workspacePath));
            shell.SelectModuleCommand.Execute("serial");
            MainWindow window = new(shell) { Width = 1536, Height = 1024 };
            window.Show();
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();

            shell.Workspace.SerialBaudRate = 19200;
            Button save = window.GetVisualDescendants().OfType<Button>().Single(button => button.Name == "SaveProfileButton");
            save.RaiseEvent(new global::Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            TextBlock sessionStatus = window.GetVisualDescendants().OfType<TextBlock>().Single(block => block.Name == "EditorSessionStatus");
            PumpUntil(() => shell.Workspace.LastSaveSucceeded || sessionStatus.Text?.Contains("saved atomically", StringComparison.OrdinalIgnoreCase) == true,
                TimeSpan.FromSeconds(5), () => sessionStatus.Text ?? "<no status>");
            Assert.True(shell.Workspace.LastSaveSucceeded, sessionStatus.Text);

            using JsonDocument saved = JsonDocument.Parse(File.ReadAllText(profilePath));
            JsonElement savedRoot = saved.RootElement;
            Assert.Equal(19200, savedRoot.GetProperty("transport").GetProperty("settings").GetProperty("baudRate").GetInt32());
            Assert.True(savedRoot.GetProperty("futureRoot").GetProperty("preserve").GetBoolean());
            Assert.Equal("keep", savedRoot.GetProperty("transport").GetProperty("settings").GetProperty("futureSetting").GetString());

            string committedProfile = File.ReadAllText(profilePath);
            shell.Workspace.ProfileJson = "{ invalid";
            save.RaiseEvent(new global::Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Dispatcher.UIThread.RunJobs();
            Assert.Contains("invalid", sessionStatus.Text, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(committedProfile, File.ReadAllText(profilePath));
            window.Close();
        }
        finally
        {
            if (Directory.Exists(temporaryRoot)) Directory.Delete(temporaryRoot, recursive: true);
        }
    }

    /// <summary>Exercises the advanced JSON fallback's invalid-draft recovery, validation and commit controls.</summary>
    [AvaloniaFact]
    public async Task JsonFallbackEditorRetainsLastValidDraftAndCommitsAfterValidation()
    {
        EnsureHeadlessPlatform();
        FakeDocumentHost host = new();
        using JsonDocument source = JsonDocument.Parse("{}");
        StudioEditorDocumentSession session = new("profile:fallback", 5, source.RootElement, host);
        await using (session.ConfigureAwait(false))
        {
            AvaloniaStudioEditorPresenterCatalog catalog = new(
                [new FallbackContribution(new StudioEditorDescriptor("studio.editor.fallback", "Fallback", "simulator-profile"))], []);
            Window window = new()
            {
                Width = 900,
                Height = 700,
                Content = catalog.CreateView("studio.editor.fallback", session)
            };
            window.Show();
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();

            TextBox editor = window.GetVisualDescendants().OfType<TextBox>().Single();
            editor.Text = "{ invalid";
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("{}", session.Draft.GetRawText());
            Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), item => item.Text?.Contains("Invalid draft", StringComparison.Ordinal) == true);

            editor.Text = "{\"future\":5}";
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(5, session.Draft.GetProperty("future").GetInt32());
            Button validate = window.GetVisualDescendants().OfType<Button>().Single(item => StringComparer.Ordinal.Equals(item.Content?.ToString(), "Validate"));
            validate.RaiseEvent(new global::Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            PumpUntil(() => host.ValidationCount == 1, TimeSpan.FromSeconds(2));
            Button commit = window.GetVisualDescendants().OfType<Button>().Single(item => StringComparer.Ordinal.Equals(item.Content?.ToString(), "Validate and commit"));
            commit.RaiseEvent(new global::Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            PumpUntil(() => host.CommitCount == 1, TimeSpan.FromSeconds(2));
            Assert.Equal(5, host.LastCommitted!.Value.GetProperty("future").GetInt32());
            window.Close();
        }
    }

    /// <summary>Verifies schema-generated controls and advanced JSON stay synchronized.</summary>
    [AvaloniaFact]
    public async Task JsonFallbackSchemaFieldsSynchronizeWithDocumentDraft()
    {
        EnsureHeadlessPlatform();
        FakeDocumentHost host = new();
        using JsonDocument source = JsonDocument.Parse("{\"name\":\"before\",\"count\":6,\"transport\":{\"timeout\":25,\"futureNested\":\"keep\"},\"tags\":[\"alpha\",\"beta\"],\"future\":7}");
        StudioEditorDocumentSession session = new("profile:schema", 8, source.RootElement, host);
        await using (session.ConfigureAwait(false))
        {
            SchemaFallbackContribution contribution = new();
            AvaloniaStudioEditorPresenterCatalog catalog = new([contribution], []);
            Window window = new() { Width = 900, Height = 700, Content = catalog.CreateView(contribution.Descriptor.Id, session) };
            window.Show();
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();

            TextBox field = window.GetVisualDescendants().OfType<TextBox>().First(item => !item.AcceptsReturn && item.Text == "before");
            field.Text = "after";
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("after", session.Draft.GetProperty("name").GetString());
            Assert.Equal(7, session.Draft.GetProperty("future").GetInt32());
            field.Text = "x";
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("after", session.Draft.GetProperty("name").GetString());
            Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), item => item.Text?.Contains("at least 2 characters", StringComparison.Ordinal) == true);
            field.Text = "after";
            Dispatcher.UIThread.RunJobs();
            Assert.DoesNotContain("enabled", session.Draft.EnumerateObject().Select(item => item.Name));
            ComboBox mode = window.GetVisualDescendants().OfType<ComboBox>().Single();
            Assert.Equal("2", mode.SelectedItem?.ToString());
            mode.SelectedItem = "1";
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(JsonValueKind.Number, session.Draft.GetProperty("mode").ValueKind);
            Assert.Equal(1, session.Draft.GetProperty("mode").GetInt32());
            TextBox count = window.GetVisualDescendants().OfType<TextBox>().First(item => item.Text == "6");
            count.Text = "2";
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(6, session.Draft.GetProperty("count").GetInt32());
            Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), item => item.Text?.Contains("schema minimum", StringComparison.Ordinal) == true);
            TextBox timeout = window.GetVisualDescendants().OfType<TextBox>().First(item => item.Text == "25");
            timeout.Text = "30";
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(30, session.Draft.GetProperty("transport").GetProperty("timeout").GetInt32());
            Assert.Equal("keep", session.Draft.GetProperty("transport").GetProperty("futureNested").GetString());
            TextBox firstTag = window.GetVisualDescendants().OfType<TextBox>().First(item => item.Text == "alpha");
            firstTag.Text = "gamma";
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("gamma", session.Draft.GetProperty("tags")[0].GetString());
            Button addTag = window.GetVisualDescendants().OfType<Button>().Single(item => StringComparer.Ordinal.Equals(item.Content?.ToString(), "Add item"));
            addTag.RaiseEvent(new global::Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(3, session.Draft.GetProperty("tags").GetArrayLength());
            TextBox newTag = window.GetVisualDescendants().OfType<TextBox>().First(item => item.Text == string.Empty);
            newTag.Text = "delta";
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("delta", session.Draft.GetProperty("tags")[2].GetString());
            newTag.Text = "gamma";
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("delta", session.Draft.GetProperty("tags")[2].GetString());
            Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), item => item.Text?.Contains("requires unique items", StringComparison.Ordinal) == true);
            newTag.Text = "delta";
            Dispatcher.UIThread.RunJobs();
            addTag.RaiseEvent(new global::Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(3, session.Draft.GetProperty("tags").GetArrayLength());
            Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), item => item.Text?.Contains("maximum of 3 items", StringComparison.Ordinal) == true);
            Button removeSecondTag = window.GetVisualDescendants().OfType<Button>().Where(item => StringComparer.Ordinal.Equals(item.Content?.ToString(), "Remove")).ElementAt(1);
            removeSecondTag.RaiseEvent(new global::Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Dispatcher.UIThread.RunJobs();
            Button removeLastTag = window.GetVisualDescendants().OfType<Button>().Where(item => StringComparer.Ordinal.Equals(item.Content?.ToString(), "Remove")).Last();
            removeLastTag.RaiseEvent(new global::Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Dispatcher.UIThread.RunJobs();
            Button removeRequiredTag = window.GetVisualDescendants().OfType<Button>().Single(item => StringComparer.Ordinal.Equals(item.Content?.ToString(), "Remove"));
            removeRequiredTag.RaiseEvent(new global::Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(1, session.Draft.GetProperty("tags").GetArrayLength());
            Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), item => item.Text?.Contains("at least 1 items", StringComparison.Ordinal) == true);
            Assert.Equal(new[] { "gamma" }, session.Draft.GetProperty("tags").EnumerateArray().Select(item => item.GetString()));

            window.GetVisualDescendants().OfType<Expander>().Single().IsExpanded = true;
            Dispatcher.UIThread.RunJobs();
            TextBox json = window.GetVisualDescendants().OfType<TextBox>().Single(item => item.AcceptsReturn);
            json.Text = "{\"name\":\"from-json\",\"count\":9,\"transport\":{\"timeout\":31,\"futureNested\":\"from-json\"},\"tags\":[\"omega\",\"epsilon\"],\"future\":9}";
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("from-json", field.Text);
            Assert.Equal("from-json", session.Draft.GetProperty("name").GetString());
            Assert.Equal(9, session.Draft.GetProperty("future").GetInt32());
            Assert.Equal("9", count.Text);
            Assert.Equal("31", timeout.Text);
            Assert.Equal("from-json", session.Draft.GetProperty("transport").GetProperty("futureNested").GetString());
            Assert.Contains(window.GetVisualDescendants().OfType<TextBox>(), item => item.Text == "omega");
            Assert.Equal("2", mode.SelectedItem?.ToString());
            window.Close();
        }
    }

    /// <summary>Verifies schema-driven object-array rows support scalar editing and constrained add/remove.</summary>
    [AvaloniaFact]
    public async Task JsonFallbackObjectArraysEditRowsAndRespectItemBounds()
    {
        EnsureHeadlessPlatform();
        FakeDocumentHost host = new();
        using JsonDocument source = JsonDocument.Parse("""{"steps":[{"label":"start","repeat":2,"settings":{"retry":3,"enabled":true,"futureNested":"keep"}}],"future":true}""");
        StudioEditorDocumentSession session = new("profile:object-array", 10, source.RootElement, host);
        await using (session.ConfigureAwait(false))
        {
            const string schema = """{"type":"object","properties":{"steps":{"type":"array","minItems":1,"maxItems":2,"items":{"type":"object","properties":{"label":{"type":"string","minLength":2},"repeat":{"type":"integer","minimum":1,"default":1},"settings":{"type":"object","properties":{"retry":{"type":"integer","minimum":1,"default":1},"enabled":{"type":"boolean","default":true}},"required":["retry","enabled"]}},"required":["label","repeat","settings"]}}}}""";
            SchemaFallbackContribution contribution = new(schema);
            AvaloniaStudioEditorPresenterCatalog catalog = new([contribution], []);
            AvaloniaJsonFallbackEditorView view = Assert.IsType<AvaloniaJsonFallbackEditorView>(catalog.CreateView(contribution.Descriptor.Id, session));
            Window window = new() { Width = 900, Height = 700, Content = view };
            window.Show();
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();

            TextBox firstLabel = window.GetVisualDescendants().OfType<TextBox>().Single(item => item.Text == "start");
            firstLabel.Text = "begin";
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("begin", session.Draft.GetProperty("steps")[0].GetProperty("label").GetString());

            TextBox nestedRetry = window.GetVisualDescendants().OfType<TextBox>().Single(item => item.Text == "3");
            nestedRetry.Text = "4";
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(4, session.Draft.GetProperty("steps")[0].GetProperty("settings").GetProperty("retry").GetInt32());
            CheckBox nestedEnabled = window.GetVisualDescendants().OfType<CheckBox>().Single();
            nestedEnabled.IsChecked = false;
            Dispatcher.UIThread.RunJobs();
            Assert.False(session.Draft.GetProperty("steps")[0].GetProperty("settings").GetProperty("enabled").GetBoolean());

            Button add = window.GetVisualDescendants().OfType<Button>().Single(item => StringComparer.Ordinal.Equals(item.Content?.ToString(), "Add object"));
            add.RaiseEvent(new global::Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Assert.Equal(2, session.Draft.GetProperty("steps").GetArrayLength());
            Assert.Equal(1, session.Draft.GetProperty("steps")[1].GetProperty("repeat").GetInt32());
            add.RaiseEvent(new global::Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Assert.Equal(2, session.Draft.GetProperty("steps").GetArrayLength());

            Button removeSecond = EnumerateControlTree(view).OfType<Button>().Where(item => StringComparer.Ordinal.Equals(item.Content?.ToString(), "Remove object")).ElementAt(1);
            removeSecond.RaiseEvent(new global::Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Assert.Single(session.Draft.GetProperty("steps").EnumerateArray());
            Button removeRequired = EnumerateControlTree(view).OfType<Button>().Single(item => StringComparer.Ordinal.Equals(item.Content?.ToString(), "Remove object"));
            removeRequired.RaiseEvent(new global::Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Assert.Single(session.Draft.GetProperty("steps").EnumerateArray());
            Assert.True(session.IsDirty);
            Assert.True(session.Draft.GetProperty("future").GetBoolean());

            Expander advanced = window.GetVisualDescendants().OfType<Expander>().Single();
            advanced.IsExpanded = true;
            Dispatcher.UIThread.RunJobs();
            TextBox json = EnumerateControlTree(view).OfType<TextBox>().Single(input => input.AcceptsReturn);
            json.Text = "{\"steps\":[{\"label\":\"json\",\"repeat\":1,\"settings\":{\"retry\":6,\"enabled\":true,\"futureNested\":\"from-json\"}}],\"future\":true}";
            Dispatcher.UIThread.RunJobs();
            Assert.Contains(window.GetVisualDescendants().OfType<TextBox>(), input => input.Text == "6");
            Assert.True(window.GetVisualDescendants().OfType<CheckBox>().Single().IsChecked);
            Assert.Equal("from-json", session.Draft.GetProperty("steps")[0].GetProperty("settings").GetProperty("futureNested").GetString());
            window.Close();
        }
    }

    /// <summary>Verifies graphical editing, JSON synchronization, typed defaults, and bounds for scalar arrays.</summary>
    [AvaloniaFact]
    public async Task JsonFallbackScalarArraysEditTypedValuesAndRespectItemBounds()
    {
        EnsureHeadlessPlatform();
        FakeDocumentHost host = new();
        using JsonDocument source = JsonDocument.Parse("""{"values":[2],"flags":[false],"future":"keep"}""");
        StudioEditorDocumentSession session = new("profile:scalar-arrays", 11, source.RootElement, host);
        await using (session.ConfigureAwait(false))
        {
            const string schema = """{"type":"object","properties":{"values":{"type":"array","minItems":1,"maxItems":2,"items":{"type":"integer","minimum":1,"maximum":5,"default":2}},"flags":{"type":"array","maxItems":2,"items":{"type":"boolean","default":true}}}}""";
            SchemaFallbackContribution contribution = new(schema);
            AvaloniaStudioEditorPresenterCatalog catalog = new([contribution], []);
            AvaloniaJsonFallbackEditorView view = Assert.IsType<AvaloniaJsonFallbackEditorView>(catalog.CreateView(contribution.Descriptor.Id, session));
            Window window = new() { Width = 900, Height = 700, Content = view };
            window.Show();
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();

            Expander advanced = window.GetVisualDescendants().OfType<Expander>().Single();
            advanced.IsExpanded = true;
            Dispatcher.UIThread.RunJobs();
            TextBox json = EnumerateControlTree(view).OfType<TextBox>().Single(item => item.AcceptsReturn);
            json.Text = "{\"values\":[4],\"flags\":[false],\"future\":\"from-json\"}";
            Dispatcher.UIThread.RunJobs();
            TextBox numeric = window.GetVisualDescendants().OfType<TextBox>().Single(item => item.Text == "4");
            Assert.True(window.GetVisualDescendants().OfType<CheckBox>().Single().IsChecked == false);
            numeric.Text = "3";
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(3, session.Draft.GetProperty("values")[0].GetInt32());
            numeric.Text = "8";
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(3, session.Draft.GetProperty("values")[0].GetInt32());
            Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), item => item.Text?.Contains("schema maximum", StringComparison.Ordinal) == true);
            CheckBox flag = window.GetVisualDescendants().OfType<CheckBox>().Single();
            flag.IsChecked = true;
            Dispatcher.UIThread.RunJobs();
            Assert.True(session.Draft.GetProperty("flags")[0].GetBoolean());
            Assert.Equal("from-json", session.Draft.GetProperty("future").GetString());

            Button addValue = window.GetVisualDescendants().OfType<Button>().Where(item => StringComparer.Ordinal.Equals(item.Content?.ToString(), "Add value")).First();
            addValue.RaiseEvent(new global::Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Assert.Equal(2, session.Draft.GetProperty("values").GetArrayLength());
            Assert.Equal(2, session.Draft.GetProperty("values")[1].GetInt32());
            addValue.RaiseEvent(new global::Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Assert.Equal(2, session.Draft.GetProperty("values").GetArrayLength());
            Button removeSecond = EnumerateControlTree(view).OfType<Button>().Where(item => StringComparer.Ordinal.Equals(item.Content?.ToString(), "Remove value")).ElementAt(1);
            removeSecond.RaiseEvent(new global::Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Assert.Single(session.Draft.GetProperty("values").EnumerateArray());
            Button removeRequired = EnumerateControlTree(view).OfType<Button>().First(item => StringComparer.Ordinal.Equals(item.Content?.ToString(), "Remove value"));
            removeRequired.RaiseEvent(new global::Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Assert.Single(session.Draft.GetProperty("values").EnumerateArray());
            Assert.True(session.Draft.GetProperty("future").GetString() == "from-json");
            window.Close();
        }
    }

    /// <summary>Checks invalid optional schemas degrade to JSON and fallback sessions dispose with their view.</summary>
    [AvaloniaFact]
    public async Task JsonFallbackDegradesForInvalidSchemaAndDisposesSessionOnDetach()
    {
        EnsureHeadlessPlatform();
        FakeDocumentHost host = new();
        using JsonDocument source = JsonDocument.Parse("{}");
        StudioEditorDocumentSession session = new("profile:invalid-schema", 9, source.RootElement, host);
        await using (session.ConfigureAwait(false))
        {
            SchemaFallbackContribution contribution = new("""{"type":"object","properties":{"broken":42}}""");
            AvaloniaStudioEditorPresenterCatalog catalog = new([contribution], []);
            AvaloniaJsonFallbackEditorView view = Assert.IsType<AvaloniaJsonFallbackEditorView>(catalog.CreateView(contribution.Descriptor.Id, session));
            Window window = new() { Width = 900, Height = 700, Content = view };
            window.Show();
            Dispatcher.UIThread.RunJobs();
            string visibleText = string.Join(" | ", window.GetVisualDescendants().OfType<TextBlock>().Select(item => item.Text));
            Assert.True(visibleText.Contains("schema could not generate fields", StringComparison.OrdinalIgnoreCase), visibleText);

            Assert.Throws<KeyNotFoundException>(() => catalog.CreateView("studio.editor.missing", session));
            Assert.Throws<InvalidDataException>(() => new AvaloniaStudioEditorPresenterCatalog(
                [contribution], [new StubPresenter(contribution.Descriptor.Id), new StubPresenter(contribution.Descriptor.Id)]));
            Assert.Throws<InvalidDataException>(() => new AvaloniaStudioEditorPresenterCatalog(
                [contribution], [new StubPresenter("studio.editor.orphan")]));
            window.Close();
            await view.DisposeAsync().ConfigureAwait(true);
            Assert.Throws<ObjectDisposedException>(() => _ = session.Draft);
        }
    }

    private static void PumpUntilComplete(Task operation)
    {
        while (!operation.IsCompleted)
        {
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Thread.Sleep(1);
        }
        Dispatcher.UIThread.RunJobs();
        operation.GetAwaiter().GetResult();
    }

    private static IEnumerable<Control> EnumerateControlTree(Control root)
    {
        return EnumerateControlTree(root, new HashSet<Control>());
    }

    private static IEnumerable<Control> EnumerateControlTree(Control root, HashSet<Control> visited)
    {
        if (!visited.Add(root)) yield break;
        yield return root;
        if (root is Panel panel)
            foreach (Control child in panel.Children.OfType<Control>())
                foreach (Control descendant in EnumerateControlTree(child, visited)) yield return descendant;
        if (root is ContentControl { Content: Control content })
            foreach (Control descendant in EnumerateControlTree(content, visited)) yield return descendant;
        if (root is Decorator { Child: Control childControl })
            foreach (Control descendant in EnumerateControlTree(childControl, visited)) yield return descendant;
    }

    private static void EnsureHeadlessPlatform()
    {
        Dispatcher.UIThread.VerifyAccess();
    }

    private static void PumpUntil(Func<bool> condition, TimeSpan timeout, Func<string>? diagnostic = null)
    {
        Stopwatch timer = Stopwatch.StartNew();
        while (!condition())
        {
            if (timer.Elapsed >= timeout) throw new TimeoutException($"The Avalonia operation did not finish before the test timeout. {diagnostic?.Invoke()}");
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Thread.Sleep(1);
        }
        Dispatcher.UIThread.RunJobs();
    }

    private static string FindRepositoryRoot()
    {
        DirectoryInfo? current = new(AppContext.BaseDirectory);
        while (current is not null)
        {
            if (File.Exists(Path.Combine(current.FullName, "SimuKit.sln"))) return current.FullName;
            current = current.Parent;
        }
        throw new DirectoryNotFoundException("Could not locate the SimuKit repository root from the test output directory.");
    }

    private sealed class FallbackContribution(StudioEditorDescriptor descriptor) : IStudioEditorContribution
    {
        public StudioEditorDescriptor Descriptor { get; } = descriptor;
    }

    private sealed class SchemaFallbackContribution(string? schemaJson = null) : IStudioEditorSchemaContribution
    {
        public StudioEditorDescriptor Descriptor { get; } = new("studio.editor.schema", "Schema fallback", "simulator-profile");
        public string DocumentSchemaJson { get; } = schemaJson ?? """
            {"type":"object","properties":{"name":{"type":"string","description":"Friendly name","minLength":2},"count":{"type":"integer","minimum":5,"maximum":10,"default":6},"enabled":{"type":"boolean","default":true},"mode":{"type":"integer","enum":[1,2],"default":2},"transport":{"type":"object","properties":{"timeout":{"type":"integer","minimum":1,"default":20}},"required":["timeout"]},"tags":{"type":"array","minItems":1,"maxItems":3,"uniqueItems":true,"items":{"type":"string","minLength":2}}},"required":["name"]}
            """;
    }

    private sealed class StubPresenter(string editorId) : IAvaloniaStudioEditorPresenter
    {
        public string EditorId { get; } = editorId;
        public Control CreateView(IStudioEditorDocumentSession document) => new TextBlock { Text = document.DocumentId };
    }

    private sealed class FakeDocumentHost : IStudioEditorDocumentHost
    {
        public int ValidationCount { get; private set; }
        public int CommitCount { get; private set; }
        public JsonElement? LastCommitted { get; private set; }

        public ValueTask<StudioEditorValidationResult> ValidateAsync(string documentId, JsonElement draft, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ValidationCount++;
            return ValueTask.FromResult(new StudioEditorValidationResult([]));
        }

        public ValueTask<StudioEditorCommitResult> CommitAsync(string documentId, long expectedRevision, JsonElement draft, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            CommitCount++;
            LastCommitted = draft.Clone();
            return ValueTask.FromResult(StudioEditorCommitResult.Committed);
        }
    }

    private sealed class FakePluginManager : IStudioPluginManager
    {
        private readonly List<PluginDescriptor> _plugins = [];
        public IReadOnlyList<PluginDescriptor> Plugins => _plugins;
        public IReadOnlyList<ExtensionDescriptor> Extensions => [];
        public string? LoadedDirectory { get; private set; }
        public IReadOnlyList<string> LoadedPluginIds { get; private set; } = [];
        public IReadOnlyList<string> InspectDirectory(string directory) => ["sample.plugin"];
        public Task TrustAndLoadAsync(string directory, IReadOnlyCollection<string> inspectedPluginIds, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            LoadedDirectory = directory;
            LoadedPluginIds = inspectedPluginIds.ToArray();
            _plugins.Add(new PluginDescriptor("sample.plugin", new Version(1, 0), new Version(2, 0)));
            return Task.CompletedTask;
        }
    }

    private sealed class FakePluginTrustDialogs : IStudioDialogs, IStudioPluginTrustDialogs
    {
        public bool IsApproved { get; init; }
        public string? SelectedDirectory { get; private set; }
        public string? InitialDirectory { get; private set; }
        public int ConfirmationCount { get; private set; }
        public string? OpenWorkspace(string? initialDirectory) => null;
        public string? SaveWorkspace(string? initialDirectory) => null;
        public string? SelectDirectory(string? initialDirectory) => null;
        public string? OpenSchema(string workspaceRoot) => null;
        public string? SelectPluginDirectory(string? initialDirectory) => null;
        public bool ConfirmPluginTrust(string directory, IReadOnlyList<string> pluginIds) => false;
        public bool ConfirmSerialEndpointAccess(string portName) => false;
        public bool ConfirmDeleteOwnedVirtualPair(string clientPort, string simulatorPort) => false;
        public string? OpenScenario(string workspaceRoot) => null;
        public ValueTask<string?> SelectPluginDirectoryAsync(string? initialDirectory, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            InitialDirectory = initialDirectory;
            SelectedDirectory = "trusted-plugin-directory";
            return ValueTask.FromResult<string?>(SelectedDirectory);
        }
        public ValueTask<bool> ConfirmPluginTrustAsync(string directory, IReadOnlyList<string> pluginIds, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ConfirmationCount++;
            Assert.Equal("trusted-plugin-directory", directory);
            Assert.Equal(new[] { "sample.plugin" }, pluginIds);
            return ValueTask.FromResult(IsApproved);
        }
    }
}
