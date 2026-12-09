// -----------------------------------------------------------------------
//  <copyright file="NetworkTransportsPlugin.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Collections.Immutable;
using System.Text.Json;
using SimuKit.Abstractions.Diagnostics;
using SimuKit.Abstractions.Plugins;

namespace SimuKit.Transport.Network;

/// <summary>Registers loopback TCP, UDP and WebSocket transports.</summary>
public sealed class NetworkTransportsPlugin : ISimulatorPlugin
{
    /// <inheritdoc />
    public PluginDescriptor Descriptor { get; } = new("simukit.plugins.transport.network", new Version(1, 0), new Version(1, 0));

    /// <inheritdoc />
    public void Register(IPluginRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);
        Register(registry, "transport.tcp", "TCP stream transport", "transport-tcp", (settings, time, report) => new TcpTransportAdapter(settings, time, report), "stream", "connection");
        Register(registry, "transport.udp", "UDP datagram transport", "transport-udp", (settings, time, report) => new UdpTransportAdapter(settings, time, report), "datagram", "connectionless");
        Register(registry, "transport.websocket", "WebSocket message transport", "transport-websocket", (settings, time, report) => new WebSocketTransportAdapter(settings, time, report), "message", "connection");
    }

    private static void Register(IPluginRegistry registry, string id, string name, string schema, Func<JsonElement, TimeProvider, Action<Diagnostic>, ITransportAdapter> create, string mode, string relation)
    {
        registry.Register<ITransportAdapter>(id, new NetworkTransportAdapterFactory(create), new ExtensionDescriptor(
            typeof(ITransportAdapter), id, name, new Version(1, 0), new Uri("urn:simukit:settings:" + schema + ":v1"),
            ImmutableDictionary<string, string>.Empty.Add("network", "true").Add("mode", mode).Add("connectionModel", relation), ["any"]));
    }
}
