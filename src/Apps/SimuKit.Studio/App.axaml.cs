using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using SimuKit.Studio.Core;
using SimuKit.Studio.Contracts;
using SimuKit.Studio.Hosting;
using SimuKit.Studio.ViewModels;
using SimuKit.UI.Avalonia.Controls;

namespace SimuKit.Studio;

/// <summary>Avalonia desktop composition root for framework-independent Studio services and view models.</summary>
public partial class App : Application
{
    private IHost? _host;
    private MainWindow? _mainWindow;

    /// <inheritdoc />
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    /// <inheritdoc />
    public override async void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            StudioUserSettingsService userSettings = new();
            await userSettings.LoadAsync().ConfigureAwait(true);
            _host = StudioComposition.CreateHost(userSettings);
            await _host.StartAsync().ConfigureAwait(true);
            StudioShellViewModel viewModel = _host.Services.GetRequiredService<StudioShellViewModel>();
            await viewModel.Settings.LoadAsync().ConfigureAwait(true);
            ApplyAppearance(viewModel.Settings.Theme, viewModel.Settings.HighContrast, viewModel.Settings.FontScalePercent);
            viewModel.Settings.AppearanceChanged += ApplyAppearance;
            StudioEditorCatalog editorCatalog = _host.Services.GetRequiredService<StudioEditorCatalog>();
            AvaloniaStudioEditorPresenterCatalog presenterCatalog = _host.Services.GetRequiredService<AvaloniaStudioEditorPresenterCatalog>();
            SerialEditorDocumentSessionFactory sessionFactory = _host.Services.GetRequiredService<SerialEditorDocumentSessionFactory>();
            MainWindow window = new(viewModel, editorCatalog, presenterCatalog, sessionFactory)
            {
                Width = viewModel.Settings.WindowWidth,
                Height = viewModel.Settings.WindowHeight
            };
            _mainWindow = window;
            desktop.MainWindow = window;
            window.Show();
            string demo = Path.Combine(AppContext.BaseDirectory, "profiles", "server-demo.json");
            string startupWorkspace = File.Exists(viewModel.Settings.DefaultWorkspaceLocation)
                ? viewModel.Settings.DefaultWorkspaceLocation : demo;
            if (File.Exists(startupWorkspace)) await viewModel.Workspace.LoadAsync(startupWorkspace).ConfigureAwait(true);
            desktop.Exit += async (_, _) => await StopHostAsync().ConfigureAwait(true);
        }
        base.OnFrameworkInitializationCompleted();
    }

    private async Task StopHostAsync()
    {
        if (_mainWindow is not null)
        {
            await _mainWindow.DisposeEditorViewsAsync().ConfigureAwait(true);
            _mainWindow = null;
        }
        if (_host is null) return;
        await _host.StopAsync().ConfigureAwait(true);
        if (_host is IAsyncDisposable asyncHost) await asyncHost.DisposeAsync().ConfigureAwait(true);
        else _host.Dispose();
        _host = null;
    }

    /// <summary>Applies the selected theme through application resources while keeping view models platform-neutral.</summary>
    internal static void ApplyAppearance(string theme, bool highContrast = false, int fontScalePercent = 100)
    {
        if (Current is null) return;
        bool light = StringComparer.Ordinal.Equals(theme, "Light") && !highContrast;
        Current.RequestedThemeVariant = light ? ThemeVariant.Light : ThemeVariant.Dark;
        if (Current.Styles.OfType<FluentTheme>().FirstOrDefault() is { } fluentTheme &&
            fluentTheme.Palettes.TryGetValue(ThemeVariant.Dark, out ColorPaletteResources? darkPalette))
            darkPalette.Accent = global::Avalonia.Media.Color.Parse(highContrast ? "#FFFF00" : "#1478F2");
        Current.Resources["StudioAppBackground"] = global::Avalonia.Media.Color.Parse(highContrast ? "#000000" : light ? "#F3F5F7" : "#111923");
        Current.Resources["StudioPanelBackground"] = global::Avalonia.Media.Color.Parse(highContrast ? "#000000" : light ? "#FFFFFF" : "#1B2431");
        Current.Resources["StudioBorder"] = global::Avalonia.Media.Color.Parse(highContrast ? "#FFFFFF" : light ? "#CBD3DE" : "#384454");
        Current.Resources["StudioPrimary"] = global::Avalonia.Media.Color.Parse(highContrast ? "#FFFF00" : "#1478F2");
        Current.Resources["StudioPrimaryForeground"] = global::Avalonia.Media.Color.Parse(highContrast ? "#000000" : "#FFFFFF");
        Current.Resources["StudioSuccess"] = global::Avalonia.Media.Color.Parse(highContrast ? "#00FF00" : "#27C752");
        Current.Resources["StudioSuccessForeground"] = global::Avalonia.Media.Color.Parse(highContrast ? "#000000" : "#FFFFFF");
        Current.Resources["StudioWarning"] = global::Avalonia.Media.Color.Parse(highContrast ? "#FFFF00" : "#F2B65D");
        Current.Resources["StudioError"] = global::Avalonia.Media.Color.Parse(highContrast ? "#FF8080" : "#F17680");
        Current.Resources["StudioTextPrimary"] = global::Avalonia.Media.Color.Parse(highContrast ? "#FFFFFF" : light ? "#17212D" : "#F1F5F9");
        Current.Resources["StudioTextSecondary"] = global::Avalonia.Media.Color.Parse(highContrast ? "#FFFFFF" : light ? "#586779" : "#A4B2C5");
        Current.Resources["StudioShellBackground"] = global::Avalonia.Media.Color.Parse(highContrast ? "#000000" : light ? "#E6EBF1" : "#151F2B");
        Current.Resources["StudioControlBackground"] = global::Avalonia.Media.Color.Parse(highContrast ? "#000000" : light ? "#E7ECF2" : "#17212D");
        foreach (int size in Enumerable.Range(9, 20))
            Current.Resources[$"StudioFontSize{size}"] = size * Math.Clamp(fontScalePercent, 80, 150) / 100d;
    }

    /// <summary>Applies the selected theme and font scale to Avalonia application resources.</summary>
    internal static void ApplyTheme(string theme, bool highContrast = false) => ApplyAppearance(theme, highContrast);

    internal static void BindFontSize(global::Avalonia.Controls.TextBlock textBlock, int size)
    {
        textBlock.FontSize = Current?.Resources[$"StudioFontSize{size}"] is double scaledSize ? scaledSize : size;
    }
}

internal sealed class AvaloniaStudioDispatcher : IStudioDispatcher
{
    public void Post(Action action) => global::Avalonia.Threading.Dispatcher.UIThread.Post(action);
}

// File selection is implemented through Avalonia's native async storage provider. Other
// unsupported dialogs safely cancel instead of returning paths or claiming approval.
internal sealed class AvaloniaStudioDialogs : IStudioDialogs, IStudioPluginTrustDialogs, IStudioVirtualPortDialogs
{
    public async ValueTask<StudioNewSimulatorRequest?> CreateSimulatorProfileAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime { MainWindow: { } owner }) return null;
        global::Avalonia.Controls.Window dialog = new()
        {
            Title = "Add simulator", Width = 440, Height = 300, MinWidth = 440, MinHeight = 300,
            MaxWidth = 440, MaxHeight = 300, CanResize = false,
            WindowStartupLocation = global::Avalonia.Controls.WindowStartupLocation.CenterOwner,
            Background = new global::Avalonia.Media.SolidColorBrush(global::Avalonia.Media.Color.Parse("#1B2431"))
        };
        global::Avalonia.Controls.TextBox name = new() { Text = "New Simulator", PlaceholderText = "Simulator name" };
        global::Avalonia.Controls.ComboBox transport = new() { ItemsSource = new[] { "HTTP", "Serial" }, SelectedIndex = 0, MinWidth = 120 };
        global::Avalonia.Controls.StackPanel content = new() { Margin = new global::Avalonia.Thickness(20), Spacing = 12 };
        global::Avalonia.Controls.TextBlock title = new() { Text = "Create a simulator profile", FontWeight = global::Avalonia.Media.FontWeight.SemiBold };
        App.BindFontSize(title, 20);
        content.Children.Add(title);
        content.Children.Add(new global::Avalonia.Controls.TextBlock { Text = "The profile is added to this workspace as an unsaved draft.", Foreground = new global::Avalonia.Media.SolidColorBrush(global::Avalonia.Media.Color.Parse("#A4B2C5")), TextWrapping = global::Avalonia.Media.TextWrapping.Wrap });
        content.Children.Add(new global::Avalonia.Controls.TextBlock { Text = "Name" });
        content.Children.Add(name);
        content.Children.Add(new global::Avalonia.Controls.TextBlock { Text = "Transport" });
        content.Children.Add(transport);
        global::Avalonia.Controls.StackPanel buttons = new() { Orientation = global::Avalonia.Layout.Orientation.Horizontal, HorizontalAlignment = global::Avalonia.Layout.HorizontalAlignment.Right, Spacing = 8 };
        global::Avalonia.Controls.Button cancel = new() { Content = "Cancel", MinWidth = 90 };
        global::Avalonia.Controls.Button create = new() { Content = "Add simulator", MinWidth = 110, Classes = { "primary" } };
        cancel.Click += (_, _) => dialog.Close(null);
        create.Click += (_, _) =>
        {
            if (!string.IsNullOrWhiteSpace(name.Text) && transport.SelectedItem is string selectedTransport)
                dialog.Close(new StudioNewSimulatorRequest(name.Text.Trim(), selectedTransport));
        };
        buttons.Children.Add(cancel);
        buttons.Children.Add(create);
        content.Children.Add(buttons);
        dialog.Content = content;
        using CancellationTokenRegistration registration = cancellationToken.Register(() =>
            global::Avalonia.Threading.Dispatcher.UIThread.Post(() => dialog.Close(null)));
        StudioNewSimulatorRequest? result = await dialog.ShowDialog<StudioNewSimulatorRequest?>(owner).ConfigureAwait(true);
        cancellationToken.ThrowIfCancellationRequested();
        return result;
    }

    public string? OpenWorkspace(string? initialDirectory) => null;
    public string? SaveWorkspace(string? initialDirectory) => null;
    public async ValueTask<string?> OpenWorkspaceAsync(string? initialDirectory, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime { MainWindow: { } owner }) return null;
        IReadOnlyList<IStorageFile> files = await owner.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            AllowMultiple = false,
            Title = "Open SimuKit workspace",
            FileTypeFilter = [new FilePickerFileType("SimuKit workspace (JSON)") { Patterns = ["*.json"] }]
        }).ConfigureAwait(true);
        cancellationToken.ThrowIfCancellationRequested();
        return files.FirstOrDefault()?.TryGetLocalPath();
    }
    public async ValueTask<string?> OpenSimulatorProfileAsync(string? initialDirectory, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime { MainWindow: { } owner }) return null;
        IReadOnlyList<IStorageFile> files = await owner.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            AllowMultiple = false,
            Title = "Import a SimuKit simulator profile",
            FileTypeFilter = [new FilePickerFileType("SimuKit simulator profile (JSON)") { Patterns = ["*.json"] }]
        }).ConfigureAwait(true);
        cancellationToken.ThrowIfCancellationRequested();
        return files.FirstOrDefault()?.TryGetLocalPath();
    }
    public async ValueTask<string?> SaveWorkspaceAsync(string? initialDirectory, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime { MainWindow: { } owner }) return null;
        IStorageFile? file = await owner.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            DefaultExtension = "json",
            SuggestedFileName = "workspace.json",
            Title = "Create SimuKit workspace",
            FileTypeChoices = [new FilePickerFileType("SimuKit workspace (JSON)") { Patterns = ["*.json"] }]
        }).ConfigureAwait(true);
        cancellationToken.ThrowIfCancellationRequested();
        return file?.TryGetLocalPath();
    }
    public string? SelectDirectory(string? initialDirectory) => null;
    public string? OpenSchema(string workspaceRoot) => null;
    public string? SelectPluginDirectory(string? initialDirectory) => null;
    public bool ConfirmPluginTrust(string directory, IReadOnlyList<string> pluginIds) => false;
    public async ValueTask<string?> SelectPluginDirectoryAsync(string? initialDirectory, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime { MainWindow: { } owner }) return null;
        global::Avalonia.Platform.Storage.IStorageFolder? suggestedStartLocation = null;
        if (!string.IsNullOrWhiteSpace(initialDirectory) && Path.IsPathFullyQualified(initialDirectory) && Directory.Exists(initialDirectory))
        {
            try
            {
                suggestedStartLocation = await owner.StorageProvider.TryGetFolderFromPathAsync(initialDirectory).ConfigureAwait(true);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
            {
                // A missing or inaccessible preference should not prevent the user from choosing another directory.
            }
        }
        IReadOnlyList<IStorageFolder> folders = await owner.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            AllowMultiple = false,
            Title = "Select plugin directory",
            SuggestedStartLocation = suggestedStartLocation
        }).ConfigureAwait(true);
        cancellationToken.ThrowIfCancellationRequested();
        return folders.FirstOrDefault()?.TryGetLocalPath();
    }
    public async ValueTask<bool> ConfirmPluginTrustAsync(string directory, IReadOnlyList<string> pluginIds, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime { MainWindow: { } owner }) return false;
        global::Avalonia.Controls.Window dialog = new()
        {
            Title = "Trust and load plugin code?", Width = 560, Height = 340, MinWidth = 560, MinHeight = 340,
            MaxWidth = 720, MaxHeight = 500, CanResize = true,
            WindowStartupLocation = global::Avalonia.Controls.WindowStartupLocation.CenterOwner,
            Background = new global::Avalonia.Media.SolidColorBrush(global::Avalonia.Media.Color.Parse("#1B2431"))
        };
        global::Avalonia.Controls.StackPanel content = new() { Margin = new global::Avalonia.Thickness(20), Spacing = 12 };
        content.Children.Add(new global::Avalonia.Controls.TextBlock
        {
            Text = "Plugins are executable code and will run inside SimuKit Studio with the current user's permissions. Only approve code from a source you trust.",
            TextWrapping = global::Avalonia.Media.TextWrapping.Wrap
        });
        global::Avalonia.Controls.TextBlock directoryLabel = new() { Text = $"Directory: {directory}", TextWrapping = global::Avalonia.Media.TextWrapping.Wrap, FontFamily = "Consolas" };
        App.BindFontSize(directoryLabel, 11);
        content.Children.Add(directoryLabel);
        global::Avalonia.Controls.ListBox plugins = new() { ItemsSource = pluginIds, MinHeight = 80 };
        content.Children.Add(plugins);
        global::Avalonia.Controls.StackPanel buttons = new() { Orientation = global::Avalonia.Layout.Orientation.Horizontal, HorizontalAlignment = global::Avalonia.Layout.HorizontalAlignment.Right, Spacing = 8 };
        global::Avalonia.Controls.Button cancel = new() { Content = "Cancel", MinWidth = 90 };
        global::Avalonia.Controls.Button approve = new() { Content = "Trust and load", MinWidth = 120, Classes = { "primary" } };
        cancel.Click += (_, _) => dialog.Close(false);
        approve.Click += (_, _) => dialog.Close(true);
        buttons.Children.Add(cancel);
        buttons.Children.Add(approve);
        content.Children.Add(buttons);
        dialog.Content = content;
        using CancellationTokenRegistration registration = cancellationToken.Register(() =>
            global::Avalonia.Threading.Dispatcher.UIThread.Post(() => dialog.Close(false)));
        bool result = await dialog.ShowDialog<bool>(owner).ConfigureAwait(true);
        cancellationToken.ThrowIfCancellationRequested();
        return result;
    }
    public bool ConfirmSerialEndpointAccess(string portName) => false;
    public async ValueTask<bool> ConfirmSerialEndpointAccessAsync(string portName, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime { MainWindow: { } owner }) return false;

        global::Avalonia.Controls.Window dialog = new()
        {
            Title = "Confirm serial endpoint access",
            Width = 480,
            Height = 190,
            MinWidth = 480,
            MinHeight = 190,
            MaxWidth = 480,
            MaxHeight = 190,
            CanResize = false,
            WindowStartupLocation = global::Avalonia.Controls.WindowStartupLocation.CenterOwner,
            Background = new global::Avalonia.Media.SolidColorBrush(global::Avalonia.Media.Color.Parse("#1B2431"))
        };
        dialog.Content = CreateSerialConfirmationContent(dialog, portName);
        using CancellationTokenRegistration registration = cancellationToken.Register(() =>
            global::Avalonia.Threading.Dispatcher.UIThread.Post(() => dialog.Close(false)));
        bool result = await dialog.ShowDialog<bool>(owner).ConfigureAwait(true);
        cancellationToken.ThrowIfCancellationRequested();
        return result;
    }
    public bool ConfirmDeleteOwnedVirtualPair(string clientPort, string simulatorPort) => false;
    public async ValueTask<bool> ConfirmDeleteOwnedVirtualPairAsync(string clientPort, string simulatorPort, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime { MainWindow: { } owner }) return false;
        global::Avalonia.Controls.Window dialog = new()
        {
            Title = "Delete owned virtual port pair?", Width = 500, Height = 230, MinWidth = 500, MinHeight = 230,
            MaxWidth = 500, MaxHeight = 230, CanResize = false,
            WindowStartupLocation = global::Avalonia.Controls.WindowStartupLocation.CenterOwner,
            Background = new global::Avalonia.Media.SolidColorBrush(global::Avalonia.Media.Color.Parse("#1B2431"))
        };
        global::Avalonia.Controls.StackPanel content = new() { Margin = new global::Avalonia.Thickness(20), Spacing = 12 };
        content.Children.Add(new global::Avalonia.Controls.TextBlock
        {
            Text = $"Delete the virtual pair {clientPort} ↔ {simulatorPort}? This pair is owned by this Studio process. External endpoints and reservations are never deleted.",
            TextWrapping = global::Avalonia.Media.TextWrapping.Wrap
        });
        global::Avalonia.Controls.StackPanel buttons = new() { Orientation = global::Avalonia.Layout.Orientation.Horizontal, HorizontalAlignment = global::Avalonia.Layout.HorizontalAlignment.Right, Spacing = 8 };
        global::Avalonia.Controls.Button cancel = new() { Content = "Keep pair", MinWidth = 90 };
        global::Avalonia.Controls.Button approve = new() { Content = "Delete owned pair", MinWidth = 130 };
        cancel.Click += (_, _) => dialog.Close(false);
        approve.Click += (_, _) => dialog.Close(true);
        buttons.Children.Add(cancel);
        buttons.Children.Add(approve);
        content.Children.Add(buttons);
        dialog.Content = content;
        using CancellationTokenRegistration registration = cancellationToken.Register(() =>
            global::Avalonia.Threading.Dispatcher.UIThread.Post(() => dialog.Close(false)));
        bool result = await dialog.ShowDialog<bool>(owner).ConfigureAwait(true);
        cancellationToken.ThrowIfCancellationRequested();
        return result;
    }
    public string? OpenTestReport(string? initialDirectory) => null;
    public async ValueTask<string?> OpenTestReportAsync(string? initialDirectory, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime { MainWindow: { } owner }) return null;
        IReadOnlyList<IStorageFile> files = await owner.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            AllowMultiple = false,
            Title = "Import a SimuKit JSON or JUnit XML report",
            FileTypeFilter = [new FilePickerFileType("Test reports") { Patterns = ["*.json", "*.xml"] }]
        }).ConfigureAwait(true);
        cancellationToken.ThrowIfCancellationRequested();
        return files.FirstOrDefault()?.TryGetLocalPath();
    }
    public string? SaveTestReport(string? initialDirectory, string format) => null;
    public async ValueTask<string?> SaveTestReportAsync(string? initialDirectory, string format, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime { MainWindow: { } owner }) return null;
        (string extension, string title, string description) = format switch
        {
            "html" => ("html", "Export HTML test report", "HTML report"),
            "junit" => ("xml", "Export JUnit XML report", "JUnit XML report"),
            _ => ("json", "Export SimuKit JSON report", "SimuKit JSON report")
        };
        IStorageFile? file = await owner.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            DefaultExtension = extension,
            SuggestedFileName = $"simukit-test-report.{extension}",
            Title = title,
            FileTypeChoices = [new FilePickerFileType(description) { Patterns = [$"*.{extension}"] }]
        }).ConfigureAwait(true);
        cancellationToken.ThrowIfCancellationRequested();
        return file?.TryGetLocalPath();
    }
    public string? SaveTraceExport(string? initialDirectory, string format) => null;
    public async ValueTask<string?> SaveTraceExportAsync(string? initialDirectory, string format, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime { MainWindow: { } owner }) return null;
        (string extension, string description) = format switch
        {
            "csv" => ("csv", "CSV trace metadata"),
            "text" => ("txt", "Plain text trace metadata"),
            _ => ("json", "JSON trace metadata")
        };
        IStorageFile? file = await owner.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            DefaultExtension = extension,
            SuggestedFileName = $"simukit-trace.{extension}",
            Title = "Export sanitized trace metadata",
            FileTypeChoices = [new FilePickerFileType(description) { Patterns = [$"*.{extension}"] }]
        }).ConfigureAwait(true);
        cancellationToken.ThrowIfCancellationRequested();
        return file?.TryGetLocalPath();
    }
    public string? OpenScenario(string workspaceRoot) => null;
    public async ValueTask<string?> OpenScenarioAsync(string workspaceRoot, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime { MainWindow: { } owner }) return null;
        IReadOnlyList<IStorageFile> files = await owner.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            AllowMultiple = false,
            Title = "Open scenario from workspace",
            FileTypeFilter = [new FilePickerFileType("SimuKit scenario (JSON)") { Patterns = ["*.json"] }]
        }).ConfigureAwait(true);
        cancellationToken.ThrowIfCancellationRequested();
        return files.FirstOrDefault()?.TryGetLocalPath();
    }
    public async ValueTask<string?> SaveScenarioAsync(string workspaceRoot, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime { MainWindow: { } owner }) return null;
        IStorageFile? file = await owner.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            DefaultExtension = "json",
            SuggestedFileName = "scenario.json",
            Title = "Save scenario in workspace",
            FileTypeChoices = [new FilePickerFileType("SimuKit scenario (JSON)") { Patterns = ["*.json"] }]
        }).ConfigureAwait(true);
        cancellationToken.ThrowIfCancellationRequested();
        return file?.TryGetLocalPath();
    }

    public bool ConfirmClearSimulatorTraceHistory() => false;
    public async ValueTask<bool> ConfirmClearSimulatorTraceHistoryAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime { MainWindow: { } owner }) return false;
        global::Avalonia.Controls.Window dialog = new()
        {
            Title = "Clear simulator trace history",
            Width = 520,
            Height = 230,
            MinWidth = 520,
            MinHeight = 230,
            MaxWidth = 520,
            MaxHeight = 230,
            CanResize = false,
            WindowStartupLocation = global::Avalonia.Controls.WindowStartupLocation.CenterOwner,
            Background = new global::Avalonia.Media.SolidColorBrush(global::Avalonia.Media.Color.Parse("#1B2431"))
        };
        global::Avalonia.Controls.StackPanel content = new() { Margin = new global::Avalonia.Thickness(20), Spacing = 14 };
        content.Children.Add(new global::Avalonia.Controls.TextBlock
        {
            Text = "Clear the active simulator's retained in-memory trace history? New records will continue to be collected. Persisted recording files will not be deleted.",
            TextWrapping = global::Avalonia.Media.TextWrapping.Wrap
        });
        global::Avalonia.Controls.StackPanel buttons = new()
        {
            Orientation = global::Avalonia.Layout.Orientation.Horizontal,
            HorizontalAlignment = global::Avalonia.Layout.HorizontalAlignment.Right,
            Spacing = 8
        };
        global::Avalonia.Controls.Button cancel = new() { Content = "Cancel", MinWidth = 88 };
        global::Avalonia.Controls.Button confirm = new() { Content = "Clear simulator history", MinWidth = 170, Classes = { "primary" } };
        cancel.Click += (_, _) => dialog.Close(false);
        confirm.Click += (_, _) => dialog.Close(true);
        buttons.Children.Add(cancel);
        buttons.Children.Add(confirm);
        content.Children.Add(buttons);
        dialog.Content = content;
        using CancellationTokenRegistration registration = cancellationToken.Register(() =>
            global::Avalonia.Threading.Dispatcher.UIThread.Post(() => dialog.Close(false)));
        bool result = await dialog.ShowDialog<bool>(owner).ConfigureAwait(true);
        cancellationToken.ThrowIfCancellationRequested();
        return result;
    }

    private static global::Avalonia.Controls.Control CreateSerialConfirmationContent(global::Avalonia.Controls.Window dialog, string portName)
    {
        global::Avalonia.Controls.StackPanel content = new() { Margin = new global::Avalonia.Thickness(20), Spacing = 14 };
        content.Children.Add(new global::Avalonia.Controls.TextBlock
        {
            Text = $"Studio will temporarily open {portName} using the selected profile settings, then release it. This can briefly affect software using that endpoint.",
            TextWrapping = global::Avalonia.Media.TextWrapping.Wrap
        });
        global::Avalonia.Controls.StackPanel buttons = new()
        {
            Orientation = global::Avalonia.Layout.Orientation.Horizontal,
            HorizontalAlignment = global::Avalonia.Layout.HorizontalAlignment.Right,
            Spacing = 8
        };
        global::Avalonia.Controls.Button cancel = new() { Content = "Cancel", MinWidth = 88 };
        global::Avalonia.Controls.Button confirm = new() { Content = "Open temporarily", MinWidth = 130, Classes = { "primary" } };
        cancel.Click += (_, _) => dialog.Close(false);
        confirm.Click += (_, _) => dialog.Close(true);
        buttons.Children.Add(cancel);
        buttons.Children.Add(confirm);
        content.Children.Add(buttons);
        return content;
    }
}
