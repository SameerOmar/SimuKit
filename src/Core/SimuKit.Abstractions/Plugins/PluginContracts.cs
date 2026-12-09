// -----------------------------------------------------------------------
//  <copyright file="PluginContracts.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Text.Json;
using SimuKit.Abstractions.Diagnostics;

namespace SimuKit.Abstractions.Plugins;

/// <summary>Plugin entry point for explicit composition-root registration.</summary>
public interface ISimulatorPlugin
{
    /// <summary>Plugin metadata.</summary>
    PluginDescriptor Descriptor
    {
        get;
    }

    /// <summary>Registers extensions into the host-owned registry.</summary>
    void Register(IPluginRegistry registry);
}

/// <summary>Staging surface for plugin extension factories.</summary>
public interface IPluginRegistry
{
    /// <summary>Registers a factory for one extension contract and descriptor.</summary>
    void Register<TContract>(string id, IExtensionFactory<TContract> factory, ExtensionDescriptor descriptor)
        where TContract : class;
}

/// <summary>Creates scoped instances of one extension contract.</summary>
public interface IExtensionFactory<out TContract> where TContract : class
{
    /// <summary>Creates an extension instance for a scope using opaque JSON settings.</summary>
    TContract Create(ExtensionContext context, JsonElement settings);
}

/// <summary>Resolves extensions from the host's registered factories.</summary>
public interface IExtensionResolver
{
    /// <summary>Creates a typed extension instance by extensible identifier.</summary>
    TContract Create<TContract>(string id, JsonElement settings, ExtensionContext context) where TContract : class;

    /// <summary>Lists available descriptors for an extension contract.</summary>
    IReadOnlyList<ExtensionDescriptor> Describe<TContract>() where TContract : class;
}

/// <summary>Restricted services available to a plugin instance.</summary>
public sealed class ExtensionContext
{
    /// <summary>Creates a plugin context.</summary>
    public ExtensionContext(IExtensionResolver resolver, TimeProvider timeProvider, Action<Diagnostic> reportDiagnostic)
    {
        ArgumentNullException.ThrowIfNull(resolver);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(reportDiagnostic);
        Resolver = resolver;
        TimeProvider = timeProvider;
        ReportDiagnostic = reportDiagnostic;
    }

    /// <summary>Scope-aware resolver limited to registered extensions.</summary>
    public IExtensionResolver Resolver
    {
        get;
    }

    /// <summary>Clock for engine-controlled timing.</summary>
    public TimeProvider TimeProvider
    {
        get;
    }

    /// <summary>Reports a typed diagnostic to the owning host.</summary>
    public Action<Diagnostic> ReportDiagnostic
    {
        get;
    }
}
