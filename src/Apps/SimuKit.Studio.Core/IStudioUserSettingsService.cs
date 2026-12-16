namespace SimuKit.Studio.Core;

/// <summary>Loads and atomically persists per-user Studio settings.</summary>
public interface IStudioUserSettingsService
{
    /// <summary>Resolved per-user JSON settings path.</summary>
    string SettingsPath { get; }
    /// <summary>Most recently loaded or saved validated settings.</summary>
    StudioUserSettings Current { get; }
    /// <summary>Diagnostic from a malformed or incompatible settings file, if recovery was required.</summary>
    string? LastLoadDiagnostic { get; }
    /// <summary>Loads settings, returning defaults if no file exists or recovery is required.</summary>
    Task<StudioUserSettings> LoadAsync(CancellationToken cancellationToken = default);
    /// <summary>Validates and atomically writes settings to the per-user file.</summary>
    Task SaveAsync(StudioUserSettings settings, CancellationToken cancellationToken = default);
    /// <summary>Replaces persisted preferences with defaults.</summary>
    Task<StudioUserSettings> ResetAsync(CancellationToken cancellationToken = default);
}
