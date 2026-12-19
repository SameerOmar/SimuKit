using System.Text.Json;

namespace SimuKit.Studio.Core;

/// <summary>Versioned JSON implementation of per-user Studio settings persistence.</summary>
public sealed class StudioUserSettingsService : IStudioUserSettingsService
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true, PropertyNameCaseInsensitive = true, MaxDepth = 16 };
    private static readonly HashSet<string> Themes = new(StringComparer.Ordinal) { "Dark", "Light" };
    private static readonly HashSet<string> Levels = new(StringComparer.Ordinal) { "Trace", "Debug", "Information", "Warning", "Error", "Critical" };
    private readonly SemaphoreSlim _gate = new(1, 1);

    /// <summary>Creates the settings service at the platform's per-user application data location.</summary>
    public StudioUserSettingsService() : this(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SimuKit", "Studio", "settings.json")) { }

    /// <summary>Creates a settings service at an explicit path, primarily for isolated host configurations and tests.</summary>
    public StudioUserSettingsService(string settingsPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(settingsPath);
        SettingsPath = Path.GetFullPath(settingsPath);
        Current = new StudioUserSettings();
    }

    /// <inheritdoc />
    public string SettingsPath { get; }
    /// <inheritdoc />
    public StudioUserSettings Current { get; private set; }
    /// <inheritdoc />
    public string? LastLoadDiagnostic { get; private set; }

    /// <inheritdoc />
    public async Task<StudioUserSettings> LoadAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            LastLoadDiagnostic = null;
            if (!File.Exists(SettingsPath)) return Current = new StudioUserSettings();
            try
            {
                FileStream stream = new(SettingsPath, FileMode.Open, FileAccess.Read, FileShare.Read, 16 * 1024, useAsync: true);
                await using (stream.ConfigureAwait(false))
                {
                    if (stream.Length > 256 * 1024) throw new InvalidDataException("Studio settings exceed the 256 KiB limit.");
                    StudioUserSettings? loaded = await JsonSerializer.DeserializeAsync<StudioUserSettings>(stream, JsonOptions, cancellationToken).ConfigureAwait(false);
                    if (loaded is null) throw new InvalidDataException("Studio settings document is empty.");
                    if (loaded.Version != StudioUserSettings.CurrentVersion)
                    {
                        LastLoadDiagnostic = $"Settings version {loaded.Version} is not supported; defaults were loaded. The original file was preserved.";
                        return Current = new StudioUserSettings();
                    }
                    Current = Validate(loaded);
                    return Current;
                }
            }
            catch (Exception exception) when (exception is JsonException or InvalidDataException or IOException or UnauthorizedAccessException or ArgumentException)
            {
                LastLoadDiagnostic = $"Could not load Studio settings; defaults were loaded and the original file was preserved. {exception.Message}";
                return Current = new StudioUserSettings();
            }
        }
        finally { _gate.Release(); }
    }

    /// <inheritdoc />
    public async Task SaveAsync(StudioUserSettings settings, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(settings);
        StudioUserSettings validated = Validate(settings);
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        string temporaryPath = SettingsPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            string? directory = Path.GetDirectoryName(SettingsPath);
            if (string.IsNullOrEmpty(directory)) throw new InvalidDataException("Settings path must have a parent directory.");
            Directory.CreateDirectory(directory);
            FileStream stream = new(temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 16 * 1024, useAsync: true);
            await using (stream.ConfigureAwait(false))
            {
                await JsonSerializer.SerializeAsync(stream, validated, JsonOptions, cancellationToken).ConfigureAwait(false);
                await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
                stream.Flush(flushToDisk: true);
            }
            cancellationToken.ThrowIfCancellationRequested();
            File.Move(temporaryPath, SettingsPath, overwrite: true);
            Current = validated;
            LastLoadDiagnostic = null;
        }
        finally
        {
            if (File.Exists(temporaryPath)) File.Delete(temporaryPath);
            _gate.Release();
        }
    }

    /// <inheritdoc />
    public async Task<StudioUserSettings> ResetAsync(CancellationToken cancellationToken = default)
    {
        StudioUserSettings defaults = new();
        await SaveAsync(defaults, cancellationToken).ConfigureAwait(false);
        return defaults;
    }

    /// <summary>Validates persisted values and bounds collections and window dimensions.</summary>
    public static StudioUserSettings Validate(StudioUserSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (settings.Version != StudioUserSettings.CurrentVersion) throw new InvalidDataException($"Settings version must be {StudioUserSettings.CurrentVersion}.");
        if (!Themes.Contains(settings.Theme)) throw new InvalidDataException("Theme must be Dark or Light.");
        if (settings.FontScalePercent is < 80 or > 150) throw new InvalidDataException("Font scale must be from 80 to 150 percent.");
        if (!Levels.Contains(settings.LoggingLevel)) throw new InvalidDataException("Logging level is not recognized.");
        if (settings.DefaultSimulationTimeoutSeconds is < 1 or > 86_400) throw new InvalidDataException("Default simulation timeout must be from 1 to 86400 seconds.");
        if (settings.CommunicationHistoryLimit is < 100 or > 100_000) throw new InvalidDataException("Communication history limit must be from 100 to 100000 records.");
        if (!double.IsFinite(settings.WindowWidth) || settings.WindowWidth is < 800 or > 7680) throw new InvalidDataException("Window width is outside the supported range.");
        if (!double.IsFinite(settings.WindowHeight) || settings.WindowHeight is < 600 or > 4320) throw new InvalidDataException("Window height is outside the supported range.");
        ValidateText(settings.DefaultWorkspaceLocation, nameof(settings.DefaultWorkspaceLocation), 4096);
        ValidateText(settings.PreferredVirtualPortProvider, nameof(settings.PreferredVirtualPortProvider), 256);
        ValidateList(settings.RecentWorkspaces, nameof(settings.RecentWorkspaces), 20, 4096);
        ValidateList(settings.RecentSimulatorProfiles, nameof(settings.RecentSimulatorProfiles), 50, 512);
        ValidateList(settings.PluginDiscoveryDirectories, nameof(settings.PluginDiscoveryDirectories), 32, 4096);
        return settings with
        {
            RecentWorkspaces = settings.RecentWorkspaces.Distinct(StringComparer.OrdinalIgnoreCase).Take(20).ToArray(),
            RecentSimulatorProfiles = settings.RecentSimulatorProfiles.Distinct(StringComparer.OrdinalIgnoreCase).Take(50).ToArray(),
            PluginDiscoveryDirectories = settings.PluginDiscoveryDirectories.Distinct(StringComparer.OrdinalIgnoreCase).Take(32).ToArray()
        };
    }

    private static void ValidateList(string[] values, string name, int maximumCount, int maximumLength)
    {
        ArgumentNullException.ThrowIfNull(values, name);
        if (values.Length > maximumCount) throw new InvalidDataException($"{name} cannot contain more than {maximumCount} entries.");
        foreach (string value in values) ValidateText(value, name, maximumLength);
    }

    private static void ValidateText(string value, string name, int maximumLength)
    {
        ArgumentNullException.ThrowIfNull(value, name);
        if (value.Length > maximumLength || value.Contains('\0')) throw new InvalidDataException($"{name} is invalid or too long.");
    }
}
