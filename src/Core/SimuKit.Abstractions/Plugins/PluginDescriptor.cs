// -----------------------------------------------------------------------
//  <copyright file="PluginDescriptor.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Collections.Immutable;

namespace SimuKit.Abstractions.Plugins;

/// <summary>Describes a plugin and the public contract versions it supports.</summary>
public sealed record PluginDescriptor
{
    /// <summary>Creates a plugin descriptor.</summary>
    public PluginDescriptor(string id, Version version, Version minimumContractVersion, Version? maximumContractVersion = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        ArgumentNullException.ThrowIfNull(version);
        ArgumentNullException.ThrowIfNull(minimumContractVersion);
        if (maximumContractVersion is not null && maximumContractVersion < minimumContractVersion)
        {
            throw new ArgumentException("Maximum contract version must not be lower than the minimum.", nameof(maximumContractVersion));
        }

        Id = id;
        Version = version;
        MinimumContractVersion = minimumContractVersion;
        MaximumContractVersion = maximumContractVersion;
    }

    /// <summary>Extensible plugin identifier.</summary>
    public string Id
    {
        get;
    }

    /// <summary>Plugin implementation version.</summary>
    public Version Version
    {
        get;
    }

    /// <summary>Lowest supported SimuKit contract version.</summary>
    public Version MinimumContractVersion
    {
        get;
    }

    /// <summary>Highest supported SimuKit contract version, when bounded.</summary>
    public Version? MaximumContractVersion
    {
        get;
    }
}

/// <summary>Metadata describing one extension provided by a plugin.</summary>
public sealed record ExtensionDescriptor
{
    /// <summary>Creates extension metadata.</summary>
    public ExtensionDescriptor(
        Type contractType,
        string id,
        string name,
        Version version,
        Uri? settingsSchema = null,
        ImmutableDictionary<string, string>? capabilities = null,
        ImmutableArray<string> supportedPlatforms = default)
    {
        ArgumentNullException.ThrowIfNull(contractType);
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(version);
        ContractType = contractType;
        Id = id;
        Name = name;
        Version = version;
        SettingsSchema = settingsSchema;
        Capabilities = capabilities ?? ImmutableDictionary<string, string>.Empty;
        SupportedPlatforms = supportedPlatforms.IsDefault ? ImmutableArray<string>.Empty : supportedPlatforms;
    }

    /// <summary>Contract implemented by the extension.</summary>
    public Type ContractType
    {
        get;
    }

    /// <summary>Extensible, namespaced extension identifier.</summary>
    public string Id
    {
        get;
    }

    /// <summary>Human-readable extension name.</summary>
    public string Name
    {
        get;
    }

    /// <summary>Extension version.</summary>
    public Version Version
    {
        get;
    }

    /// <summary>Optional URI to the extension settings schema.</summary>
    public Uri? SettingsSchema
    {
        get;
    }

    /// <summary>Extensible capability names and optional values.</summary>
    public ImmutableDictionary<string, string> Capabilities
    {
        get;
    }

    /// <summary>Platforms supported by the extension; empty means unspecified.</summary>
    public ImmutableArray<string> SupportedPlatforms
    {
        get;
    }
}

/// <summary>Capabilities exposed by a transport adapter.</summary>
public sealed record TransportCapabilities(ImmutableHashSet<string> Names)
{
    /// <summary>Creates an empty capability set.</summary>
    public static TransportCapabilities None { get; } = new(ImmutableHashSet<string>.Empty.WithComparer(StringComparer.Ordinal));

    /// <summary>Tests for an extensible capability identifier.</summary>
    public bool Supports(string capability)
    {
        return Names.Contains(capability);
    }
}

/// <summary>Capabilities exposed by a virtual serial port provider.</summary>
public sealed record VirtualPortCapabilities(ImmutableHashSet<string> Names)
{
    /// <summary>Creates an empty capability set.</summary>
    public static VirtualPortCapabilities None { get; } = new(ImmutableHashSet<string>.Empty.WithComparer(StringComparer.Ordinal));

    /// <summary>Tests for an extensible capability identifier.</summary>
    public bool Supports(string capability)
    {
        return Names.Contains(capability);
    }
}
