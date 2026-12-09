// -----------------------------------------------------------------------
//  <copyright file="PluginCatalog.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Collections.Immutable;
using System.Text.Json;
using SimuKit.Abstractions.Plugins;

namespace SimuKit.PluginHost;

/// <summary>Frozen registry and resolver for plugin extensions.</summary>
public sealed class PluginCatalog : IExtensionResolver, IDisposable
{
    private ImmutableDictionary<ExtensionKey, StagedRegistration>? _registrations;
    private readonly ImmutableArray<PluginDescriptor> _plugins;
    private PluginLoadContext[]? _loadContexts;

    internal PluginCatalog(
        ImmutableDictionary<ExtensionKey, StagedRegistration> registrations,
        ImmutableArray<PluginDescriptor> plugins,
        PluginLoadContext[] loadContexts)
    {
        _registrations = registrations;
        _plugins = plugins;
        _loadContexts = loadContexts;
    }

    /// <summary>Plugin descriptors committed into the frozen catalog.</summary>
    public ImmutableArray<PluginDescriptor> Plugins => _plugins;

    /// <summary>Creates an adapter/factory product for this use scope.</summary>
    public TContract Create<TContract>(string id, JsonElement settings, ExtensionContext context)
        where TContract : class
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        ArgumentNullException.ThrowIfNull(context);
        ImmutableDictionary<ExtensionKey, StagedRegistration> registrations = GetRegistrations();
        if (!registrations.TryGetValue(new ExtensionKey(typeof(TContract), id), out StagedRegistration? registration))
        {
            throw new PluginHostException("PLUGIN_EXTENSION_NOT_FOUND", "No registered extension matches the requested contract and ID.", id);
        }

        try
        {
            if (registration.Factory is not IExtensionFactory<TContract> factory)
            {
                throw new PluginHostException("PLUGIN_CONTRACT_IDENTITY", "Registered factory does not share the requested contract assembly identity.", id);
            }

            TContract instance = factory.Create(context, settings.Clone());
            return instance ?? throw new PluginHostException("PLUGIN_FACTORY_RETURNED_NULL", "Extension factory returned no instance.", id);
        }
        catch (PluginHostException)
        {
            throw;
        }
        catch (Exception exception)
        {
            throw new PluginHostException("PLUGIN_CREATE_FAILED", "Extension factory failed to create an instance.", id, innerException: exception);
        }
    }

    /// <summary>Returns an immutable list of descriptors for an exact contract type.</summary>
    public IReadOnlyList<ExtensionDescriptor> Describe<TContract>() where TContract : class
    {
        return GetRegistrations().Values
            .Where(registration => registration.ContractType == typeof(TContract))
            .Select(registration => registration.Descriptor)
            .OrderBy(descriptor => descriptor.Id, StringComparer.Ordinal)
            .ToImmutableArray();
    }

    /// <summary>Invalidates this catalog and requests unload of its collectible plugin contexts.</summary>
    public void Dispose()
    {
        Interlocked.Exchange(ref _registrations, null);
        PluginLoadContext[] contexts = Interlocked.Exchange(ref _loadContexts, null) ?? [];
        foreach (PluginLoadContext? context in contexts)
        {
            context.Unload();
        }
    }

    private ImmutableDictionary<ExtensionKey, StagedRegistration> GetRegistrations()
    {
        return Volatile.Read(ref _registrations) ?? throw new ObjectDisposedException(nameof(PluginCatalog));
    }
}
