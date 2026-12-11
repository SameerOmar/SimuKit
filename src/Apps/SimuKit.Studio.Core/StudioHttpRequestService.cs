// -----------------------------------------------------------------------
//  <copyright file="StudioHttpRequestService.cs" company="Excerya">
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Text;
using System.Text.Json;

namespace SimuKit.Studio.Core;

/// <summary>Sends bounded HTTP previews to an active Studio simulation endpoint.</summary>
public sealed class StudioHttpRequestService : IDisposable
{
    private const int MaximumBodyBytes = 1_048_576;
    private readonly HttpClient _client;
    private readonly TimeProvider _timeProvider;

    /// <summary>Creates a loopback-only request client with bounded connection and response time.</summary>
    public StudioHttpRequestService(TimeProvider? timeProvider = null, HttpMessageHandler? handler = null)
    {
        _timeProvider = timeProvider ?? TimeProvider.System;
        _client = new HttpClient(handler ?? new SocketsHttpHandler { ConnectTimeout = TimeSpan.FromSeconds(3), PooledConnectionLifetime = TimeSpan.FromMinutes(2) })
        { Timeout = TimeSpan.FromSeconds(10) };
    }

    /// <summary>Sends one actual request to the selected active simulation endpoint.</summary>
    public async Task<StudioHttpRequestResult> SendAsync(string endpointAddress, string method, string path, string headersJson,
        string body, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(endpointAddress);
        ArgumentException.ThrowIfNullOrWhiteSpace(method);
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(headersJson);
        ArgumentNullException.ThrowIfNull(body);
        if (!Uri.TryCreate(endpointAddress, UriKind.Absolute, out Uri? endpoint) || endpoint.Scheme != Uri.UriSchemeHttp || !endpoint.IsLoopback)
            throw new InvalidOperationException("HTTP preview only sends to an active loopback HTTP simulation endpoint.");
        if (!path.StartsWith('/') || path.StartsWith("//", StringComparison.Ordinal) || path.Any(char.IsControl))
            throw new ArgumentException("Request path must be an absolute-path reference on the active endpoint.", nameof(path));
        if (Encoding.UTF8.GetByteCount(body) > MaximumBodyBytes) throw new InvalidDataException("Request body exceeds the 1 MiB preview limit.");
        Uri requestUri = new(endpoint, path);
        if (!StringComparer.OrdinalIgnoreCase.Equals(requestUri.Authority, endpoint.Authority))
            throw new InvalidOperationException("Request path cannot change the active endpoint authority.");
        using JsonDocument headersDocument = JsonDocument.Parse(headersJson);
        if (headersDocument.RootElement.ValueKind != JsonValueKind.Object || headersDocument.RootElement.EnumerateObject().Count() > 32)
            throw new InvalidDataException("Request headers must be a JSON object with at most 32 entries.");

        using HttpRequestMessage request = new(new HttpMethod(method), requestUri);
        foreach (JsonProperty header in headersDocument.RootElement.EnumerateObject())
        {
            if (header.Value.ValueKind != JsonValueKind.String) throw new InvalidDataException($"Header '{header.Name}' must have a string value.");
            string value = header.Value.GetString()!;
            if (value.Length > 8_192 || value.Any(character => character is '\r' or '\n' or '\0'))
                throw new InvalidDataException($"Header '{header.Name}' exceeds the preview limit or contains a control character.");
            if (!request.Headers.TryAddWithoutValidation(header.Name, value))
            {
                request.Content ??= new StringContent(body, Encoding.UTF8, "application/json");
                if (!request.Content.Headers.TryAddWithoutValidation(header.Name, value))
                    throw new InvalidDataException($"Header '{header.Name}' is not a supported request or content header.");
            }
        }
        if (request.Content is null && !string.IsNullOrEmpty(body)) request.Content = new StringContent(body, Encoding.UTF8, "application/json");

        long start = _timeProvider.GetTimestamp();
        using HttpResponseMessage response = await _client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        byte[] responseBytes = await ReadBoundedAsync(response, cancellationToken).ConfigureAwait(false);
        string responseBody = Encoding.UTF8.GetString(responseBytes);
        string responseHeaders = string.Join(Environment.NewLine, response.Headers.Select(header => $"{header.Key}: {string.Join(", ", header.Value)}")
            .Concat(response.Content.Headers.Select(header => $"{header.Key}: {string.Join(", ", header.Value)}")));
        return new((int)response.StatusCode, response.ReasonPhrase ?? string.Empty, responseHeaders, responseBody,
            _timeProvider.GetElapsedTime(start).TotalMilliseconds, requestUri.ToString());
    }

    /// <inheritdoc />
    public void Dispose() => _client.Dispose();

    private static async Task<byte[]> ReadBoundedAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        using Stream stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        using MemoryStream buffer = new();
        byte[] chunk = new byte[16 * 1024];
        while (true)
        {
            int read = await stream.ReadAsync(chunk, cancellationToken).ConfigureAwait(false);
            if (read == 0) break;
            if (buffer.Length + read > MaximumBodyBytes) throw new InvalidDataException("Response body exceeds the 1 MiB preview limit.");
            await buffer.WriteAsync(chunk.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
        }
        return buffer.ToArray();
    }
}

/// <summary>Actual HTTP response returned by an active simulation preview.</summary>
public sealed record StudioHttpRequestResult(int StatusCode, string ReasonPhrase, string Headers, string Body, double ElapsedMilliseconds, string RequestUri);
