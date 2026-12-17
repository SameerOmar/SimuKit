// -----------------------------------------------------------------------
//  <copyright file="WebSocketTransportAdapter.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Net;
using System.Net.WebSockets;
using System.Text.Json;
using System.Threading.Channels;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SimuKit.Abstractions.Diagnostics;
using SimuKit.Abstractions.Models;
using SimuKit.Abstractions.Plugins;

namespace SimuKit.Transport.Network;

internal sealed class WebSocketTransportAdapter : ITransportAdapter
{
    private readonly NetworkSettings _settings;
    private readonly TimeProvider _timeProvider;
    private readonly Action<Diagnostic> _report;
    private readonly Channel<TransportEnvelope> _received;
    private readonly ConcurrentDictionary<string, WebSocket> _sockets = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _sendGates = new(StringComparer.Ordinal);
    private readonly SemaphoreSlim _connectionSlots;
    private readonly HashSet<string> _allowedOrigins;
    private WebApplication? _application;
    private CancellationTokenSource? _lifetime;
    private int _stopped;

    public WebSocketTransportAdapter(JsonElement settings, TimeProvider timeProvider, Action<Diagnostic> report)
    {
        _settings = NetworkSettings.Parse(settings, "maxConnections", "maximumMessageBytes", "path", "allowedOrigins");
        _timeProvider = timeProvider;
        _report = report;
        _received = NetworkTransportHelpers.CreateQueue(_settings.QueueCapacity);
        _connectionSlots = new SemaphoreSlim(_settings.MaxConnections, _settings.MaxConnections);
        _allowedOrigins = _settings.AllowedOrigins.ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    public TransportCapabilities Capabilities { get; } = new(ImmutableHashSet.Create(StringComparer.Ordinal, "websocket", "message", "connection", "dynamicPort", "text", "binary", "fragmentation"));

    public async ValueTask<SimulationEndpoint> StartAsync(TransportStartContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        cancellationToken.ThrowIfCancellationRequested();
        NetworkTransportHelpers.EnsureNotStarted(_lifetime, _stopped);
        _lifetime = CancellationTokenSource.CreateLinkedTokenSource(context.CancellationToken, cancellationToken);
        WebApplicationBuilder builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions { EnvironmentName = Environments.Production, ApplicationName = typeof(WebSocketTransportAdapter).Assembly.GetName().Name });
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(options =>
        {
            options.AddServerHeader = false;
            options.Limits.MaxConcurrentConnections = _settings.MaxConnections;
            options.Limits.RequestHeadersTimeout = TimeSpan.FromSeconds(10);
            options.Listen(_settings.Address, _settings.Port);
        });
        WebApplication app = builder.Build();
        app.UseWebSockets();
        app.Run(HandleRequestAsync);
        try
        {
            await app.StartAsync(_lifetime.Token).ConfigureAwait(false);
            string address = app.Services.GetRequiredService<Microsoft.AspNetCore.Hosting.Server.IServer>().Features
                .Get<Microsoft.AspNetCore.Hosting.Server.Features.IServerAddressesFeature>()?.Addresses.SingleOrDefault()
                ?? throw new InvalidOperationException("Kestrel did not publish its WebSocket address.");
            _application = app;
            Uri baseUri = new(address);
            string host = baseUri.Host.Contains(':', StringComparison.Ordinal) ? "[" + baseUri.Host + "]" : baseUri.Host;
            string wsAddress = "ws://" + host + ":" + baseUri.Port.ToString(System.Globalization.CultureInfo.InvariantCulture) + _settings.Path;
            return new SimulationEndpoint("websocket", wsAddress, ImmutableDictionary<string, string>.Empty.Add("simulatorId", context.SimulatorId).Add("path", _settings.Path).Add("port", baseUri.Port.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        }
        catch
        {
            _lifetime.Cancel();
            await app.StopAsync(CancellationToken.None).ConfigureAwait(false);
            await app.DisposeAsync().ConfigureAwait(false);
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
        if (Volatile.Read(ref _stopped) != 0 || id is null || !_sockets.TryGetValue(id, out WebSocket? socket) || socket.State != WebSocketState.Open)
        {
            throw new InvalidOperationException("WebSocket connection is no longer available.");
        }

        if (envelope.Payload.Length > _settings.MaximumMessageBytes)
        {
            throw new InvalidOperationException("WebSocket message exceeds configured maximum.");
        }

        WebSocketMessageType type = envelope.Metadata.TryGetValue("simukit.websocket.messageType", out string? text) && text == "text"
            ? WebSocketMessageType.Text : WebSocketMessageType.Binary;
        SemaphoreSlim gate = _sendGates.GetOrAdd(id, static _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await socket.SendAsync(envelope.Payload.AsMemory(), type, true, cancellationToken).ConfigureAwait(false);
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
        foreach (WebSocket socket in _sockets.Values)
        {
            socket.Abort();
            socket.Dispose();
        }

        if (_application is not null)
        {
            await _application.StopAsync(CancellationToken.None).ConfigureAwait(false);
            await _application.DisposeAsync().ConfigureAwait(false);
        }

        _sockets.Clear();
        _sendGates.Clear();
        _received.Writer.TryComplete();
        _lifetime?.Dispose();
        _lifetime = null;
        _application = null;
        cancellationToken.ThrowIfCancellationRequested();
    }

    public async ValueTask DisposeAsync() => await StopAsync(CancellationToken.None).ConfigureAwait(false);

    private async Task HandleRequestAsync(HttpContext context)
    {
        using CancellationTokenSource requestLifetime = CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted, _lifetime?.Token ?? CancellationToken.None);
        CancellationToken requestToken = requestLifetime.Token;
        if (!StringComparer.Ordinal.Equals(context.Request.Path.Value, _settings.Path))
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        string? origin = context.Request.Headers.Origin.FirstOrDefault();
        if (origin is not null && !_allowedOrigins.Contains(origin))
        {
            _report(new Diagnostic("NET_WS_ORIGIN_DENIED", DiagnosticSeverity.Warning, "WebSocket origin was not allowlisted."));
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return;
        }

        if (!context.WebSockets.IsWebSocketRequest)
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            return;
        }

        if (!_connectionSlots.Wait(0))
        {
            context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            return;
        }

        WebSocket socket = await context.WebSockets.AcceptWebSocketAsync().ConfigureAwait(false);
        string id = Guid.NewGuid().ToString("N");
        _sockets[id] = socket;
        byte[] buffer = new byte[8192];
        try
        {
            while (socket.State == WebSocketState.Open && !context.RequestAborted.IsCancellationRequested)
            {
                using MemoryStream message = new();
                WebSocketReceiveResult result;
                do
                {
                    result = await socket.ReceiveAsync(buffer, requestToken).ConfigureAwait(false);
                    if (result.MessageType == WebSocketMessageType.Close) return;
                    if (message.Length + result.Count > _settings.MaximumMessageBytes)
                    {
                        _report(new Diagnostic("NET_WS_MESSAGE_LIMIT", DiagnosticSeverity.Warning, "Oversized WebSocket message rejected."));
                        await socket.CloseAsync(WebSocketCloseStatus.MessageTooBig, "Message limit exceeded", CancellationToken.None).ConfigureAwait(false);
                        return;
                    }

                    message.Write(buffer, 0, result.Count);
                }
                while (!result.EndOfMessage);

                ImmutableDictionary<string, string> metadata = ImmutableDictionary<string, string>.Empty
                    .Add("simukit.websocket.messageType", result.MessageType == WebSocketMessageType.Text ? "text" : "binary");
                await _received.Writer.WriteAsync(new TransportEnvelope("websocket", message.ToArray(), id, id, _timeProvider.GetUtcNow(), metadata), requestToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (requestToken.IsCancellationRequested) { }
        catch (WebSocketException) { }
        catch (ChannelClosedException) { }
        finally
        {
            _sockets.TryRemove(id, out _);
            _sendGates.TryRemove(id, out _);
            socket.Dispose();
            _connectionSlots.Release();
        }
    }
}
