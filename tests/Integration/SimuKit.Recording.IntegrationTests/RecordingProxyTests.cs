// -----------------------------------------------------------------------
//  <copyright file="RecordingProxyTests.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------
using System.Net;
using System.Net.Sockets;
using SimuKit.Recording;
using Xunit;

namespace SimuKit.Recording.IntegrationTests;

/// <summary>Exercises bidirectional proxy forwarding over real loopback TCP.</summary>
public sealed class RecordingProxyTests
{
    /// <summary>Forwards and records client and upstream byte observations.</summary>
    [Fact]
    public async Task ProxyForwardsBothDirectionsAndRecordsTheForwardedBytes()
    {
        using TcpListener upstream = new(IPAddress.Loopback, 0);
        upstream.Start();
        IPEndPoint upstreamEndpoint = (IPEndPoint)upstream.LocalEndpoint;
        Task server = Task.Run(async () =>
        {
            using TcpClient client = await upstream.AcceptTcpClientAsync().ConfigureAwait(true);
            NetworkStream network = client.GetStream();
            byte[] request = new byte[4];
            await network.ReadExactlyAsync(request).ConfigureAwait(true);
            await network.WriteAsync("PONG"u8.ToArray()).ConfigureAwait(true);
        });
        using MemoryStream capture = new();
        RecordingWriter writer = new(capture, new RecordingOptions(includePayload: true));
        TcpRecordingProxy proxy = new(new TcpRecordingProxyOptions(IPAddress.Loopback, 0, upstreamEndpoint), writer);
        await proxy.StartAsync().ConfigureAwait(true);
        using TcpClient client = new();
        await client.ConnectAsync(proxy.LocalEndpoint).ConfigureAwait(true);
        NetworkStream stream = client.GetStream();
        await stream.WriteAsync("PING"u8.ToArray()).ConfigureAwait(true);
        byte[] response = new byte[4];
        await stream.ReadExactlyAsync(response).ConfigureAwait(true);
        Assert.Equal("PONG"u8.ToArray(), response);
        client.Dispose();
        await server.ConfigureAwait(true);
        await proxy.DisposeAsync().ConfigureAwait(true);
        await writer.DisposeAsync().ConfigureAwait(true);
        capture.Position = 0;
        RecordingLoadResult loaded = await RecordingReader.LoadAsync(capture).ConfigureAwait(true);
        Assert.True(loaded.IsValid);
        Assert.Equal(new[] { CaptureDirection.ClientToUpstream, CaptureDirection.UpstreamToClient }, loaded.Document!.Records.Select(record => record.Direction).Distinct());
    }
}
