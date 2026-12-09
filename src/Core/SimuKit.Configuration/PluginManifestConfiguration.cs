// -----------------------------------------------------------------------
//  <copyright file="PluginManifestConfiguration.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Collections.Immutable;
using System.Text.Json;

namespace SimuKit.Configuration;

/// <summary>Validated, immutable plugin manifest data. This model does not load or execute its entry assembly.</summary>
public sealed class PluginManifestConfiguration
{
    internal PluginManifestConfiguration(
        string sourcePath,
        string id,
        Version version,
        Version minimumContractVersion,
        Version? maximumContractVersion,
        string entryAssemblyPath,
        string entryType,
        ImmutableArray<string> supportedPlatforms,
        JsonElement sourceDocument)
    {
        SourcePath = sourcePath;
        Id = id;
        Version = version;
        MinimumContractVersion = minimumContractVersion;
        MaximumContractVersion = maximumContractVersion;
        EntryAssemblyPath = entryAssemblyPath;
        EntryType = entryType;
        SupportedPlatforms = supportedPlatforms;
        SourceDocument = sourceDocument.Clone();
    }

    /// <summary>Absolute manifest path.</summary>
    public string SourcePath
    {
        get;
    }

    /// <summary>Canonical lowercase extension ID.</summary>
    public string Id
    {
        get;
    }

    /// <summary>Plugin numeric version.</summary>
    public Version Version
    {
        get;
    }

    /// <summary>Minimum SimuKit contract version.</summary>
    public Version MinimumContractVersion
    {
        get;
    }

    /// <summary>Optional maximum SimuKit contract version.</summary>
    public Version? MaximumContractVersion
    {
        get;
    }

    /// <summary>Resolved entry assembly path, verified to remain beside the manifest.</summary>
    public string EntryAssemblyPath
    {
        get;
    }

    /// <summary>Declared plugin entry type.</summary>
    public string EntryType
    {
        get;
    }

    /// <summary>Declared supported platforms.</summary>
    public ImmutableArray<string> SupportedPlatforms
    {
        get;
    }

    /// <summary>Full immutable validated manifest JSON.</summary>
    public JsonElement SourceDocument
    {
        get;
    }
}
