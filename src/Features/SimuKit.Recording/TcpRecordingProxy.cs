// -----------------------------------------------------------------------
//  <copyright file="TcpRecordingProxy.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------
using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;

namespace SimuKit.Recording;

/// <summary>Forwards TCP byte streams with bounded buffers and optional capture.</summary>
public sealed class TcpRecordingProxy : IAsyncDisposable
{
    private readonly TcpRecordingProxyOptions _options;
    private readonly RecordingWriter _writer;
    private readonly CancellationTokenSource _stop = new();
    private readonly ConcurrentDictionary<string, Task> _connections = new();
    private TcpListener? _listener;
    private Task? _acceptTask;
    private RecordingDiagnostic? _lastDiagnostic;

    /// <summary>Creates a proxy for the explicitly supplied upstream.</summary>
    public TcpRecordingProxy(TcpRecordingProxyOptions options, RecordingWriter writer)
    {
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _options.Validate();
        _writer = writer ?? throw new ArgumentNullException(nameof(writer));
    }

    /// <summary>Bound local endpoint after startup.</summary>
    public IPEndPoint LocalEndpoint => (IPEndPoint)(_listener?.LocalEndpoint ?? throw new InvalidOperationException("Proxy is not started."));

    /// <summary>Last safe operational diagnostic, if an upstream or capture operation failed.</summary>
    public RecordingDiagnostic? LastDiagnostic => Volatile.Read(ref _lastDiagnostic);

    /// <summary>Starts accepting connections on the configured loopback listener.</summary>
    public ValueTask StartAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (_listener is not null) throw new InvalidOperationException("Proxy already started.");
        _listener = new TcpListener(_options.ListenAddress, _options.ListenPort);
        _listener.Start(_options.MaximumConnections);
        _acceptTask = AcceptLoopAsync(_stop.Token);
        return ValueTask.CompletedTask;
    }

    /// <summary>Stops listener and active connections.</summary>
    public async ValueTask DisposeAsync()
    {
        _stop.Cancel();
        _listener?.Stop();
        try { if (_acceptTask is not null) await _acceptTask.ConfigureAwait(false); }
        catch (OperationCanceledException) { }
        await Task.WhenAll(_connections.Values).ConfigureAwait(false);
        _stop.Dispose();
    }

    private async Task AcceptLoopAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            TcpClient client;
            try { client = await _listener!.AcceptTcpClientAsync(cancellationToken).ConfigureAwait(false); }
            catch (OperationCanceledException) { break; }
            catch (ObjectDisposedException) { break; }
            if (_connections.Count >= _options.MaximumConnections) { client.Dispose(); continue; }
            string id = Guid.NewGuid().ToString("N");
            TaskCompletionSource completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
            if (!_connections.TryAdd(id, completion.Task)) { client.Dispose(); continue; }
            _ = RunConnectionAsync(client, id, cancellationToken, completion);
        }
    }

    private async Task RunConnectionAsync(TcpClient client, string id, CancellationToken cancellationToken, TaskCompletionSource completion)
    {
        try { await HandleConnectionAsync(client, id, cancellationToken).ConfigureAwait(false); }
        catch (RecordingException exception) { Volatile.Write(ref _lastDiagnostic, new RecordingDiagnostic(exception.Code, exception.Message, 0)); }
        catch (SocketException) { Volatile.Write(ref _lastDiagnostic, new RecordingDiagnostic("PROXY_UPSTREAM", "TCP upstream connection failed.", 0)); }
        catch (Exception) { Volatile.Write(ref _lastDiagnostic, new RecordingDiagnostic("PROXY_FAILURE", "TCP proxy connection failed.", 0)); }
        finally
        {
            completion.TrySetResult();
            _connections.TryRemove(id, out Task? ignored);
        }
    }

    private async Task HandleConnectionAsync(TcpClient client, string id, CancellationToken cancellationToken)
    {
        using (client)
        using (TcpClient upstream = new())
        using (CancellationTokenSource lifetime = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
        {
            try
            {
                await upstream.ConnectAsync(_options.Upstream.Address, _options.Upstream.Port, cancellationToken).ConfigureAwait(false);
                Task incoming = CopyAsync(client.GetStream(), upstream.GetStream(), id, CaptureDirection.ClientToUpstream, lifetime.Token);
                Task outgoing = CopyAsync(upstream.GetStream(), client.GetStream(), id, CaptureDirection.UpstreamToClient, lifetime.Token);
                Task firstCompleted = await Task.WhenAny(incoming, outgoing).ConfigureAwait(false);
                // A normal EOF is a TCP half-close. Propagate it to the opposite peer and let
                // the other direction finish instead of cancelling a write/record in progress.
                if (firstCompleted.IsFaulted || firstCompleted.IsCanceled) await lifetime.CancelAsync().ConfigureAwait(false);
                try { await Task.WhenAll(incoming, outgoing).ConfigureAwait(false); }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested || lifetime.IsCancellationRequested) { }
                catch (IOException) { await lifetime.CancelAsync().ConfigureAwait(false); }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { }
            catch (SocketException) { }
        }
    }

    private async Task CopyAsync(NetworkStream source, NetworkStream destination, string connectionId, CaptureDirection direction, CancellationToken cancellationToken)
    {
        byte[] buffer = new byte[_options.BufferSize];
        while (true)
        {
            int length = await source.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
            if (length == 0)
            {
                try { destination.Socket.Shutdown(SocketShutdown.Send); }
                catch (SocketException) { }
                catch (ObjectDisposedException) { }
                return;
            }
            await destination.WriteAsync(buffer.AsMemory(0, length), cancellationToken).ConfigureAwait(false);
            await _writer.WriteAsync(connectionId, direction, buffer.AsMemory(0, length), cancellationToken: cancellationToken).ConfigureAwait(false);
        }
    }
}
