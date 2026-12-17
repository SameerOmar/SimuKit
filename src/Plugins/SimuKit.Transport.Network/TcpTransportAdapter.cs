// -----------------------------------------------------------------------
//  <copyright file="TcpTransportAdapter.cs" company="Excerya">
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

internal sealed class TcpTransportAdapter : ITransportAdapter
{
    private readonly NetworkSettings _settings;
    private readonly TimeProvider _timeProvider;
    private readonly Action<Diagnostic> _report;
    private readonly Channel<TransportEnvelope> _received;
    private readonly ConcurrentDictionary<string, TcpClient> _clients = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _sendGates = new(StringComparer.Ordinal);
    private readonly ConcurrentBag<Task> _connectionTasks = [];
    private readonly SemaphoreSlim _connectionSlots;
    private TcpListener? _listener;
    private CancellationTokenSource? _lifetime;
    private Task? _acceptLoop;
    private int _stopped;

    public TcpTransportAdapter(JsonElement settings, TimeProvider timeProvider, Action<Diagnostic> report)
    {
        _settings = NetworkSettings.Parse(settings, "maxConnections", "receiveBufferBytes");
        _timeProvider = timeProvider;
        _report = report;
        _received = NetworkTransportHelpers.CreateQueue(_settings.QueueCapacity);
        _connectionSlots = new SemaphoreSlim(_settings.MaxConnections, _settings.MaxConnections);
    }

    public TransportCapabilities Capabilities { get; } = new(ImmutableHashSet.Create(StringComparer.Ordinal, "tcp", "stream", "connection", "perConnectionFraming", "dynamicPort"));

    public ValueTask<SimulationEndpoint> StartAsync(TransportStartContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        cancellationToken.ThrowIfCancellationRequested();
        NetworkTransportHelpers.EnsureNotStarted(_lifetime, _stopped);
        _lifetime = CancellationTokenSource.CreateLinkedTokenSource(context.CancellationToken, cancellationToken);
        _listener = new TcpListener(_settings.Address, _settings.Port);
        try
        {
            _listener.Start(_settings.MaxConnections);
            _acceptLoop = AcceptClientsAsync(_lifetime.Token);
            IPEndPoint bound = (IPEndPoint)_listener.LocalEndpoint;
            return ValueTask.FromResult(new SimulationEndpoint("tcp", NetworkTransportHelpers.FormatAddress("tcp", bound), ImmutableDictionary<string, string>.Empty
                .Add("simulatorId", context.SimulatorId).Add("host", bound.Address.ToString()).Add("port", bound.Port.ToString(System.Globalization.CultureInfo.InvariantCulture))));
        }
        catch
        {
            _lifetime.Cancel();
            _listener.Stop();
            _listener = null;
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
        if (Volatile.Read(ref _stopped) != 0 || id is null || !_clients.TryGetValue(id, out TcpClient? client))
        {
            throw new InvalidOperationException("TCP connection is no longer available.");
        }

        SemaphoreSlim gate = _sendGates.GetOrAdd(id, static _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await client.GetStream().WriteAsync(envelope.Payload.AsMemory(), cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            gate.Release();
        }
    }

    public async ValueTask StopAsync(CancellationToken cancellationToken)
    {
        if (Interlocked.Exchange(ref _stopped, 1) != 0)
        {
            return;
        }
        _lifetime?.Cancel();
        _listener?.Stop();
        if (_acceptLoop is not null) await NetworkTransportHelpers.IgnoreCancellation(_acceptLoop).ConfigureAwait(false);
        foreach (TcpClient client in _clients.Values)
        {
            client.Dispose();
        }

        await NetworkTransportHelpers.IgnoreCancellation(Task.WhenAll(_connectionTasks.ToArray())).ConfigureAwait(false);
        _received.Writer.TryComplete();
        _lifetime?.Dispose();
        _lifetime = null;
        _listener = null;
        cancellationToken.ThrowIfCancellationRequested();
    }

    public async ValueTask DisposeAsync() => await StopAsync(CancellationToken.None).ConfigureAwait(false);

    private async Task AcceptClientsAsync(CancellationToken cancellationToken)
    {
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                TcpClient client = await _listener!.AcceptTcpClientAsync(cancellationToken).ConfigureAwait(false);
                if (!_connectionSlots.Wait(0))
                {
                    _report(new Diagnostic("NET_CONNECTION_LIMIT", DiagnosticSeverity.Warning, "TCP connection limit reached; client rejected."));
                    client.Dispose();
                    continue;
                }

                string id = Guid.NewGuid().ToString("N");
                _clients[id] = client;
                _connectionTasks.Add(ReadConnectionAsync(client, id, cancellationToken));
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { }
        catch (ObjectDisposedException) when (cancellationToken.IsCancellationRequested) { }
        catch (SocketException) when (cancellationToken.IsCancellationRequested) { }
        catch (Exception exception)
        {
            _report(new Diagnostic("NET_TCP_ACCEPT", DiagnosticSeverity.Error, "TCP listener stopped after an accept failure."));
            _received.Writer.TryComplete(exception);
        }
    }

    private async Task ReadConnectionAsync(TcpClient client, string id, CancellationToken cancellationToken)
    {
        byte[] buffer = new byte[_settings.ReceiveBufferBytes];
        try
        {
            NetworkStream stream = client.GetStream();
            while (!cancellationToken.IsCancellationRequested)
            {
                int count = await stream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
                if (count == 0) break;
                await _received.Writer.WriteAsync(new TransportEnvelope("tcp", buffer.AsSpan(0, count), id, id, _timeProvider.GetUtcNow()), cancellationToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { }
        catch (IOException) { }
        catch (SocketException) { }
        catch (ChannelClosedException) { }
        catch (Exception)
        {
            _report(new Diagnostic("NET_TCP_RECEIVE", DiagnosticSeverity.Warning, "TCP connection receive failed."));
        }
        finally
        {
            _clients.TryRemove(id, out _);
            _sendGates.TryRemove(id, out _);
            client.Dispose();
            _connectionSlots.Release();
        }
    }
}
