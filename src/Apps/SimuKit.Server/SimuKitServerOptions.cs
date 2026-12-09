// -----------------------------------------------------------------------
//  <copyright file="SimuKitServerOptions.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Collections.Immutable;
using System.Globalization;
using System.Net;
using System.Text.Json;

namespace SimuKit.Server;

/// <summary>Validated management API binding, identity, workspace and resource limits.</summary>
public sealed record SimuKitServerOptions
{
    /// <summary>Creates server settings. All limits are explicit and finite.</summary>
    public SimuKitServerOptions(
        string profileRoot,
        IReadOnlyDictionary<string, string> approvedWorkspaces,
        IReadOnlyList<ServerApiKey> apiKeys,
        IPAddress? bindAddress = null,
        int port = 8080,
        bool allowRemoteBinding = false,
        string? certificatePath = null,
        string? certificatePassword = null,
        int maximumRequestBodyBytes = 1_048_576,
        int maximumSessions = 20,
        int maximumSessionsPerOwner = 4,
        TimeSpan? sessionTtl = null,
        TimeSpan? cleanupInterval = null,
        int maximumDiagnosticStreams = 32,
        int maximumDiagnosticStreamsPerOwner = 4,
        int maximumEventsPerRequest = 64,
        int maximumVariableJsonBytes = 65_536,
        TimeSpan? idleTtl = null,
        string? advertisedManagementAddress = null)
    {
        ProfileRoot = Path.GetFullPath(profileRoot);
        ApprovedWorkspaces = approvedWorkspaces.ToImmutableDictionary(StringComparer.Ordinal);
        ApiKeys = apiKeys.ToImmutableArray();
        BindAddress = bindAddress ?? IPAddress.Loopback;
        Port = port;
        AllowRemoteBinding = allowRemoteBinding;
        CertificatePath = certificatePath is null ? null : Path.GetFullPath(certificatePath);
        CertificatePassword = certificatePassword;
        MaximumRequestBodyBytes = maximumRequestBodyBytes;
        MaximumSessions = maximumSessions;
        MaximumSessionsPerOwner = maximumSessionsPerOwner;
        SessionTtl = sessionTtl ?? TimeSpan.FromHours(1);
        IdleTtl = idleTtl ?? TimeSpan.FromMinutes(15);
        CleanupInterval = cleanupInterval ?? TimeSpan.FromSeconds(10);
        MaximumDiagnosticStreams = maximumDiagnosticStreams;
        MaximumDiagnosticStreamsPerOwner = maximumDiagnosticStreamsPerOwner;
        MaximumEventsPerRequest = maximumEventsPerRequest;
        MaximumVariableJsonBytes = maximumVariableJsonBytes;
        AdvertisedManagementAddress = advertisedManagementAddress;
        Validate();
    }

    /// <summary>Approved workspace directory.</summary>
    public string ProfileRoot { get; }
    /// <summary>Map of public workspace IDs to trusted files under <see cref="ProfileRoot"/>.</summary>
    public ImmutableDictionary<string, string> ApprovedWorkspaces { get; }
    /// <summary>Configured bearer identities. Raw tokens are never included in diagnostics.</summary>
    public ImmutableArray<ServerApiKey> ApiKeys { get; }
    /// <summary>Control-plane bind address.</summary>
    public IPAddress BindAddress { get; }
    /// <summary>Control-plane port; zero requests an OS-selected port for tests.</summary>
    public int Port { get; }
    /// <summary>Explicit opt-in for non-loopback binding.</summary>
    public bool AllowRemoteBinding { get; }
    /// <summary>Required PEM/PFX certificate when binding remotely.</summary>
    public string? CertificatePath { get; }
    /// <summary>Optional private certificate password.</summary>
    public string? CertificatePassword { get; }
    /// <summary>Maximum management request body size.</summary>
    public int MaximumRequestBodyBytes { get; }
    /// <summary>Global concurrent session quota.</summary>
    public int MaximumSessions { get; }
    /// <summary>Per-identity concurrent session quota.</summary>
    public int MaximumSessionsPerOwner { get; }
    /// <summary>Maximum absolute session lifetime.</summary>
    public TimeSpan SessionTtl { get; }
    /// <summary>Maximum inactivity interval before cleanup removes a session.</summary>
    public TimeSpan IdleTtl { get; }
    /// <summary>TTL cleanup cadence.</summary>
    public TimeSpan CleanupInterval { get; }
    /// <summary>Maximum active diagnostics event streams.</summary>
    public int MaximumDiagnosticStreams { get; }
    /// <summary>Maximum active event streams for one identity.</summary>
    public int MaximumDiagnosticStreamsPerOwner { get; }
    /// <summary>Maximum event count accepted by one external event command.</summary>
    public int MaximumEventsPerRequest { get; }
    /// <summary>Maximum encoded JSON value size for a variable update.</summary>
    public int MaximumVariableJsonBytes { get; }
    /// <summary>Optional externally reachable management address, separate from its bind address.</summary>
    public string? AdvertisedManagementAddress { get; }

    /// <summary>Creates production settings from environment variables and a trusted profile root.</summary>
    public static SimuKitServerOptions FromEnvironment()
    {
        string root = Environment.GetEnvironmentVariable("SIMUKIT_PROFILE_ROOT") is { Length: > 0 } configuredRoot
            ? configuredRoot
            : Path.Combine(AppContext.BaseDirectory, "profiles");
        string workspacePath = Path.Combine(root, "server-demo.json");
        string? bindAddressText = Environment.GetEnvironmentVariable("SIMUKIT_BIND_ADDRESS");
        if (!string.IsNullOrWhiteSpace(bindAddressText) && !IPAddress.TryParse(bindAddressText, out _))
            throw new InvalidOperationException("SIMUKIT_BIND_ADDRESS must be an IP literal.");
        IPAddress bindAddress = IPAddress.TryParse(bindAddressText, out IPAddress? address) ? address : IPAddress.Loopback;
        string? portText = Environment.GetEnvironmentVariable("SIMUKIT_PORT");
        if (!string.IsNullOrWhiteSpace(portText) && !int.TryParse(portText, NumberStyles.None, CultureInfo.InvariantCulture, out _))
            throw new InvalidOperationException("SIMUKIT_PORT must be an integer from 0 through 65535.");
        int port = int.TryParse(portText, NumberStyles.None, CultureInfo.InvariantCulture, out int parsedPort) ? parsedPort : 8080;
        bool allowRemote = StringComparer.OrdinalIgnoreCase.Equals(Environment.GetEnvironmentVariable("SIMUKIT_ALLOW_REMOTE_BIND"), "true");
        string? certificate = Environment.GetEnvironmentVariable("SIMUKIT_TLS_CERTIFICATE");
        string? password = Environment.GetEnvironmentVariable("SIMUKIT_TLS_CERTIFICATE_PASSWORD");
        string? advertisedAddress = Environment.GetEnvironmentVariable("SIMUKIT_ADVERTISED_ADDRESS");
        IReadOnlyDictionary<string, string> workspaces = Environment.GetEnvironmentVariable("SIMUKIT_WORKSPACE_CATALOG") is { Length: > 0 } catalogJson
            ? JsonSerializer.Deserialize<Dictionary<string, string>>(catalogJson, new JsonSerializerOptions(JsonSerializerDefaults.Web))
                ?? throw new InvalidOperationException("SIMUKIT_WORKSPACE_CATALOG must be a JSON object of workspace IDs to trusted relative JSON paths.")
            : new Dictionary<string, string>(StringComparer.Ordinal) { ["demo"] = workspacePath };
        if (Environment.GetEnvironmentVariable("SIMUKIT_WORKSPACE_CATALOG") is { Length: > 0 })
        {
            workspaces = workspaces.ToDictionary(pair => pair.Key,
                pair => Path.IsPathRooted(pair.Value) ? pair.Value : Path.Combine(root, pair.Value), StringComparer.Ordinal);
        }

        IReadOnlyList<ServerApiKey> apiKeys = Environment.GetEnvironmentVariable("SIMUKIT_API_KEYS") is { Length: > 0 } apiKeysJson
            ? JsonSerializer.Deserialize<List<ServerApiKey>>(apiKeysJson, new JsonSerializerOptions(JsonSerializerDefaults.Web))
                ?? throw new InvalidOperationException("SIMUKIT_API_KEYS must be a JSON array of ownerId and token credentials.")
            : Environment.GetEnvironmentVariable("SIMUKIT_API_KEY") is { Length: > 0 } token
                ? [new ServerApiKey(Environment.GetEnvironmentVariable("SIMUKIT_API_OWNER") ?? "default", token)]
                : [];
        if (apiKeys.Count == 0)
        {
            throw new InvalidOperationException("SIMUKIT_API_KEY or SIMUKIT_API_KEYS must be configured before starting the control plane.");
        }

        return new SimuKitServerOptions(root, workspaces, apiKeys, bindAddress, port,
            allowRemote, certificate, password, advertisedManagementAddress: advertisedAddress);
    }

    /// <summary>Checks paths, identity material, endpoint policy, and all resource limits.</summary>
    public void Validate()
    {
        if (ApiKeys.IsDefaultOrEmpty || ApiKeys.Any(key => string.IsNullOrWhiteSpace(key.OwnerId) || string.IsNullOrWhiteSpace(key.Token)))
            throw new ArgumentException("At least one API identity with a non-empty bearer token is required.");
        if (ApiKeys.Select(key => key.OwnerId).Distinct(StringComparer.Ordinal).Count() != ApiKeys.Length)
            throw new ArgumentException("API owner identifiers must be unique.");
        if (ApiKeys.Select(key => key.Token).Distinct(StringComparer.Ordinal).Count() != ApiKeys.Length)
            throw new ArgumentException("Each API identity must use a distinct bearer token.");
        if (ApprovedWorkspaces.Count == 0 || ApprovedWorkspaces.Any(pair => !IsSafeIdentifier(pair.Key)))
            throw new ArgumentException("At least one approved workspace with a safe identifier is required.");
        foreach (string path in ApprovedWorkspaces.Values)
        {
            string fullPath = Path.GetFullPath(path);
            string relative = Path.GetRelativePath(ProfileRoot, fullPath);
            if (relative == ".." || relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal) || Path.IsPathRooted(relative))
                throw new ArgumentException("Approved workspaces must remain within the profile root.");
            if (!File.Exists(fullPath)) throw new FileNotFoundException("An approved workspace file does not exist.", fullPath);
        }
        if (Port is < 0 or > 65535) throw new ArgumentOutOfRangeException(nameof(Port));
        if (MaximumRequestBodyBytes is < 1_024 or > 16_777_216 || MaximumSessions <= 0 || MaximumSessionsPerOwner <= 0 ||
            MaximumSessionsPerOwner > MaximumSessions || MaximumDiagnosticStreams <= 0 || MaximumDiagnosticStreamsPerOwner <= 0 ||
            MaximumDiagnosticStreamsPerOwner > MaximumDiagnosticStreams || MaximumEventsPerRequest <= 0 || MaximumVariableJsonBytes <= 0)
            throw new ArgumentOutOfRangeException(nameof(MaximumRequestBodyBytes), "Server resource limits must be positive and bounded.");
        if (SessionTtl <= TimeSpan.Zero || IdleTtl <= TimeSpan.Zero || CleanupInterval <= TimeSpan.Zero || CleanupInterval > SessionTtl)
            throw new ArgumentOutOfRangeException(nameof(SessionTtl), "Session TTL and cleanup interval must be positive and cleanup cannot exceed TTL.");
        if (AdvertisedManagementAddress is not null)
        {
            if (!Uri.TryCreate(AdvertisedManagementAddress, UriKind.Absolute, out Uri? advertised) || advertised.Scheme is not ("http" or "https"))
                throw new ArgumentException("Advertised management address must be an absolute HTTP or HTTPS URI.", nameof(AdvertisedManagementAddress));
            if (!IPAddress.IsLoopback(BindAddress) && advertised.Scheme != "https")
                throw new ArgumentException("Remote management addresses must be advertised with HTTPS.", nameof(AdvertisedManagementAddress));
        }
        else if (!IPAddress.IsLoopback(BindAddress))
        {
            throw new ArgumentException("Remote binding requires an advertised management address separate from the bind address.", nameof(AdvertisedManagementAddress));
        }
        if (!IPAddress.IsLoopback(BindAddress) && (!AllowRemoteBinding || string.IsNullOrWhiteSpace(CertificatePath) || !File.Exists(CertificatePath)))
            throw new InvalidOperationException("Remote binding requires explicit opt-in, bearer identities, and an existing TLS certificate.");
    }

    private static bool IsSafeIdentifier(string value)
    {
        return value.Length is > 0 and <= 64 && value.All(character => char.IsAsciiLetterOrDigit(character) || character is '-' or '_' or '.');
    }
}
