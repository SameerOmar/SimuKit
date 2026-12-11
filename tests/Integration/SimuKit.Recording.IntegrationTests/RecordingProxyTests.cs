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
        using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(10));
        CancellationToken cancellationToken = timeout.Token;
        using TcpListener upstream = new(IPAddress.Loopback, 0);
        upstream.Start();
        IPEndPoint upstreamEndpoint = (IPEndPoint)upstream.LocalEndpoint;
        Task server = Task.Run(async () =>
        {
            using TcpClient client = await upstream.AcceptTcpClientAsync(cancellationToken).ConfigureAwait(true);
            NetworkStream network = client.GetStream();
            byte[] request = new byte[4];
            await network.ReadExactlyAsync(request, cancellationToken).ConfigureAwait(true);
            await network.WriteAsync("PONG"u8.ToArray(), cancellationToken).ConfigureAwait(true);
        });
        using MemoryStream capture = new();
        RecordingWriter writer = new(capture, new RecordingOptions(includePayload: true));
        TcpRecordingProxy proxy = new(new TcpRecordingProxyOptions(IPAddress.Loopback, 0, upstreamEndpoint), writer);
        bool proxyDisposed = false;
        bool writerDisposed = false;
        try
        {
            await proxy.StartAsync(cancellationToken).ConfigureAwait(true);
            using TcpClient client = new();
            await client.ConnectAsync(proxy.LocalEndpoint, cancellationToken).ConfigureAwait(true);
            NetworkStream stream = client.GetStream();
            await stream.WriteAsync("PING"u8.ToArray(), cancellationToken).ConfigureAwait(true);
            byte[] response = new byte[4];
            await stream.ReadExactlyAsync(response, cancellationToken).ConfigureAwait(true);
            Assert.Equal("PONG"u8.ToArray(), response);
            client.Dispose();
            await server.ConfigureAwait(true);
            await proxy.DisposeAsync().ConfigureAwait(true);
            proxyDisposed = true;
            await writer.DisposeAsync().ConfigureAwait(true);
            writerDisposed = true;
            capture.Position = 0;
            RecordingLoadResult loaded = await RecordingReader.LoadAsync(capture, cancellationToken: cancellationToken).ConfigureAwait(true);
            Assert.True(loaded.IsValid, string.Join("; ", loaded.Diagnostics.Select(item => $"{item.Code}: {item.Message}")));
            Assert.Equal(new[] { CaptureDirection.ClientToUpstream, CaptureDirection.UpstreamToClient }, loaded.Document!.Records.Select(record => record.Direction).Distinct());
        }
        finally
        {
            timeout.Cancel();
            if (!proxyDisposed) await proxy.DisposeAsync().ConfigureAwait(true);
            try { await server.ConfigureAwait(true); }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { }
            if (!writerDisposed) await writer.DisposeAsync().ConfigureAwait(true);
        }
    }
}
