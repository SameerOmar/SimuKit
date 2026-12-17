// -----------------------------------------------------------------------
//  <copyright file="HttpTransportPlugin.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text.Json;
using System.Threading.Channels;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SimuKit.Abstractions.Diagnostics;
using SimuKit.Abstractions.Models;
using SimuKit.Abstractions.Plugins;

namespace SimuKit.Transport.Http;

/// <summary>Registers an in-process loopback Kestrel transport.</summary>
public sealed class HttpTransportPlugin : ISimulatorPlugin
{
    /// <inheritdoc />
    public PluginDescriptor Descriptor { get; } = new("simukit.plugins.transport.http", new Version(1, 0), new Version(2, 0));

    /// <inheritdoc />
    public void Register(IPluginRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);
        registry.Register<ITransportAdapter>("transport.http", new Factory(), new ExtensionDescriptor(
            typeof(ITransportAdapter), "transport.http", "HTTP loopback transport", new Version(1, 0),
            new Uri("urn:simukit:settings:transport-http:v1"),
            ImmutableDictionary<string, string>.Empty.Add("http", "true").Add("requestResponse", "true"),
            ["any"]));
    }

    private sealed class Factory : ITransportAdapterFactory
    {
        public ITransportAdapter Create(ExtensionContext context, JsonElement settings)
        {
            return new HttpTransportAdapter(settings, context.TimeProvider, context.ReportDiagnostic);
        }
    }
}

internal sealed class HttpTransportAdapter : ITransportAdapter
{
    private readonly HttpSettings _settings;
    private readonly TimeProvider _timeProvider;
    private readonly Action<Diagnostic> _report;
    private readonly Channel<TransportEnvelope> _requests;
    private readonly HttpClient _callbackClient;
    private readonly ConcurrentDictionary<string, PendingResponse> _pending = new(StringComparer.Ordinal);
    private readonly SemaphoreSlim _pendingSlots;
    private readonly Channel<CallbackRequest> _callbacks;
    private WebApplication? _application;
    private CancellationTokenSource? _lifetime;
    private Task? _callbackWorker;
    private int _stopped;

    public HttpTransportAdapter(JsonElement settings, TimeProvider timeProvider, Action<Diagnostic> report)
    {
        _settings = HttpSettings.Parse(settings);
        _timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
        _report = report ?? throw new ArgumentNullException(nameof(report));
        _callbackClient = new HttpClient(new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            UseProxy = false,
            ConnectTimeout = _settings.RequestTimeout,
            PooledConnectionLifetime = TimeSpan.FromMinutes(2)
        })
        {
            Timeout = _settings.RequestTimeout
        };
        _callbacks = Channel.CreateBounded<CallbackRequest>(new BoundedChannelOptions(_settings.QueueCapacity)
        {
            FullMode = BoundedChannelFullMode.Wait,
            SingleReader = true,
            SingleWriter = false,
            AllowSynchronousContinuations = false
        });
        _pendingSlots = new SemaphoreSlim(_settings.QueueCapacity, _settings.QueueCapacity);
        _requests = Channel.CreateBounded<TransportEnvelope>(new BoundedChannelOptions(_settings.QueueCapacity)
        {
            FullMode = BoundedChannelFullMode.Wait,
            SingleReader = true,
            SingleWriter = false,
            AllowSynchronousContinuations = false
        });
    }

    public TransportCapabilities Capabilities
    {
        get;
    } = new(ImmutableHashSet.Create(StringComparer.Ordinal,
        "http", "requestResponse", "headers", "query", "body", "correlation", "concurrentRequests", "dynamicPort"));

    public async ValueTask<SimulationEndpoint> StartAsync(TransportStartContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        cancellationToken.ThrowIfCancellationRequested();
        if (_application is not null || Volatile.Read(ref _stopped) != 0)
        {
            throw new InvalidOperationException("HTTP transport can be started only once.");
        }

        _lifetime = CancellationTokenSource.CreateLinkedTokenSource(context.CancellationToken, cancellationToken);

        WebApplicationBuilder builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions { EnvironmentName = Environments.Production, ApplicationName = typeof(HttpTransportAdapter).Assembly.GetName().Name });
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(options =>
        {
            options.AddServerHeader = false;
            options.Limits.MaxRequestBodySize = _settings.MaximumRequestBodyBytes;
            options.Limits.RequestHeadersTimeout = TimeSpan.FromSeconds(10);
            options.Limits.MaxConcurrentConnections = _settings.QueueCapacity;
            options.Listen(_settings.Address, _settings.Port);
        });
        WebApplication application = builder.Build();
        application.Run(HandleRequestAsync);
        try
        {
            await application.StartAsync(_lifetime.Token).ConfigureAwait(false);
            ICollection<string>? addresses = application.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()?.Addresses;
            string address = addresses?.SingleOrDefault() ?? throw new InvalidOperationException("Kestrel did not publish its bound loopback address.");
            _application = application;
            _callbackWorker = ProcessCallbacksAsync(_lifetime.Token);
            return new SimulationEndpoint("http", address.TrimEnd('/') + "/", ImmutableDictionary<string, string>.Empty
                .Add("simulatorId", context.SimulatorId).Add("host", _settings.Address.ToString()).Add("port", new Uri(address).Port.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        }
        catch
        {
            _lifetime.Cancel();
            try
            {
                await application.StopAsync(CancellationToken.None).ConfigureAwait(false);
            }
            catch (InvalidOperationException) { }

            await application.DisposeAsync().ConfigureAwait(false);
            _application = null;
            _lifetime.Dispose();
            _lifetime = null;
            throw;
        }
    }

    public async IAsyncEnumerable<TransportEnvelope> ReceiveAsync([System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
    {
        using CancellationTokenRegistration cancellation = cancellationToken.Register(static state =>
        {
            ((ChannelWriter<TransportEnvelope>)state!).TryComplete();
        }, _requests.Writer);
        while (await _requests.Reader.WaitToReadAsync().ConfigureAwait(false))
        {
            while (_requests.Reader.TryRead(out TransportEnvelope? envelope))
            {
                if (cancellationToken.IsCancellationRequested) yield break;
                yield return envelope;
            }
        }
    }

    public async ValueTask SendAsync(TransportEnvelope envelope, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        cancellationToken.ThrowIfCancellationRequested();
        if (Volatile.Read(ref _stopped) != 0)
        {
            throw new InvalidOperationException("HTTP transport is stopped.");
        }

        if (StringComparer.Ordinal.Equals(envelope.EndpointId, "simukit.callback"))
        {
            QueueCallback(envelope, cancellationToken);
            return;
        }

        if (envelope.CorrelationId is not { Length: > 0 } correlationId || !_pending.TryGetValue(correlationId, out PendingResponse? pending))
        {
            _report(new Diagnostic("HTTP_LATE_RESPONSE", DiagnosticSeverity.Warning, "HTTP response had no live pending request; it was discarded.", CorrelationId: envelope.CorrelationId));
            return;
        }

        HttpResponseData response;
        try
        {
            response = HttpResponseData.FromEnvelope(envelope, _settings.MaximumResponseBodyBytes);
        }
        catch (InvalidOperationException)
        {
            _report(new Diagnostic("HTTP_RESPONSE_INVALID", DiagnosticSeverity.Error, "Behavior response exceeded HTTP limits or contained an invalid status/header.", CorrelationId: correlationId));
            pending.Completion.TrySetResult(new HttpResponseData(StatusCodes.Status500InternalServerError, null, [], ImmutableDictionary<string, string>.Empty));
            return;
        }

        if (!pending.Completion.TrySetResult(response))
        {
            _report(new Diagnostic("HTTP_DUPLICATE_RESPONSE", DiagnosticSeverity.Warning, "A second response was rejected for an already completed HTTP request.", CorrelationId: correlationId));
        }
    }

    public async ValueTask StopAsync(CancellationToken cancellationToken)
    {
        if (Interlocked.Exchange(ref _stopped, 1) != 0)
        {
            return;
        }

        _requests.Writer.TryComplete();
        _callbacks.Writer.TryComplete();
        foreach (KeyValuePair<string, PendingResponse> pair in _pending.ToArray())
        {
            if (_pending.TryRemove(pair.Key, out PendingResponse? pending))
            {
                _pendingSlots.Release();
                pending.Completion.TrySetCanceled();
            }
        }

        _lifetime?.Cancel();
        if (_callbackWorker is not null)
        {
            try
            {
                await _callbackWorker.ConfigureAwait(false);
            }
            catch (OperationCanceledException) { }

            _callbackWorker = null;
        }

        if (_application is not null)
        {
            try
            {
                await _application.StopAsync(cancellationToken).ConfigureAwait(false);
            }
            finally { await _application.DisposeAsync().ConfigureAwait(false); _application = null; }
        }

        _lifetime?.Dispose();
        _lifetime = null;
        _callbackClient.Dispose();
        _pendingSlots.Dispose();
    }

    public ValueTask DisposeAsync()
    {
        return StopAsync(CancellationToken.None);
    }

    private async Task HandleRequestAsync(HttpContext context)
    {
        if (_lifetime is null || Volatile.Read(ref _stopped) != 0)
        {
            context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            return;
        }

        if (!_pendingSlots.Wait(0))
        {
            context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            return;
        }

        if (context.Request.ContentLength is > 0 && context.Request.ContentLength > _settings.MaximumRequestBodyBytes)
        {
            _pendingSlots.Release();
            context.Response.StatusCode = StatusCodes.Status413PayloadTooLarge;
            return;
        }

        byte[] body;
        try
        {
            body = await ReadBoundedAsync(context.Request, _settings.MaximumRequestBodyBytes, context.RequestAborted).ConfigureAwait(false);
        }
        catch (BodyLimitException) { _pendingSlots.Release(); context.Response.StatusCode = StatusCodes.Status413PayloadTooLarge; return; }
        catch (OperationCanceledException) { _pendingSlots.Release(); return; }
        catch { _pendingSlots.Release(); throw; }

        string correlationId = Guid.NewGuid().ToString("N");
        TaskCompletionSource<HttpResponseData> completion = new TaskCompletionSource<HttpResponseData>(TaskCreationOptions.RunContinuationsAsynchronously);
        PendingResponse pending = new PendingResponse(completion);
        if (!_pending.TryAdd(correlationId, pending))
        {
            _pendingSlots.Release();
            context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            return;
        }

        using CancellationTokenSource requestDeadline = new CancellationTokenSource(_settings.RequestTimeout, _timeProvider);
        using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted, requestDeadline.Token, _lifetime.Token);
        using CancellationTokenRegistration registration = linked.Token.Register(static state => ((TaskCompletionSource<HttpResponseData>)state!).TrySetCanceled(), completion);

        try
        {
            ImmutableDictionary<string, string> metadata = BuildRequestMetadata(context, correlationId);
            TransportEnvelope request = new TransportEnvelope("http", body, correlationId: correlationId, timestamp: _timeProvider.GetUtcNow(), metadata: metadata);
            if (!_requests.Writer.TryWrite(request))
            {
                _report(new Diagnostic("HTTP_QUEUE_LIMIT", DiagnosticSeverity.Warning, "HTTP request was rejected because the bounded simulator ingress queue is full.", CorrelationId: correlationId));
                context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
                return;
            }

            HttpResponseData response;
            try
            {
                response = await completion.Task.WaitAsync(linked.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (requestDeadline.IsCancellationRequested && !context.RequestAborted.IsCancellationRequested && !_lifetime.IsCancellationRequested)
            {
                context.Response.StatusCode = StatusCodes.Status504GatewayTimeout;
                return;
            }
            catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
            {
                context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
                return;
            }

            context.Response.StatusCode = response.StatusCode;
            foreach (KeyValuePair<string, string> header in response.Headers)
            {
                context.Response.Headers[header.Key] = header.Value;
            }

            if (context.Request.Method.Equals("HEAD", StringComparison.OrdinalIgnoreCase) || response.StatusCode is StatusCodes.Status204NoContent or StatusCodes.Status205ResetContent or StatusCodes.Status304NotModified)
            {
                return;
            }

            if (response.ContentType is not null)
            {
                context.Response.ContentType = response.ContentType;
            }

            context.Response.ContentLength = response.Body.Length;
            await context.Response.Body.WriteAsync(response.Body, linked.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (linked.IsCancellationRequested) { }
        catch (Exception exception) when (exception is IOException or InvalidOperationException)
        {
            _report(new Diagnostic("HTTP_RESPONSE_FAILED", DiagnosticSeverity.Warning, "HTTP response could not be written to the client.", CorrelationId: correlationId));
        }
        finally
        {
            if (_pending.TryRemove(correlationId, out _))
            {
                _pendingSlots.Release();
            }
        }
    }

    private static ImmutableDictionary<string, string> BuildRequestMetadata(HttpContext context, string correlationId)
    {
        ImmutableDictionary<string, string>.Builder metadata = ImmutableDictionary.CreateBuilder<string, string>(StringComparer.OrdinalIgnoreCase);
        metadata["simukit.http.method"] = context.Request.Method;
        metadata["simukit.http.path"] = context.Request.Path.Value ?? "/";
        metadata["simukit.http.rawTarget"] = context.Features.Get<IHttpRequestFeature>()?.RawTarget ?? (context.Request.Path + context.Request.QueryString);
        metadata["simukit.http.query"] = JsonSerializer.Serialize(context.Request.Query.ToDictionary(pair => pair.Key, pair => pair.Value.ToArray(), StringComparer.OrdinalIgnoreCase));
        metadata["simukit.http.headers"] = JsonSerializer.Serialize(context.Request.Headers.ToDictionary(pair => pair.Key.ToLowerInvariant(), pair => pair.Value.ToArray(), StringComparer.OrdinalIgnoreCase));
        metadata["simukit.http.contentType"] = context.Request.ContentType ?? string.Empty;
        metadata["simukit.http.correlationId"] = correlationId;
        return metadata.ToImmutable();
    }

    private static async Task<byte[]> ReadBoundedAsync(HttpRequest request, int maximum, CancellationToken cancellationToken)
    {
        using MemoryStream output = new MemoryStream(Math.Min(maximum, request.ContentLength is > 0 and <= int.MaxValue ? (int)request.ContentLength : 4096));
        byte[] buffer = new byte[81920];
        while (true)
        {
            int count = await request.Body.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
            if (count == 0)
            {
                break;
            }

            if (output.Length + count > maximum)
            {
                throw new BodyLimitException();
            }

            await output.WriteAsync(buffer.AsMemory(0, count), cancellationToken).ConfigureAwait(false);
        }

        return output.ToArray();
    }

    private void QueueCallback(TransportEnvelope envelope, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!envelope.Metadata.TryGetValue("simukit.callback.target", out string? targetId) || !_settings.CallbackAllowlist.TryGetValue(targetId, out Uri? target))
        {
            _report(new Diagnostic("HTTP_CALLBACK_DENIED", DiagnosticSeverity.Warning, "Callback target is not present in the transport allowlist.", CorrelationId: envelope.CorrelationId));
            return;
        }

        if (envelope.Payload.Length > _settings.MaximumRequestBodyBytes)
        {
            _report(new Diagnostic("HTTP_CALLBACK_LIMIT", DiagnosticSeverity.Warning, "Callback body exceeds the configured request payload limit.", CorrelationId: envelope.CorrelationId));
            return;
        }

        string method = envelope.Metadata.GetValueOrDefault("simukit.callback.method", "POST");
        if (method is not ("POST" or "PUT" or "PATCH"))
        {
            _report(new Diagnostic("HTTP_CALLBACK_DENIED", DiagnosticSeverity.Warning, "Callback method must be POST, PUT, or PATCH.", CorrelationId: envelope.CorrelationId));
            return;
        }

        if (!_callbacks.Writer.TryWrite(new CallbackRequest(targetId, target, method, envelope.Metadata.GetValueOrDefault("simukit.callback.contentType", "application/json"),
                envelope.Payload.ToArray(), envelope.CorrelationId)))
        {
            _report(new Diagnostic("HTTP_CALLBACK_QUEUE_LIMIT", DiagnosticSeverity.Warning, "Callback was rejected because the bounded callback queue is full.", CorrelationId: envelope.CorrelationId));
        }
    }

    private async Task ProcessCallbacksAsync(CancellationToken cancellationToken)
    {
        try
        {
            await foreach (CallbackRequest? callback in _callbacks.Reader.ReadAllAsync(cancellationToken).ConfigureAwait(false))
            {
                await SendCallbackAsync(callback, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { }
    }

    private async Task SendCallbackAsync(CallbackRequest callback, CancellationToken cancellationToken)
    {
        try
        {
            using HttpRequestMessage request = new HttpRequestMessage(new HttpMethod(callback.Method), callback.Target)
            {
                Content = new ByteArrayContent(callback.Body)
            };
            request.Content.Headers.ContentType = MediaTypeHeaderValue.Parse(callback.ContentType);
            using HttpResponseMessage response = await _callbackClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
            _report(new Diagnostic("HTTP_CALLBACK_COMPLETED", DiagnosticSeverity.Information,
                response.IsSuccessStatusCode ? "Allowlisted HTTP callback completed." : $"Allowlisted HTTP callback returned status {(int)response.StatusCode}.",
                CorrelationId: callback.CorrelationId));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception exception) when (exception is HttpRequestException or IOException or InvalidOperationException or FormatException or ArgumentException)
        {
            _report(new Diagnostic("HTTP_CALLBACK_FAILED", DiagnosticSeverity.Warning, "Allowlisted HTTP callback failed.", CorrelationId: callback.CorrelationId));
        }
    }

    private sealed record PendingResponse(TaskCompletionSource<HttpResponseData> Completion);
    private sealed record CallbackRequest(string TargetId, Uri Target, string Method, string ContentType, byte[] Body, string? CorrelationId);
    private sealed record HttpResponseData(int StatusCode, string? ContentType, byte[] Body, ImmutableDictionary<string, string> Headers)
    {
        public static HttpResponseData FromEnvelope(TransportEnvelope envelope, int maximumBodyBytes)
        {
            if (envelope.Payload.Length > maximumBodyBytes)
            {
                throw new InvalidOperationException("HTTP response exceeds maximumResponseBodyBytes.");
            }

            ImmutableDictionary<string, string> metadata = envelope.Metadata;
            int status = metadata.TryGetValue("simukit.response.statusCode", out string? statusText) && int.TryParse(statusText, out int parsed) ? parsed : StatusCodes.Status200OK;
            if (status is < 100 or > 599)
            {
                throw new InvalidOperationException("HTTP status code must be between 100 and 599.");
            }

            ImmutableDictionary<string, string>.Builder headers = ImmutableDictionary.CreateBuilder<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (KeyValuePair<string, string> pair in metadata.Where(pair => pair.Key.StartsWith("simukit.response.header.", StringComparison.OrdinalIgnoreCase)))
            {
                string name = pair.Key["simukit.response.header.".Length..];
                ValidateHeader(name, pair.Value);
                if (name.Equals("Content-Length", StringComparison.OrdinalIgnoreCase) || name.Equals("Transfer-Encoding", StringComparison.OrdinalIgnoreCase) || name.Equals("Connection", StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException($"Response header '{name}' is managed by Kestrel and cannot be configured.");
                }

                headers[name] = pair.Value;
            }

            byte[] body = envelope.Payload.ToArray();
            string? contentType = metadata.GetValueOrDefault("simukit.response.contentType");
            if (contentType is not null)
            {
                ValidateHeader("Content-Type", contentType);
            }

            return new HttpResponseData(status, contentType, body, headers.ToImmutable());
        }

        private static void ValidateHeader(string name, string value)
        {
            if (string.IsNullOrWhiteSpace(name) || name.Any(character => character <= 32 || character >= 127 || "()<>@,;:\\\"/[]?={}".Contains(character)) || value.Contains('\r') || value.Contains('\n'))
            {
                throw new InvalidOperationException("HTTP response header contains an invalid name or CR/LF value.");
            }
        }
    }

    private sealed class BodyLimitException : Exception;
}

internal sealed record HttpSettings(IPAddress Address, int Port, int MaximumRequestBodyBytes, int MaximumResponseBodyBytes, int QueueCapacity, TimeSpan RequestTimeout,
    ImmutableDictionary<string, Uri> CallbackAllowlist, bool AllowPrivateCallbackTargets)
{
    public static HttpSettings Parse(JsonElement json)
    {
        if (json.ValueKind != JsonValueKind.Object)
        {
            throw new ArgumentException("HTTP settings must be an object.", nameof(json));
        }

        HashSet<string> allowed = new HashSet<string>(["host", "port", "maximumRequestBodyBytes", "maximumResponseBodyBytes", "queueCapacity", "requestTimeoutMs", "callbackAllowlist", "allowPrivateCallbackTargets"], StringComparer.Ordinal);
        foreach (JsonProperty property in json.EnumerateObject())
        {
            if (!allowed.Contains(property.Name))
            {
                throw new ArgumentException($"Unknown HTTP setting '{property.Name}'.", nameof(json));
            }
        }

        string? host = json.TryGetProperty("host", out JsonElement hostValue) ? hostValue.GetString() : "127.0.0.1";
        if (!IPAddress.TryParse(host, out IPAddress? address) || !IPAddress.IsLoopback(address))
        {
            throw new ArgumentException("HTTP host must be an explicit IPv4 or IPv6 loopback address.", nameof(json));
        }

        int port = ReadInt(json, "port", 0, 0, 65535);
        int request = ReadInt(json, "maximumRequestBodyBytes", 1024 * 1024, 1, 16 * 1024 * 1024);
        int response = ReadInt(json, "maximumResponseBodyBytes", 1024 * 1024, 1, 16 * 1024 * 1024);
        int queue = ReadInt(json, "queueCapacity", 256, 1, 8192);
        int timeout = ReadInt(json, "requestTimeoutMs", 30000, 1, 600000);
        bool allowPrivate = false;
        if (json.TryGetProperty("allowPrivateCallbackTargets", out JsonElement privateValue))
        {
            if (privateValue.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            {
                throw new ArgumentException("allowPrivateCallbackTargets must be a boolean.", nameof(json));
            }

            allowPrivate = privateValue.ValueKind == JsonValueKind.True;
        }

        ImmutableDictionary<string, Uri>.Builder callbacks = ImmutableDictionary.CreateBuilder<string, Uri>(StringComparer.Ordinal);
        if (json.TryGetProperty("callbackAllowlist", out JsonElement callbackSettings))
        {
            if (callbackSettings.ValueKind != JsonValueKind.Object)
            {
                throw new ArgumentException("callbackAllowlist must be an object keyed by callback ID.", nameof(json));
            }

            foreach (JsonProperty target in callbackSettings.EnumerateObject())
            {
                if (string.IsNullOrWhiteSpace(target.Name) || target.Value.ValueKind != JsonValueKind.String ||
                    !Uri.TryCreate(target.Value.GetString(), UriKind.Absolute, out Uri? uri) ||
                    uri.Scheme is not ("http" or "https") || !string.IsNullOrEmpty(uri.UserInfo) || !string.IsNullOrEmpty(uri.Fragment) ||
                    !IPAddress.TryParse(uri.Host.Trim('[', ']'), out IPAddress? targetAddress))
                {
                    throw new ArgumentException($"Callback '{target.Name}' must use an absolute HTTP(S) URI with an IP literal host and no credentials or fragment.", nameof(json));
                }

                if (!allowPrivate && IsNonPublic(targetAddress))
                {
                    throw new ArgumentException($"Callback '{target.Name}' targets a private or special-use IP; set allowPrivateCallbackTargets only for an explicitly trusted target.", nameof(json));
                }

                callbacks.Add(target.Name, uri);
            }
        }

        return new HttpSettings(address, port, request, response, queue, TimeSpan.FromMilliseconds(timeout), callbacks.ToImmutable(), allowPrivate);
    }

    private static int ReadInt(JsonElement json, string name, int fallback, int minimum, int maximum)
    {
        if (!json.TryGetProperty(name, out JsonElement value))
        {
            return fallback;
        }

        if (value.ValueKind != JsonValueKind.Number || !value.TryGetInt32(out int number) || number < minimum || number > maximum)
        {
            throw new ArgumentOutOfRangeException(name, $"{name} must be in range {minimum} through {maximum}.");
        }

        return number;
    }

    private static bool IsNonPublic(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        if (IPAddress.IsLoopback(address) || address.Equals(IPAddress.Any) || address.Equals(IPAddress.IPv6Any) ||
            address.Equals(IPAddress.IPv6None) || address.IsIPv6LinkLocal || address.IsIPv6SiteLocal || address.IsIPv6Multicast)
        {
            return true;
        }

        byte[] bytes = address.GetAddressBytes();
        if (address.AddressFamily == AddressFamily.InterNetwork)
        {
            return bytes[0] == 0 || bytes[0] == 10 || bytes[0] == 127 || (bytes[0] == 169 && bytes[1] == 254) ||
                (bytes[0] == 172 && bytes[1] is >= 16 and <= 31) || (bytes[0] == 192 && bytes[1] == 168) ||
                (bytes[0] == 100 && bytes[1] is >= 64 and <= 127) || bytes[0] >= 224 ||
                (bytes[0] == 192 && bytes[1] == 0 && bytes[2] == 2) ||
                (bytes[0] == 198 && bytes[1] is 18 or 19 or 51) ||
                (bytes[0] == 203 && bytes[1] == 0 && bytes[2] == 113) ||
                (bytes[0] == 192 && bytes[1] == 0 && bytes[2] == 0) ||
                (bytes[0] == 192 && bytes[1] == 88 && bytes[2] == 99);
        }

        return (bytes[0] & 0xFE) == 0xFC;
    }
}
