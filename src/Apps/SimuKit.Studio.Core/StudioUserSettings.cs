namespace SimuKit.Studio.Core;

/// <summary>Portable per-user preferences for the desktop Studio host.</summary>
public sealed record StudioUserSettings
{
    /// <summary>Current settings document version.</summary>
    public const int CurrentVersion = 1;

    /// <summary>Settings schema version used to recover incompatible documents.</summary>
    public int Version { get; init; } = CurrentVersion;
    /// <summary>Application theme preference.</summary>
    public string Theme { get; init; } = "Dark";
    /// <summary>Whether Studio uses its high-contrast application palette.</summary>
    public bool HighContrast { get; init; }
    /// <summary>Application font scale percentage, from 80 to 150.</summary>
    public int FontScalePercent { get; init; } = 100;
    /// <summary>Default workspace file path used at application startup.</summary>
    public string DefaultWorkspaceLocation { get; init; } = string.Empty;
    /// <summary>Most recently opened workspace paths, newest first.</summary>
    public string[] RecentWorkspaces { get; init; } = [];
    /// <summary>Most recently selected simulator profile references.</summary>
    public string[] RecentSimulatorProfiles { get; init; } = [];
    /// <summary>Explicit plugin discovery directories for future plugin catalog refreshes.</summary>
    public string[] PluginDiscoveryDirectories { get; init; } = [];
    /// <summary>Preferred virtual serial provider identifier.</summary>
    public string PreferredVirtualPortProvider { get; init; } = string.Empty;
    /// <summary>Default timeout, in seconds, offered to new simulation operations.</summary>
    public int DefaultSimulationTimeoutSeconds { get; init; } = 30;
    /// <summary>Minimum log level preference.</summary>
    public string LoggingLevel { get; init; } = "Information";
    /// <summary>Requested maximum communication history rows retained by Studio views.</summary>
    public int CommunicationHistoryLimit { get; init; } = 2_000;
    /// <summary>Whether the communication view follows the newest record.</summary>
    public bool TrafficAutoScroll { get; init; } = true;
    /// <summary>Whether Studio asks before clearing retained simulator trace history.</summary>
    public bool ConfirmDestructiveActions { get; init; } = true;
    /// <summary>Last non-minimized Studio window width in simulator-independent pixels.</summary>
    public double WindowWidth { get; init; } = 1536;
    /// <summary>Last non-minimized Studio window height in simulator-independent pixels.</summary>
    public double WindowHeight { get; init; } = 1024;
}
