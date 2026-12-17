// -----------------------------------------------------------------------
//  <copyright file="SimuKitRemoteClient.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Net.Http.Json;
using System.Net.Http.Headers;
using System.Net.WebSockets;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using SimuKit.Server.Contracts;

namespace SimuKit.Server.Client;

/// <summary>HTTP client for authenticated, versioned SimuKit session control.</summary>
public sealed class SimuKitRemoteClient : IDisposable
{
    private const string ApiPrefix = "api/v1/";
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);
    private readonly HttpClient _httpClient;
    private readonly bool _ownsClient;

    /// <summary>Creates an owned <see cref="HttpClient"/> for the server endpoint.</summary>
    public SimuKitRemoteClient(SimuKitRemoteClientOptions options)
        : this(CreateClient(ValidateOptions(options)), ValidateOptions(options), ownsClient: true)
    {
    }

    /// <summary>Uses a caller-owned <see cref="HttpClient"/> with bearer authorization configured per request.</summary>
    public SimuKitRemoteClient(HttpClient httpClient, SimuKitRemoteClientOptions options)
        : this(httpClient, ValidateOptions(options), ownsClient: false)
    {
    }

    private SimuKitRemoteClient(HttpClient httpClient, SimuKitRemoteClientOptions options, bool ownsClient)
    {
        ArgumentNullException.ThrowIfNull(httpClient);
        options.Validate();
        _httpClient = httpClient;
        if (_httpClient.BaseAddress is null)
            _httpClient.BaseAddress = EnsureTrailingSlash(options.BaseAddress);
        else if (_httpClient.BaseAddress != EnsureTrailingSlash(options.BaseAddress))
            throw new ArgumentException("HttpClient.BaseAddress must match the configured SimuKit server address.", nameof(httpClient));
        _ownsClient = ownsClient;
        _options = options;
    }

    private readonly SimuKitRemoteClientOptions _options;

    /// <summary>Creates an isolated session from an approved workspace identifier.</summary>
    public async Task<SessionResponse> CreateSessionAsync(string workspaceId, CancellationToken cancellationToken = default)
    {
        SessionCreateResponse response = await SendAsync<SessionCreateRequest, SessionCreateResponse>(HttpMethod.Post, "sessions", new SessionCreateRequest(workspaceId), cancellationToken).ConfigureAwait(false);
        return response.Session;
    }

    /// <summary>Gets one session owned by the authenticated API identity.</summary>
    public Task<SessionResponse> GetSessionAsync(Guid sessionId, CancellationToken cancellationToken = default)
    {
        return GetAsync<SessionResponse>($"sessions/{sessionId:D}", cancellationToken);
    }

    /// <summary>Stops and disposes a session. Repeating a stop for an absent session succeeds.</summary>
    public async Task StopSessionAsync(Guid sessionId, CancellationToken cancellationToken = default)
    {
        using HttpRequestMessage request = CreateRequest(HttpMethod.Delete, $"sessions/{sessionId:D}");
        using HttpResponseMessage response = await _httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
        await EnsureSuccessAsync(response, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Lists sanitized simulator state and endpoint snapshots.</summary>
    public Task<IReadOnlyList<SimulatorResponse>> GetSimulatorsAsync(Guid sessionId, CancellationToken cancellationToken = default)
    {
        return GetAsync<IReadOnlyList<SimulatorResponse>>($"sessions/{sessionId:D}/simulators", cancellationToken);
    }

    /// <summary>Queues a named external simulator event.</summary>
    public Task TriggerEventAsync(Guid sessionId, string simulatorId, SimulatorEventRequest simulatorEvent, CancellationToken cancellationToken = default)
    {
        return SendNoContentAsync(HttpMethod.Post, $"sessions/{sessionId:D}/simulators/{Escape(simulatorId)}/events", simulatorEvent, cancellationToken);
    }

    /// <summary>Changes a declared, typed runtime variable.</summary>
    public Task SetVariableAsync(Guid sessionId, string simulatorId, VariableUpdateRequest update, CancellationToken cancellationToken = default)
    {
        return SendNoContentAsync(HttpMethod.Patch, $"sessions/{sessionId:D}/simulators/{Escape(simulatorId)}/variables", update, cancellationToken);
    }

    /// <summary>Enables or disables a declared profile fault.</summary>
    public Task SetFaultAsync(Guid sessionId, string simulatorId, FaultUpdateRequest update, CancellationToken cancellationToken = default)
    {
        return SendNoContentAsync(HttpMethod.Post, $"sessions/{sessionId:D}/simulators/{Escape(simulatorId)}/faults", update, cancellationToken);
    }

    /// <summary>Reads a bounded metadata-only traffic page.</summary>
    public Task<TrafficResponse> GetTrafficAsync(Guid sessionId, long after = 0, int limit = 100, CancellationToken cancellationToken = default)
    {
        return GetAsync<TrafficResponse>($"sessions/{sessionId:D}/traffic?after={after}&limit={limit}", cancellationToken);
    }

    /// <summary>Lists safe extension identifiers and capabilities.</summary>
    public Task<PluginCatalogResponse> GetPluginsAsync(CancellationToken cancellationToken = default)
    {
        return GetAsync<PluginCatalogResponse>("plugins", cancellationToken);
    }

    /// <summary>Reads control-plane bind and advertised management addresses.</summary>
    public Task<ServerInfoResponse> GetServerInfoAsync(CancellationToken cancellationToken = default)
    {
        return GetAsync<ServerInfoResponse>("info", cancellationToken);
    }

    /// <summary>Streams SignalR trace diagnostics with bounded server subscriptions and reconnect cursor.</summary>
    public async IAsyncEnumerable<TrafficRecordResponse> ReadDiagnosticsAsync(Guid sessionId, long after = 0, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        if (after < 0) throw new ArgumentOutOfRangeException(nameof(after));
        using ClientWebSocket socket = new();
        socket.Options.SetRequestHeader("Authorization", "Bearer " + _options.BearerToken);
        UriBuilder address = new(_options.BaseAddress)
        {
            Scheme = _options.BaseAddress.Scheme == "https" ? "wss" : "ws",
            Path = _options.BaseAddress.AbsolutePath.TrimEnd('/') + "/api/v1/diagnostics",
            Query = string.Empty
        };
        await socket.ConnectAsync(address.Uri, cancellationToken).ConfigureAwait(false);
        SignalRJsonReader reader = new(socket);
        await SendSignalRMessageAsync(socket, "{\"protocol\":\"json\",\"version\":1}", cancellationToken).ConfigureAwait(false);
        string handshake = await reader.ReadMessageAsync(cancellationToken).ConfigureAwait(false)
            ?? throw new EndOfStreamException("SignalR server closed before completing the protocol handshake.");
        using (JsonDocument handshakeDocument = JsonDocument.Parse(handshake))
        {
            if (handshakeDocument.RootElement.TryGetProperty("error", out JsonElement error))
                throw new InvalidDataException("SignalR handshake failed: " + error.GetString());
        }

        string invocation = JsonSerializer.Serialize(new
        {
            type = 1,
            invocationId = "1",
            target = "Subscribe",
            arguments = new object[] { sessionId.ToString("D"), after }
        }, SerializerOptions);
        await SendSignalRMessageAsync(socket, invocation, cancellationToken).ConfigureAwait(false);
        while (!cancellationToken.IsCancellationRequested)
        {
            string? message = await reader.ReadMessageAsync(cancellationToken).ConfigureAwait(false);
            if (message is null) yield break;
            using JsonDocument document = JsonDocument.Parse(message);
            JsonElement root = document.RootElement;
            if (root.TryGetProperty("type", out JsonElement type) && type.GetInt32() == 1 && root.TryGetProperty("target", out JsonElement target))
            {
                string eventName = target.GetString() ?? string.Empty;
                JsonElement arguments = root.GetProperty("arguments");
                if (eventName == "Gap")
                {
                    DiagnosticGapResponse gap = arguments[0].Deserialize<DiagnosticGapResponse>(SerializerOptions)
                        ?? throw new InvalidDataException("Server returned an invalid diagnostic gap event.");
                    throw new DiagnosticStreamGapException(gap.FirstAvailableSequence, gap.LatestSequence);
                }
                if (eventName is "Trace" or "Diagnostic")
                {
                    TrafficRecordResponse record = arguments[0].Deserialize<TrafficRecordResponse>(SerializerOptions)
                        ?? throw new InvalidDataException("Server returned an invalid trace event.");
                    yield return record;
                }
                if (eventName == "SessionEnded") yield break;
            }
            else if (root.TryGetProperty("type", out type) && type.GetInt32() == 3 && root.TryGetProperty("invocationId", out JsonElement invocationId) && invocationId.GetString() == "1")
            {
                if (root.TryGetProperty("error", out JsonElement invocationError))
                {
                    string invocationMessage = invocationError.GetString() ?? "SignalR subscription was rejected.";
                    string code = invocationMessage.Contains("DIAGNOSTIC_STREAM_QUOTA_EXCEEDED", StringComparison.Ordinal)
                        ? "DIAGNOSTIC_STREAM_QUOTA_EXCEEDED"
                        : "DIAGNOSTIC_SUBSCRIPTION_FAILED";
                    throw new SimuKitServerException(code == "DIAGNOSTIC_STREAM_QUOTA_EXCEEDED"
                        ? System.Net.HttpStatusCode.TooManyRequests
                        : System.Net.HttpStatusCode.Conflict, code, invocationMessage);
                }
                yield break;
            }
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_ownsClient) _httpClient.Dispose();
    }

    private static HttpClient CreateClient(SimuKitRemoteClientOptions options)
    {
        options.Validate();
        HttpClient client = new() { BaseAddress = EnsureTrailingSlash(options.BaseAddress) };
        return client;
    }

    private static SimuKitRemoteClientOptions ValidateOptions(SimuKitRemoteClientOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.Validate();
        return options;
    }

    private async Task<TResponse> GetAsync<TResponse>(string path, CancellationToken cancellationToken)
    {
        using HttpRequestMessage request = CreateRequest(HttpMethod.Get, path);
        using HttpResponseMessage response = await _httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
        await EnsureSuccessAsync(response, cancellationToken).ConfigureAwait(false);
        return (await response.Content.ReadFromJsonAsync<TResponse>(SerializerOptions, cancellationToken).ConfigureAwait(false))
            ?? throw new InvalidDataException("Server returned an empty response body.");
    }

    private async Task<TResponse> SendAsync<TRequest, TResponse>(HttpMethod method, string path, TRequest body, CancellationToken cancellationToken)
    {
        using HttpRequestMessage request = CreateRequest(method, path);
        request.Content = JsonContent.Create(body, options: SerializerOptions);
        using HttpResponseMessage response = await _httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
        await EnsureSuccessAsync(response, cancellationToken).ConfigureAwait(false);
        return (await response.Content.ReadFromJsonAsync<TResponse>(SerializerOptions, cancellationToken).ConfigureAwait(false))
            ?? throw new InvalidDataException("Server returned an empty response body.");
    }

    private async Task SendNoContentAsync<TRequest>(HttpMethod method, string path, TRequest body, CancellationToken cancellationToken)
    {
        using HttpRequestMessage request = CreateRequest(method, path);
        request.Content = JsonContent.Create(body, options: SerializerOptions);
        using HttpResponseMessage response = await _httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
        await EnsureSuccessAsync(response, cancellationToken).ConfigureAwait(false);
    }

    private HttpRequestMessage CreateRequest(HttpMethod method, string path)
    {
        HttpRequestMessage request = new(method, ApiPrefix + path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _options.BearerToken);
        return request;
    }

    private static async Task SendSignalRMessageAsync(ClientWebSocket socket, string json, CancellationToken cancellationToken)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(json + '\u001e');
        await socket.SendAsync(bytes.AsMemory(), WebSocketMessageType.Text, endOfMessage: true, cancellationToken).ConfigureAwait(false);
    }

    private static async Task EnsureSuccessAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        if (!response.IsSuccessStatusCode)
        {
            ApiErrorResponse? error = await response.Content.ReadFromJsonAsync<ApiErrorResponse>(SerializerOptions, cancellationToken).ConfigureAwait(false);
            throw new SimuKitServerException(response.StatusCode, error?.Code ?? "SERVER_HTTP_ERROR", error?.Detail ?? "The SimuKit server request failed.");
        }
    }

    private static string Escape(string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);
        return Uri.EscapeDataString(value);
    }

    private static Uri EnsureTrailingSlash(Uri uri)
    {
        return uri.AbsoluteUri.EndsWith("/", StringComparison.Ordinal) ? uri : new Uri(uri.AbsoluteUri + "/", UriKind.Absolute);
    }
}
