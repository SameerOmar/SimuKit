// -----------------------------------------------------------------------
//  <copyright file="NetworkTransportTests.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Collections.Immutable;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using SimuKit.Abstractions.Diagnostics;
using SimuKit.Abstractions.Models;
using SimuKit.Abstractions.Plugins;
using SimuKit.Defaults;

namespace SimuKit.Network.IntegrationTests;

/// <summary>Exercises TCP, UDP, and WebSocket plugins against real loopback clients.</summary>
public sealed class NetworkTransportTests
{
    /// <summary>TCP keeps concurrent streams separate and routes response bytes to the originating connection.</summary>
    [Fact]
    public async Task TcpSeparatesConcurrentConnectionsAndCleansUp()
    {
        using DefaultPluginSet plugins = DefaultPluginSet.Create();
        ITransportAdapter adapter = Create(plugins, "transport.tcp", "{}");
        SimulationEndpoint endpoint = await adapter.StartAsync(new TransportStartContext("tcp-test", CancellationToken.None), CancellationToken.None);
        Uri address = new(endpoint.Address);
        using TcpClient first = new();
        using TcpClient second = new();
        await Task.WhenAll(first.ConnectAsync(IPAddress.Loopback, address.Port), second.ConnectAsync(IPAddress.Loopback, address.Port));
        await first.GetStream().WriteAsync(new byte[] { 0x10, 0x20 });
        await second.GetStream().WriteAsync(new byte[] { 0x30 });
        TransportEnvelope one = await ReadEnvelopeAsync(adapter);
        TransportEnvelope two = await ReadEnvelopeAsync(adapter);
        Assert.NotEqual(one.ConnectionId, two.ConnectionId);
        TransportEnvelope forFirst = one.Payload.Contains((byte)0x10) ? one : two;
        TcpClient client = one.Payload.Contains((byte)0x10) ? first : second;
        Assert.Equal(2, forFirst.Payload.Length);
        await adapter.SendAsync(new TransportEnvelope("tcp", new byte[] { 0x7F }, forFirst.ConnectionId, forFirst.CorrelationId), CancellationToken.None);
        byte[] reply = new byte[1];
        await client.GetStream().ReadExactlyAsync(reply);
        Assert.Equal((byte)0x7F, reply[0]);
        await adapter.StopAsync(CancellationToken.None);
        await Assert.ThrowsAsync<EndOfStreamException>(() => first.GetStream().ReadExactlyAsync(new byte[1]).AsTask());
    }

    /// <summary>UDP preserves datagram boundaries and sends each reply to the captured sender endpoint.</summary>
    [Fact]
    public async Task UdpPreservesDatagramsAndRoutesToCapturedPeer()
    {
        using DefaultPluginSet plugins = DefaultPluginSet.Create();
        ITransportAdapter adapter = Create(plugins, "transport.udp", "{}");
        SimulationEndpoint endpoint = await adapter.StartAsync(new TransportStartContext("udp-test", CancellationToken.None), CancellationToken.None);
        using UdpClient client = new(new IPEndPoint(IPAddress.Loopback, 0));
        IPEndPoint server = new(IPAddress.Loopback, new Uri(endpoint.Address).Port);
        await client.SendAsync(new byte[] { 1, 2 }, server);
        await client.SendAsync(new byte[] { 3 }, server);
        TransportEnvelope first = await ReadEnvelopeAsync(adapter);
        TransportEnvelope second = await ReadEnvelopeAsync(adapter);
        Assert.Equal(new byte[] { 1, 2 }, first.Payload.ToArray());
        Assert.Equal(new byte[] { 3 }, second.Payload.ToArray());
        Assert.Equal(first.ConnectionId, second.ConnectionId);
        await adapter.SendAsync(new TransportEnvelope("udp", new byte[] { 9 }, first.ConnectionId, first.CorrelationId), CancellationToken.None);
        using CancellationTokenSource responseTimeout = new(TimeSpan.FromSeconds(5));
        UdpReceiveResult received = await client.ReceiveAsync(responseTimeout.Token).ConfigureAwait(true);
        Assert.Equal(new byte[] { 9 }, received.Buffer);
        await adapter.StopAsync(CancellationToken.None);
    }

    /// <summary>WebSocket text messages remain marked as text and fragmented messages are assembled once.</summary>
    [Fact]
    public async Task WebSocketReassemblesFragmentsAndPreservesMessageType()
    {
        using DefaultPluginSet plugins = DefaultPluginSet.Create();
        ITransportAdapter adapter = Create(plugins, "transport.websocket", "{}");
        SimulationEndpoint endpoint = await adapter.StartAsync(new TransportStartContext("ws-test", CancellationToken.None), CancellationToken.None);
        using ClientWebSocket client = new();
        await client.ConnectAsync(new Uri(endpoint.Address), CancellationToken.None);
        byte[] bytes = Encoding.UTF8.GetBytes("hello");
        await client.SendAsync(bytes.AsMemory(0, 2), WebSocketMessageType.Text, false, CancellationToken.None);
        await client.SendAsync(bytes.AsMemory(2), WebSocketMessageType.Text, true, CancellationToken.None);
        TransportEnvelope message = await ReadEnvelopeAsync(adapter);
        Assert.Equal(bytes, message.Payload.ToArray());
        Assert.Equal("text", message.Metadata["simukit.websocket.messageType"]);
        await adapter.SendAsync(new TransportEnvelope("websocket", Encoding.UTF8.GetBytes("reply"), message.ConnectionId, message.CorrelationId,
            metadata: ImmutableDictionary<string, string>.Empty.Add("simukit.websocket.messageType", "text")), CancellationToken.None);
        byte[] response = new byte[16];
        WebSocketReceiveResult read = await client.ReceiveAsync(response, CancellationToken.None).ConfigureAwait(true);
        Assert.Equal(WebSocketMessageType.Text, read.MessageType);
        Assert.Equal("reply", Encoding.UTF8.GetString(response, 0, read.Count));
        await adapter.StopAsync(CancellationToken.None);
    }

    /// <summary>Malformed upgrade requests are rejected and configured origin policy is enforced.</summary>
    [Fact]
    public async Task WebSocketRejectsNonUpgradeAndUnapprovedOrigin()
    {
        using DefaultPluginSet plugins = DefaultPluginSet.Create();
        ITransportAdapter adapter = Create(plugins, "transport.websocket", "{}");
        SimulationEndpoint endpoint = await adapter.StartAsync(new TransportStartContext("ws-policy-test", CancellationToken.None), CancellationToken.None);
        Uri wsAddress = new(endpoint.Address);
        Uri httpAddress = new UriBuilder("http", wsAddress.Host, wsAddress.Port, wsAddress.AbsolutePath).Uri;
        using HttpClient http = new();
        using HttpResponseMessage response = await http.GetAsync(httpAddress);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        using ClientWebSocket browser = new();
        browser.Options.SetRequestHeader("Origin", "https://unapproved.example");
        WebSocketException exception = await Assert.ThrowsAsync<WebSocketException>(() => browser.ConnectAsync(wsAddress, CancellationToken.None));
        Assert.Contains("403", exception.Message, StringComparison.Ordinal);
        await adapter.StopAsync(CancellationToken.None);
    }

    private static ITransportAdapter Create(DefaultPluginSet plugins, string id, string json)
    {
        using JsonDocument settings = JsonDocument.Parse(json);
        ExtensionContext context = new(plugins.Catalog, TimeProvider.System, _ => { });
        return plugins.Catalog.Create<ITransportAdapter>(id, settings.RootElement, context);
    }

    private static async Task<TransportEnvelope> ReadEnvelopeAsync(ITransportAdapter adapter)
    {
        using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(5));
        await foreach (TransportEnvelope envelope in adapter.ReceiveAsync(timeout.Token).ConfigureAwait(false)) return envelope;
        throw new InvalidOperationException("Transport completed before producing an envelope.");
    }
}
