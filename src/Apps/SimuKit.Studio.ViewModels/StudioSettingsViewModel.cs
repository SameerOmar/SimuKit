using System.Collections.Immutable;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SimuKit.Studio.Core;

namespace SimuKit.Studio.ViewModels;

/// <summary>Edits and persists application-level user preferences separately from portable profiles.</summary>
public partial class StudioSettingsViewModel : ObservableObject
{
    private readonly IStudioUserSettingsService _settings;
    private readonly WorkspaceViewModel _workspace;
    private readonly ProviderManagerViewModel _providers;
    private readonly ScenarioViewModel _scenario;
    private readonly PluginManagerViewModel _plugins;

    /// <summary>Creates the settings editor over Studio user preferences and supported runtime defaults.</summary>
    public StudioSettingsViewModel(IStudioUserSettingsService settings, WorkspaceViewModel workspace,
        ProviderManagerViewModel providers, ScenarioViewModel scenario, PluginManagerViewModel plugins)
    {
        _settings = settings;
        _workspace = workspace;
        _providers = providers;
        _scenario = scenario;
        _plugins = plugins;
    }

    /// <summary>Supported application theme variants.</summary>
    public IReadOnlyList<string> Themes { get; } = ["Dark", "Light"];
    /// <summary>Supported logging thresholds.</summary>
    public IReadOnlyList<string> LoggingLevels { get; } = ["Trace", "Debug", "Information", "Warning", "Error", "Critical"];
    /// <summary>Resolved per-user settings JSON file.</summary>
    public string SettingsPath => _settings.SettingsPath;
    /// <summary>Status and persistence diagnostics.</summary>
    [ObservableProperty] private string _status = "Settings have not been loaded.";
    /// <summary>Selected app theme.</summary>
    [ObservableProperty] private string _theme = "Dark";
    /// <summary>Whether to use Studio's high-contrast palette.</summary>
    [ObservableProperty] private bool _highContrast;
    /// <summary>Application font scale percentage.</summary>
    [ObservableProperty] private int _fontScalePercent = 100;
    /// <summary>Default workspace path opened at startup when it exists.</summary>
    [ObservableProperty] private string _defaultWorkspaceLocation = string.Empty;
    /// <summary>Plugin discovery directories, one absolute path per line.</summary>
    [ObservableProperty] private string _pluginDiscoveryDirectoriesText = string.Empty;
    /// <summary>Preferred provider identifier used on the next provider refresh.</summary>
    [ObservableProperty] private string _preferredVirtualPortProvider = string.Empty;
    /// <summary>Timeout offered to newly created scenario documents.</summary>
    [ObservableProperty] private int _defaultSimulationTimeoutSeconds = 30;
    /// <summary>Application logging threshold preference.</summary>
    [ObservableProperty] private string _loggingLevel = "Information";
    /// <summary>Maximum trace rows surfaced by the Studio communication view.</summary>
    [ObservableProperty] private int _communicationHistoryLimit = 2_000;
    /// <summary>Whether Logs &amp; Traces should follow the latest record.</summary>
    [ObservableProperty] private bool _trafficAutoScroll = true;
    /// <summary>Whether Studio asks before clearing retained simulator trace history.</summary>
    [ObservableProperty] private bool _confirmDestructiveActions = true;
    /// <summary>Last persisted recent workspace paths.</summary>
    [ObservableProperty] private string _recentWorkspacesText = "No recent workspaces";
    /// <summary>Last persisted recently selected profile references.</summary>
    [ObservableProperty] private string _recentSimulatorProfilesText = "No recent simulator profiles";
    /// <summary>Current saved window size.</summary>
    [ObservableProperty] private double _windowWidth = 1536;
    /// <summary>Current saved window size.</summary>
    [ObservableProperty] private double _windowHeight = 1024;
    /// <summary>Raised after saved appearance preferences change so the desktop host can apply its palette.</summary>
    public event Action<string, bool, int>? AppearanceChanged;

    /// <summary>Loads and applies validated preferences at application startup.</summary>
    public async Task LoadAsync(CancellationToken cancellationToken = default)
    {
        StudioUserSettings settings = await _settings.LoadAsync(cancellationToken).ConfigureAwait(true);
        SetFrom(settings);
        ApplyRuntimePreferences(settings);
        Status = _settings.LastLoadDiagnostic ?? $"Loaded user settings from {SettingsPath}.";
    }

    /// <summary>Saves and applies the edited user preferences.</summary>
    [RelayCommand]
    private async Task SaveAsync(CancellationToken cancellationToken)
    {
        try
        {
            StudioUserSettings old = _settings.Current;
            string[] pluginDirectories = ParseLines(PluginDiscoveryDirectoriesText, 32, 4096, nameof(PluginDiscoveryDirectoriesText));
            StudioUserSettings updated = StudioUserSettingsService.Validate(old with
            {
                Theme = Theme,
                HighContrast = HighContrast,
                FontScalePercent = FontScalePercent,
                DefaultWorkspaceLocation = DefaultWorkspaceLocation.Trim(),
                PluginDiscoveryDirectories = pluginDirectories,
                PreferredVirtualPortProvider = PreferredVirtualPortProvider.Trim(),
                DefaultSimulationTimeoutSeconds = DefaultSimulationTimeoutSeconds,
                LoggingLevel = LoggingLevel,
                CommunicationHistoryLimit = CommunicationHistoryLimit,
                TrafficAutoScroll = TrafficAutoScroll,
                ConfirmDestructiveActions = ConfirmDestructiveActions,
                RecentWorkspaces = AddRecent(_workspace.Document?.FullPath, old.RecentWorkspaces, 20),
                RecentSimulatorProfiles = AddRecent(_workspace.SelectedProfile?.Reference, old.RecentSimulatorProfiles, 50),
                WindowWidth = WindowWidth,
                WindowHeight = WindowHeight
            });
            await _settings.SaveAsync(updated, cancellationToken).ConfigureAwait(true);
            ApplyRuntimePreferences(updated);
            SetFrom(updated);
            AppearanceChanged?.Invoke(updated.Theme, updated.HighContrast, updated.FontScalePercent);
            Status = $"Settings saved to {SettingsPath}.";
        }
        catch (Exception exception) when (exception is InvalidDataException or IOException or UnauthorizedAccessException or ArgumentException)
        { Status = $"Settings were not saved: {exception.Message}"; }
    }

    /// <summary>Restores and persists default Studio preferences.</summary>
    [RelayCommand]
    private async Task ResetAsync(CancellationToken cancellationToken)
    {
        try
        {
            StudioUserSettings defaults = await _settings.ResetAsync(cancellationToken).ConfigureAwait(true);
            SetFrom(defaults);
            ApplyRuntimePreferences(defaults);
            AppearanceChanged?.Invoke(defaults.Theme, defaults.HighContrast, defaults.FontScalePercent);
            Status = "Studio settings were reset to defaults.";
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        { Status = $"Settings could not be reset: {exception.Message}"; }
    }

    /// <summary>Saves actual window dimensions together with persisted settings when the app closes.</summary>
    public async Task SaveWindowBoundsAsync(double width, double height, CancellationToken cancellationToken = default)
    {
        if (!double.IsFinite(width) || !double.IsFinite(height) || width < 800 || height < 600) return;
        StudioUserSettings settings = _settings.Current with { WindowWidth = width, WindowHeight = height };
        await _settings.SaveAsync(settings, cancellationToken).ConfigureAwait(false);
        WindowWidth = width;
        WindowHeight = height;
    }

    private void SetFrom(StudioUserSettings settings)
    {
        Theme = settings.Theme;
        HighContrast = settings.HighContrast;
        FontScalePercent = settings.FontScalePercent;
        DefaultWorkspaceLocation = settings.DefaultWorkspaceLocation;
        PluginDiscoveryDirectoriesText = string.Join(Environment.NewLine, settings.PluginDiscoveryDirectories);
        PreferredVirtualPortProvider = settings.PreferredVirtualPortProvider;
        DefaultSimulationTimeoutSeconds = settings.DefaultSimulationTimeoutSeconds;
        LoggingLevel = settings.LoggingLevel;
        CommunicationHistoryLimit = settings.CommunicationHistoryLimit;
        TrafficAutoScroll = settings.TrafficAutoScroll;
        ConfirmDestructiveActions = settings.ConfirmDestructiveActions;
        RecentWorkspacesText = settings.RecentWorkspaces.Length == 0 ? "No recent workspaces" : string.Join(Environment.NewLine, settings.RecentWorkspaces);
        RecentSimulatorProfilesText = settings.RecentSimulatorProfiles.Length == 0 ? "No recent simulator profiles" : string.Join(Environment.NewLine, settings.RecentSimulatorProfiles);
        WindowWidth = settings.WindowWidth;
        WindowHeight = settings.WindowHeight;
    }

    private void ApplyRuntimePreferences(StudioUserSettings settings)
    {
        _workspace.TrafficAutoScroll = settings.TrafficAutoScroll;
        _workspace.ConfirmDestructiveActions = settings.ConfirmDestructiveActions;
        _workspace.TrafficHistoryLimit = settings.CommunicationHistoryLimit;
        _scenario.DefaultTimeoutMilliseconds = checked(settings.DefaultSimulationTimeoutSeconds * 1000);
        if (!string.IsNullOrWhiteSpace(settings.PreferredVirtualPortProvider))
            _providers.SelectedProviderId = settings.PreferredVirtualPortProvider;
        _plugins.PreferredPluginDirectory = settings.PluginDiscoveryDirectories.FirstOrDefault() ?? string.Empty;
    }

    private static string[] ParseLines(string text, int maximumCount, int maximumLength, string name)
    {
        string[] values = text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (values.Length > maximumCount || values.Any(value => value.Length > maximumLength))
            throw new InvalidDataException($"{name} contains too many or overlong entries.");
        return values;
    }

    private static string[] AddRecent(string? current, string[] recent, int maximum)
    {
        if (string.IsNullOrWhiteSpace(current)) return recent;
        return new[] { current }.Concat(recent.Where(item => !StringComparer.OrdinalIgnoreCase.Equals(item, current)))
            .Take(maximum).ToArray();
    }
}
