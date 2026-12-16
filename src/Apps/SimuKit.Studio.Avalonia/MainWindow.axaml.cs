using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia;
using System.Diagnostics;
using SimuKit.Studio.Avalonia.Contracts;
using SimuKit.Studio.Extensions;
using SimuKit.Studio.Hosting;
using SimuKit.Studio.ViewModels;
using SimuKit.UI.Avalonia.Controls;

namespace SimuKit.Studio.Avalonia;

/// <summary>Production Avalonia shell window for the migration milestone.</summary>
public partial class MainWindow : Window
{
    private readonly StudioShellViewModel? _viewModel;
    private readonly StudioEditorCatalog? _editorCatalog;
    private readonly AvaloniaStudioEditorPresenterCatalog? _presenterCatalog;
    private readonly SerialEditorDocumentSessionFactory? _sessionFactory;
    private readonly HashSet<IAsyncDisposable> _editorViewLifetimes = [];
    private Task? _editorCleanup;

    /// <summary>Creates the window for Avalonia's compiled XAML resource loader.</summary>
    public MainWindow() => InitializeComponent();

    /// <summary>Creates the shell and its built-in Serial presenter for headless rendering and standalone use.</summary>
    public MainWindow(StudioShellViewModel viewModel) : this(viewModel, CreateEditorServices(viewModel)) { }

    private MainWindow(StudioShellViewModel viewModel, LocalEditorServices services)
        : this(viewModel, services.Contributions, services.Presenters, services.Sessions) { }

    /// <summary>Creates the production shell with host-discovered editor contributions and Avalonia presenters.</summary>
    public MainWindow(StudioShellViewModel viewModel, StudioEditorCatalog editorCatalog,
        AvaloniaStudioEditorPresenterCatalog presenterCatalog, SerialEditorDocumentSessionFactory sessionFactory)
        : this()
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        ArgumentNullException.ThrowIfNull(editorCatalog);
        ArgumentNullException.ThrowIfNull(presenterCatalog);
        ArgumentNullException.ThrowIfNull(sessionFactory);
        if (!editorCatalog.TryResolve("studio.editor.serial", out _))
            throw new InvalidOperationException("The built-in Serial editor contribution is not registered.");
        _viewModel = viewModel;
        _editorCatalog = editorCatalog;
        _presenterCatalog = presenterCatalog;
        _sessionFactory = sessionFactory;
        DataContext = viewModel;
        viewModel.PropertyChanged += ShellPropertyChanged;
        viewModel.Workspace.PropertyChanged += WorkspacePropertyChanged;
        Closed += WindowClosed;
        UpdateEditorRoute();
    }

    private static LocalEditorServices CreateEditorServices(StudioShellViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        StudioEditorCatalog contributions = new([new BuiltInSerialEditorContribution()]);
        SerialEditorDocumentSessionFactory sessions = new(viewModel.Workspace);
        AvaloniaStudioEditorPresenterCatalog presenters = new(contributions.Contributions,
            [new BuiltInSerialEditorPresenter(viewModel, sessions)]);
        return new LocalEditorServices(contributions, presenters, sessions);
    }

    private void ShellPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(StudioShellViewModel.SelectedModule)) UpdateEditorRoute();
    }

    private void WorkspacePropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(WorkspaceViewModel.SelectedProfile) &&
            _viewModel?.IsSerialEditorSelected == true && EditorPresenterContent.Content is not SimuKit.Studio.Avalonia.Views.SerialEditorView)
            UpdateEditorRoute();
    }

    private void UpdateEditorRoute()
    {
        if (_viewModel?.IsDevicesSelected == true)
        {
            EditorPresenterContent.IsVisible = true;
            SetEditorContent(new SimuKit.Studio.Avalonia.Views.DevicesView(_viewModel));
            return;
        }
        if (_viewModel?.IsProfilesSelected == true)
        {
            EditorPresenterContent.IsVisible = true;
            SetEditorContent(new SimuKit.Studio.Avalonia.Views.ProfilesView(_viewModel));
            return;
        }
        if (_viewModel?.IsScenariosSelected == true)
        {
            EditorPresenterContent.IsVisible = true;
            SetEditorContent(new SimuKit.Studio.Avalonia.Views.ScenariosView(_viewModel));
            return;
        }
        if (_viewModel?.IsReportsSelected == true)
        {
            EditorPresenterContent.IsVisible = true;
            SetEditorContent(new SimuKit.Studio.Avalonia.Views.TestSessionsView(_viewModel));
            return;
        }
        if (_viewModel?.IsTrafficSelected == true)
        {
            EditorPresenterContent.IsVisible = true;
            SetEditorContent(new SimuKit.Studio.Avalonia.Views.LogsTracesView(_viewModel));
            return;
        }
        if (_viewModel?.IsFaultsSelected == true)
        {
            EditorPresenterContent.IsVisible = true;
            SetEditorContent(new SimuKit.Studio.Avalonia.Views.FaultInjectionView(_viewModel));
            return;
        }
        if (_viewModel?.IsPluginsSelected == true)
        {
            EditorPresenterContent.IsVisible = true;
            SetEditorContent(new SimuKit.Studio.Avalonia.Views.PluginsView(_viewModel));
            return;
        }
        if (_viewModel?.IsPortsSelected == true)
        {
            EditorPresenterContent.IsVisible = true;
            SetEditorContent(new SimuKit.Studio.Avalonia.Views.VirtualPortsView(_viewModel));
            return;
        }
        if (_viewModel?.IsSettingsSelected == true)
        {
            EditorPresenterContent.IsVisible = true;
            SetEditorContent(new SimuKit.Studio.Avalonia.Views.SettingsView(_viewModel));
            return;
        }
        if (_viewModel?.IsLiveControlsSelected == true)
        {
            EditorPresenterContent.IsVisible = true;
            SetEditorContent(new SimuKit.Studio.Avalonia.Views.LiveControlsView(_viewModel));
            return;
        }
        if (_viewModel?.IsRulesDesignerSelected == true)
        {
            EditorPresenterContent.IsVisible = true;
            SetEditorContent(new SimuKit.Studio.Avalonia.Views.RulesDesignerView(_viewModel));
            return;
        }
        if (_viewModel?.IsStateDesignerSelected == true)
        {
            EditorPresenterContent.IsVisible = true;
            SetEditorContent(new SimuKit.Studio.Avalonia.Views.StateDesignerView(_viewModel));
            return;
        }
        if (_viewModel?.IsHttpEditorSelected == true)
        {
            EditorPresenterContent.IsVisible = true;
            SetEditorContent(new SimuKit.Studio.Avalonia.Views.HttpEditorView(_viewModel));
            return;
        }
        if (_viewModel?.IsProtocolDesignerSelected == true)
        {
            EditorPresenterContent.IsVisible = true;
            SetEditorContent(new SimuKit.Studio.Avalonia.Views.ProtocolDesignerView(_viewModel));
            return;
        }
        if (_viewModel?.IsSerialEditorSelected != true)
        {
            EditorPresenterContent.IsVisible = false;
            SetEditorContent(null);
            return;
        }

        EditorPresenterContent.IsVisible = true;

        if (_viewModel.Workspace.SelectedProfile is null)
        {
            SetEditorContent(new TextBlock
            {
                Text = "Open a workspace and select a device profile to use the Serial editor.",
                Margin = new global::Avalonia.Thickness(24),
                TextWrapping = global::Avalonia.Media.TextWrapping.Wrap
            });
            return;
        }

        const string editorId = "studio.editor.serial";
        if (_editorCatalog is null || !_editorCatalog.TryResolve(editorId, out _) || _presenterCatalog is null)
        {
            SetEditorContent(new TextBlock { Text = "The Serial editor contribution is unavailable." });
            return;
        }

        IStudioEditorDocumentSession? document = null;
        try
        {
            document = _sessionFactory!.CreateForSelectedProfile();
            SetEditorContent(_presenterCatalog.CreateView(editorId, document));
        }
        catch (Exception exception) when (exception is InvalidOperationException or System.Text.Json.JsonException or InvalidDataException)
        {
            if (document is not null) _editorViewLifetimes.Add(new DocumentSessionLifetime(document));
            SetEditorContent(new TextBlock
            {
                Text = $"The Serial editor could not open this profile: {exception.Message}",
                Margin = new global::Avalonia.Thickness(24),
                TextWrapping = global::Avalonia.Media.TextWrapping.Wrap
            });
        }
    }

    private void SetEditorContent(Control? content)
    {
        if (EditorPresenterContent.Content is Control previous && !ReferenceEquals(previous, content) && previous is IAsyncDisposable lifetime)
            _editorViewLifetimes.Add(lifetime);
        EditorPresenterContent.Content = content;
    }

    private async void WindowClosed(object? sender, EventArgs e)
    {
        if (_viewModel is not null && Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime)
        {
            try { await _viewModel.Settings.SaveWindowBoundsAsync(Width, Height).ConfigureAwait(true); }
            catch (Exception exception) { Trace.TraceError("Studio window settings could not be saved: {0}", exception); }
        }
        await DisposeEditorViewsAsync().ConfigureAwait(true);
        if (_viewModel is not null)
        {
            _viewModel.PropertyChanged -= ShellPropertyChanged;
            _viewModel.Workspace.PropertyChanged -= WorkspacePropertyChanged;
        }
    }

    /// <summary>Detaches active editor views and awaits their asynchronous cleanup.</summary>
    public ValueTask DisposeEditorViewsAsync()
    {
        if (_editorCleanup is not null) return new ValueTask(_editorCleanup);
        if (EditorPresenterContent.Content is Control current && current is IAsyncDisposable lifetime)
            _editorViewLifetimes.Add(lifetime);
        EditorPresenterContent.Content = null;
        _editorCleanup = DisposeEditorViewsCoreAsync();
        return new ValueTask(_editorCleanup);
    }

    private async Task DisposeEditorViewsCoreAsync()
    {
        foreach (IAsyncDisposable editorLifetime in _editorViewLifetimes)
        {
            try { await editorLifetime.DisposeAsync().ConfigureAwait(true); }
            catch (Exception exception) { Trace.TraceError("Studio editor view cleanup failed: {0}", exception); }
        }
        _editorViewLifetimes.Clear();
    }

    private void MinimizeWindow(object? sender, global::Avalonia.Interactivity.RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void ToggleMaximizeWindow(object? sender, global::Avalonia.Interactivity.RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void CloseWindow(object? sender, global::Avalonia.Interactivity.RoutedEventArgs e) => Close();

    private void BeginWindowDrag(object? sender, global::Avalonia.Input.PointerPressedEventArgs e)
    {
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) BeginMoveDrag(e);
    }

    private sealed record LocalEditorServices(
        StudioEditorCatalog Contributions,
        AvaloniaStudioEditorPresenterCatalog Presenters,
        SerialEditorDocumentSessionFactory Sessions);

    private sealed class DocumentSessionLifetime(IStudioEditorDocumentSession document) : IAsyncDisposable
    {
        public ValueTask DisposeAsync()
        {
            document.Discard();
            return document.DisposeAsync();
        }
    }
}
