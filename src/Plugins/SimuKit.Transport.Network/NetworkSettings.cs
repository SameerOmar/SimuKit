// -----------------------------------------------------------------------
//  <copyright file="NetworkSettings.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Collections.Immutable;
using System.Net;
using System.Text.Json;

namespace SimuKit.Transport.Network;

internal sealed record NetworkSettings(IPAddress Address, int Port, int QueueCapacity, int MaxConnections, int ReceiveBufferBytes, int MaximumDatagramBytes, int MaximumMessageBytes, string Path, ImmutableArray<string> AllowedOrigins)
{
    public static NetworkSettings Parse(JsonElement settings, params string[] transportProperties)
    {
        if (settings.ValueKind != JsonValueKind.Object) throw new ArgumentException("Network transport settings must be a JSON object.", nameof(settings));
        string host = settings.TryGetProperty("host", out JsonElement hostValue) ? hostValue.GetString() ?? string.Empty : "127.0.0.1";
        if (!IPAddress.TryParse(host, out IPAddress? address) || !IPAddress.IsLoopback(address)) throw new ArgumentException("Network transports must bind to an explicit loopback IP address.", nameof(settings));
        int port = GetInt(settings, "port", 0, 0, 65535);
        int queue = GetInt(settings, "queueCapacity", 256, 1, 8192);
        int maxConnections = GetInt(settings, transportProperties.Contains("maxPeers", StringComparer.Ordinal) ? "maxPeers" : "maxConnections", 128, 1, 8192);
        int receive = GetInt(settings, "receiveBufferBytes", 8192, 256, 65536);
        int datagram = GetInt(settings, "maxDatagramBytes", 65507, 1, 65507);
        int message = GetInt(settings, "maximumMessageBytes", 1048576, 1, 16777216);
        string path = settings.TryGetProperty("path", out JsonElement pathValue) ? pathValue.GetString() ?? string.Empty : "/ws";
        if (path.Length is < 1 or > 256 || path[0] != '/' || path.Contains('?') || path.Contains('#')) throw new ArgumentException("WebSocket path must be an absolute path without query or fragment.", nameof(settings));
        ImmutableArray<string> origins = ImmutableArray<string>.Empty;
        if (settings.TryGetProperty("allowedOrigins", out JsonElement originValues))
        {
            if (originValues.ValueKind != JsonValueKind.Array) throw new ArgumentException("allowedOrigins must be an array.", nameof(settings));
            origins = originValues.EnumerateArray().Select(item => item.GetString() ?? throw new ArgumentException("Origin entries must be strings.", nameof(settings))).ToImmutableArray();
            if (origins.Length > 64 || origins.Any(origin => !Uri.TryCreate(origin, UriKind.Absolute, out Uri? uri) ||
                uri.Scheme is not ("http" or "https") || uri.AbsolutePath != "/" || uri.Query.Length != 0 || uri.Fragment.Length != 0 || uri.UserInfo.Length != 0))
                throw new ArgumentException("allowedOrigins must contain at most 64 HTTP(S) origins.", nameof(settings));
        }

        return new NetworkSettings(address, port, queue, maxConnections, receive, datagram, message, path, origins);
    }

    private static int GetInt(JsonElement settings, string name, int fallback, int minimum, int maximum)
    {
        if (!settings.TryGetProperty(name, out JsonElement value)) return fallback;
        if (!value.TryGetInt32(out int result) || result < minimum || result > maximum) throw new ArgumentException($"{name} must be between {minimum} and {maximum}.", nameof(settings));
        return result;
    }
}
