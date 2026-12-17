// -----------------------------------------------------------------------
//  <copyright file="UdpTransportAdapter.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using System.Threading.Channels;
using SimuKit.Abstractions.Diagnostics;
using SimuKit.Abstractions.Models;
using SimuKit.Abstractions.Plugins;

namespace SimuKit.Transport.Network;

internal sealed class UdpTransportAdapter : ITransportAdapter
{
    private readonly NetworkSettings _settings;
    private readonly TimeProvider _timeProvider;
    private readonly Action<Diagnostic> _report;
    private readonly Channel<TransportEnvelope> _received;
    private readonly ConcurrentDictionary<string, IPEndPoint> _peers = new(StringComparer.Ordinal);
    private readonly SemaphoreSlim _peerSlots;
    private UdpClient? _client;
    private CancellationTokenSource? _lifetime;
    private Task? _receiveLoop;
    private int _stopped;

    public UdpTransportAdapter(JsonElement settings, TimeProvider timeProvider, Action<Diagnostic> report)
    {
        _settings = NetworkSettings.Parse(settings, "maxDatagramBytes", "maxPeers");
        _timeProvider = timeProvider;
        _report = report;
        _received = NetworkTransportHelpers.CreateQueue(_settings.QueueCapacity);
        _peerSlots = new SemaphoreSlim(_settings.MaxConnections, _settings.MaxConnections);
    }

    public TransportCapabilities Capabilities { get; } = new(ImmutableHashSet.Create(StringComparer.Ordinal, "udp", "datagram", "connectionless", "dynamicPort"));

    public ValueTask<SimulationEndpoint> StartAsync(TransportStartContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        cancellationToken.ThrowIfCancellationRequested();
        NetworkTransportHelpers.EnsureNotStarted(_lifetime, _stopped);
        _lifetime = CancellationTokenSource.CreateLinkedTokenSource(context.CancellationToken, cancellationToken);
        try
        {
            _client = new UdpClient(new IPEndPoint(_settings.Address, _settings.Port));
            IPEndPoint bound = (IPEndPoint)_client.Client.LocalEndPoint!;
            _receiveLoop = ReceiveLoopAsync(_lifetime.Token);
            return ValueTask.FromResult(new SimulationEndpoint("udp", NetworkTransportHelpers.FormatAddress("udp", bound), ImmutableDictionary<string, string>.Empty
                .Add("simulatorId", context.SimulatorId).Add("host", bound.Address.ToString()).Add("port", bound.Port.ToString(System.Globalization.CultureInfo.InvariantCulture))));
        }
        catch
        {
            _lifetime.Cancel();
            _client?.Dispose();
            _client = null;
            _lifetime.Dispose();
            _lifetime = null;
            throw;
        }
    }

    public IAsyncEnumerable<TransportEnvelope> ReceiveAsync(CancellationToken cancellationToken) => _received.Reader.ReadAllAsync(cancellationToken);

    public async ValueTask SendAsync(TransportEnvelope envelope, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        string? id = envelope.ConnectionId ?? envelope.CorrelationId;
        if (Volatile.Read(ref _stopped) != 0 || id is null || !_peers.TryGetValue(id, out IPEndPoint? peer))
        {
            throw new InvalidOperationException("UDP peer is no longer available.");
        }

        if (envelope.Payload.Length > _settings.MaximumDatagramBytes) throw new InvalidOperationException("UDP datagram exceeds configured maximum.");
        await _client!.SendAsync(envelope.Payload.AsMemory(), peer, cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask StopAsync(CancellationToken cancellationToken)
    {
        if (Interlocked.Exchange(ref _stopped, 1) != 0)
        {
            return;
        }
        _lifetime?.Cancel();
        _client?.Dispose();
        if (_receiveLoop is not null) await NetworkTransportHelpers.IgnoreCancellation(_receiveLoop).ConfigureAwait(false);
        _received.Writer.TryComplete();
        _peers.Clear();
        _lifetime?.Dispose();
        _lifetime = null;
        _client = null;
        cancellationToken.ThrowIfCancellationRequested();
    }

    public async ValueTask DisposeAsync() => await StopAsync(CancellationToken.None).ConfigureAwait(false);

    private async Task ReceiveLoopAsync(CancellationToken cancellationToken)
    {
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                UdpReceiveResult result = await _client!.ReceiveAsync(cancellationToken).ConfigureAwait(false);
                if (result.Buffer.Length > _settings.MaximumDatagramBytes)
                {
                    _report(new Diagnostic("NET_UDP_DATAGRAM_LIMIT", DiagnosticSeverity.Warning, "Oversized UDP datagram dropped."));
                    continue;
                }

                string? id = GetOrAddPeer(result.RemoteEndPoint);
                if (id is null) continue;
                await _received.Writer.WriteAsync(new TransportEnvelope("udp", result.Buffer, id, id, _timeProvider.GetUtcNow()), cancellationToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { }
        catch (ObjectDisposedException) when (cancellationToken.IsCancellationRequested) { }
        catch (SocketException) when (cancellationToken.IsCancellationRequested) { }
        catch (ChannelClosedException) { }
        catch (Exception)
        {
            _report(new Diagnostic("NET_UDP_RECEIVE", DiagnosticSeverity.Error, "UDP receive loop stopped after an I/O failure."));
        }
    }

    private string? GetOrAddPeer(IPEndPoint endpoint)
    {
        string key = endpoint.Address + ":" + endpoint.Port.ToString(System.Globalization.CultureInfo.InvariantCulture);
        string? found = _peers.FirstOrDefault(pair => pair.Value.Equals(endpoint)).Key;
        if (found is not null) return found;
        if (!_peerSlots.Wait(0))
        {
            _report(new Diagnostic("NET_UDP_PEER_LIMIT", DiagnosticSeverity.Warning, "UDP peer limit reached; datagram dropped."));
            return null;
        }

        string id = Guid.NewGuid().ToString("N");
        if (!_peers.TryAdd(id, endpoint)) _peerSlots.Release();
        return id;
    }
}
