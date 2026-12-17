// -----------------------------------------------------------------------
//  <copyright file="ConfigurationLoadOptions.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Collections.Immutable;
using System.Text.Json;
using SimuKit.Abstractions.Plugins;

namespace SimuKit.Configuration;

/// <summary>Controls file bounds, workspace containment, plugin metadata, and immutable overrides.</summary>
public sealed class ConfigurationLoadOptions
{
    /// <summary>Creates configuration options. External roots and executable plugin policies must be supplied by host code.</summary>
    public ConfigurationLoadOptions(
        string? workspaceRoot = null,
        IEnumerable<string>? trustedFileRoots = null,
        IExtensionResolver? extensionResolver = null,
        IReadOnlyDictionary<Uri, JsonElement>? pluginSettingsSchemas = null,
        JsonElement? workspaceOverrides = null,
        IReadOnlyDictionary<string, JsonElement>? simulatorProfileOverrides = null,
        int maximumDocumentBytes = 4 * 1024 * 1024)
    {
        if (maximumDocumentBytes is < 1024 or > 64 * 1024 * 1024)
        {
            throw new ArgumentOutOfRangeException(nameof(maximumDocumentBytes), "Maximum document size must be between 1 KiB and 64 MiB.");
        }

        WorkspaceRoot = workspaceRoot is null ? null : NormalizeDirectory(workspaceRoot);
        TrustedFileRoots = (trustedFileRoots ?? [])
            .Select(NormalizeDirectory)
            .ToImmutableArray();
        ExtensionResolver = extensionResolver;
        PluginSettingsSchemas = (pluginSettingsSchemas ?? new Dictionary<Uri, JsonElement>())
            .ToImmutableDictionary(pair => pair.Key, pair => pair.Value.Clone());
        WorkspaceOverrides = workspaceOverrides?.Clone();
        SimulatorProfileOverrides = (simulatorProfileOverrides ?? new Dictionary<string, JsonElement>(StringComparer.Ordinal))
            .ToImmutableDictionary(pair => pair.Key, pair => pair.Value.Clone(), StringComparer.Ordinal);
        MaximumDocumentBytes = maximumDocumentBytes;
    }

    /// <summary>Workspace root. Defaults to the directory containing the workspace file.</summary>
    public string? WorkspaceRoot
    {
        get;
    }

    /// <summary>Additional host-approved roots for profile and manifest files.</summary>
    public ImmutableArray<string> TrustedFileRoots
    {
        get;
    }

    /// <summary>Optional frozen resolver used for extension existence and capability checks.</summary>
    public IExtensionResolver? ExtensionResolver
    {
        get;
    }

    /// <summary>Locally supplied trusted schema documents keyed by their declared schema URI.</summary>
    public ImmutableDictionary<Uri, JsonElement> PluginSettingsSchemas
    {
        get;
    }

    /// <summary>Optional workspace document overlay. Objects merge recursively; arrays replace; null is a value.</summary>
    public JsonElement? WorkspaceOverrides
    {
        get;
    }

    /// <summary>Optional simulator overlays keyed by the exact profile reference in the workspace.</summary>
    public ImmutableDictionary<string, JsonElement> SimulatorProfileOverrides
    {
        get;
    }

    /// <summary>Maximum size of each workspace, simulator profile, manifest, or supplied plugin schema.</summary>
    public int MaximumDocumentBytes
    {
        get;
    }

    private static string NormalizeDirectory(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        return Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
    }
}
