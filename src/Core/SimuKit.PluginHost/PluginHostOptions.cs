// -----------------------------------------------------------------------
//  <copyright file="PluginHostOptions.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Collections.Immutable;

namespace SimuKit.PluginHost;

/// <summary>Explicit policy for loading executable plugins from disk.</summary>
public sealed class PluginTrustPolicy
{
    /// <summary>Creates a trust policy. Dynamic loading is disabled unless explicitly enabled.</summary>
    public PluginTrustPolicy(
        bool dynamicLoadingEnabled = false,
        IEnumerable<string>? trustedPluginIds = null,
        IEnumerable<string>? trustedDirectories = null)
    {
        DynamicLoadingEnabled = dynamicLoadingEnabled;
        TrustedPluginIds = (trustedPluginIds ?? []).ToImmutableHashSet(StringComparer.Ordinal);
        TrustedDirectories = (trustedDirectories ?? [])
            .Select(path => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path)))
            .ToImmutableHashSet(PathComparer);
    }

    /// <summary>Whether manifest-based in-process code loading is enabled.</summary>
    public bool DynamicLoadingEnabled
    {
        get;
    }

    /// <summary>Plugin IDs explicitly approved for in-process execution.</summary>
    public ImmutableHashSet<string> TrustedPluginIds
    {
        get;
    }

    /// <summary>Directories explicitly approved as plugin discovery roots.</summary>
    public ImmutableHashSet<string> TrustedDirectories
    {
        get;
    }

    /// <summary>Policy that allows statically supplied plugins and denies all disk loading.</summary>
    public static PluginTrustPolicy Disabled { get; } = new();

    internal static StringComparer PathComparer => OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
}

/// <summary>Host configuration for plugin compatibility and discovery.</summary>
public sealed class PluginHostOptions
{
    /// <summary>Creates options for the selected public contract version.</summary>
    public PluginHostOptions(Version contractVersion, PluginTrustPolicy? trustPolicy = null)
    {
        ArgumentNullException.ThrowIfNull(contractVersion);
        ContractVersion = contractVersion;
        TrustPolicy = trustPolicy ?? PluginTrustPolicy.Disabled;
    }

    /// <summary>Contract version implemented by the host.</summary>
    public Version ContractVersion
    {
        get;
    }

    /// <summary>Trust policy applied to manifest-based loading.</summary>
    public PluginTrustPolicy TrustPolicy
    {
        get;
    }
}
