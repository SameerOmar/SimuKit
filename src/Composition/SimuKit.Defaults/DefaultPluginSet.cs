// -----------------------------------------------------------------------
//  <copyright file="DefaultPluginSet.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using SimuKit.Abstractions.Plugins;
using SimuKit.Behavior.Generic;
using SimuKit.PluginHost;
using SimuKit.Protocol.Http;
using SimuKit.Reference;
using SimuKit.Transport.Http;
using SimuKit.Transport.InMemory;
using SimuKit.Transport.Network;
using SimuKit.Transport.Serial;
using SimuKit.VirtualPort.Providers;
using SimuKit.Webhooks;

namespace SimuKit.Defaults;

/// <summary>Portable composition of generic behavior, in-memory/serial/HTTP/network transports, and reference codecs.</summary>
public sealed class DefaultPluginSet : IDisposable
{
    private DefaultPluginSet(InMemoryTransportHub inMemory, PluginCatalog catalog)
    {
        InMemory = inMemory;
        Catalog = catalog;
    }

    /// <summary>Frozen resolver containing generic behavior, memory/reference/serial/HTTP plugins, and Existing serial provider.</summary>
    public PluginCatalog Catalog
    {
        get;
    }

    /// <summary>Client hub for endpoints created by the in-memory transport.</summary>
    public InMemoryTransportHub InMemory
    {
        get;
    }

    /// <summary>Creates a static-only catalog; dynamic loading remains disabled.</summary>
    public static DefaultPluginSet Create(PluginHostOptions? options = null)
    {
        return Create(options, []);
    }

    /// <summary>Creates the default composition with explicitly supplied, trusted additional plugins.</summary>
    public static DefaultPluginSet Create(PluginHostOptions? options, IEnumerable<ISimulatorPlugin> additionalPlugins)
    {
        ArgumentNullException.ThrowIfNull(additionalPlugins);
        InMemoryTransportHub hub = new InMemoryTransportHub();
        try
        {
            PluginCatalogBuilder builder = new PluginCatalogBuilder(options ?? new PluginHostOptions(new Version(2, 0)));
            ISimulatorPlugin[] plugins = new ISimulatorPlugin[]
            {
                new GenericBehaviorPlugin(),
                new InMemoryTransportPlugin(hub),
                new ReferencePlugins(),
                new SerialTransportPlugin(),
                new ExistingVirtualPortPlugin(),
                new HttpTransportPlugin(),
                new NetworkTransportsPlugin(),
                new HttpProtocolPlugin(),
                new WebhookPlugin()
            };
            foreach (ISimulatorPlugin plugin in plugins)
            {
                builder.AddPlugin(plugin);
            }

            foreach (ISimulatorPlugin plugin in additionalPlugins)
            {
                builder.AddPlugin(plugin);
            }

            return new DefaultPluginSet(hub, builder.Build());
        }
        catch { hub.DisposeAsync().AsTask().GetAwaiter().GetResult(); throw; }
    }

    /// <summary>Disposes the resolver and closes remaining in-memory endpoints.</summary>
    public void Dispose()
    {
        Catalog.Dispose();
        InMemory.DisposeAsync().AsTask().GetAwaiter().GetResult();
    }
}
