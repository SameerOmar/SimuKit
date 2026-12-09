// -----------------------------------------------------------------------
//  <copyright file="NetworkPluginTests.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Collections.Immutable;
using System.Text.Json;
using SimuKit.Abstractions.Plugins;
using SimuKit.PluginHost;
using SimuKit.Transport.Network;

namespace SimuKit.Network.Tests;

/// <summary>Verifies the network plugin's static registration and validation boundary.</summary>
public sealed class NetworkPluginTests
{
    /// <summary>All three transport identifiers are available from the same trusted plugin.</summary>
    [Fact]
    public void RegistersTcpUdpAndWebSocketDescriptors()
    {
        PluginCatalogBuilder builder = new(new PluginHostOptions(new Version(1, 0)));
        builder.AddPlugin(new NetworkTransportsPlugin());
        using PluginCatalog catalog = builder.Build();

        Assert.Equal(new[] { "transport.tcp", "transport.udp", "transport.websocket" },
            catalog.Describe<ITransportAdapter>().Select(descriptor => descriptor.Id).Order(StringComparer.Ordinal));
        Assert.All(catalog.Describe<ITransportAdapter>(), descriptor => Assert.StartsWith("urn:simukit:settings:transport-", descriptor.SettingsSchema!.ToString(), StringComparison.Ordinal));
    }

    /// <summary>Loopback restrictions and bounded settings are checked before a listener is created.</summary>
    [Theory]
    [InlineData("{\"host\":\"0.0.0.0\"}")]
    [InlineData("{\"port\":65536}")]
    [InlineData("{\"queueCapacity\":0}")]
    [InlineData("{\"maxConnections\":9000}")]
    public void RejectsInvalidTcpSettings(string json)
    {
        using JsonDocument settings = JsonDocument.Parse(json);
        Assert.Throws<ArgumentException>(() => NetworkSettings.Parse(settings.RootElement, "maxConnections", "receiveBufferBytes"));
    }

    /// <summary>Invalid UDP and WebSocket resource limits are rejected.</summary>
    [Theory]
    [InlineData("transport-udp", "{\"maxDatagramBytes\":65508}")]
    [InlineData("transport-websocket", "{\"maximumMessageBytes\":16777217}")]
    [InlineData("transport-websocket", "{\"path\":\"relative\"}")]
    public void RejectsInvalidTransportSpecificSettings(string transport, string json)
    {
        using JsonDocument settings = JsonDocument.Parse(json);
        string[] properties = transport == "transport-udp" ? ["maxDatagramBytes", "maxPeers"] : ["maxConnections", "maximumMessageBytes", "path", "allowedOrigins"];
        Assert.Throws<ArgumentException>(() => NetworkSettings.Parse(settings.RootElement, properties));
    }
}
