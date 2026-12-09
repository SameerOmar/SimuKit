// -----------------------------------------------------------------------
//  <copyright file="HttpProtocolPlugin.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Collections.Immutable;
using System.Text.Json;
using SimuKit.Abstractions.Models;
using SimuKit.Abstractions.Plugins;

namespace SimuKit.Protocol.Http;

/// <summary>Registers JSON/HTTP envelope normalization.</summary>
public sealed class HttpProtocolPlugin : ISimulatorPlugin
{
    /// <inheritdoc />
    public PluginDescriptor Descriptor { get; } = new("simukit.plugins.protocol.http", new Version(1, 0), new Version(1, 0));

    /// <inheritdoc />
    public void Register(IPluginRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);
        registry.Register<IProtocolAdapter>("protocol.http", new Factory(), new ExtensionDescriptor(
            typeof(IProtocolAdapter), "protocol.http", "HTTP JSON protocol", new Version(1, 0),
            new Uri("urn:simukit:settings:protocol-http:v1"), ImmutableDictionary<string, string>.Empty.Add("http", "true"),
            ["any"]));
    }

    private sealed class Factory : IProtocolAdapterFactory
    {
        public IProtocolAdapter Create(ExtensionContext context, JsonElement settings)
        {
            if (settings.ValueKind != JsonValueKind.Object || settings.EnumerateObject().Any())
            {
                throw new ArgumentException("protocol.http has no configurable settings in P09.", nameof(settings));
            }

            return new HttpProtocolAdapter();
        }
    }
}

internal sealed class HttpProtocolAdapter : IProtocolAdapter
{
    public ProtocolDecodeResult Decode(TransportEnvelope completeFrame, ProtocolContext context)
    {
        ArgumentNullException.ThrowIfNull(completeFrame);
        try
        {
            ImmutableDictionary<string, string>.Builder metadata = completeFrame.Metadata.ToBuilder();
            string method = metadata.GetValueOrDefault("simukit.http.method", string.Empty);
            string path = metadata.GetValueOrDefault("simukit.http.path", "/");
            metadata["method"] = method;
            metadata["path"] = path;
            CopyMultiValueMetadata(metadata, "simukit.http.query", "simukit.http.query.");
            CopyMultiValueMetadata(metadata, "simukit.http.headers", "simukit.http.header.");
            JsonDocument payload;
            if (completeFrame.Payload.IsEmpty)
            {
                payload = JsonDocument.Parse("null");
            }
            else
            {
                try
                {
                    payload = JsonDocument.Parse(completeFrame.Payload.ToArray());
                }
                catch (JsonException) { payload = JsonDocument.Parse(JsonSerializer.Serialize(System.Text.Encoding.UTF8.GetString(completeFrame.Payload.AsSpan()))); }
            }

            using (payload)
            {
                string command = method.Length == 0 ? path : method + " " + path;
                return new ProtocolDecodeResult(ProtocolDecodeStatus.Valid, new ProtocolMessage(
                    "protocol.http", command, completeFrame.Payload, payload.RootElement.Clone(), metadata.ToImmutable(), completeFrame.CorrelationId));
            }
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException)
        {
            return new ProtocolDecodeResult(ProtocolDecodeStatus.Invalid, null, "HTTP_PROTOCOL_INVALID");
        }
    }

    private static void CopyMultiValueMetadata(ImmutableDictionary<string, string>.Builder metadata, string source, string destinationPrefix)
    {
        if (!metadata.TryGetValue(source, out string? json))
        {
            return;
        }

        using JsonDocument document = JsonDocument.Parse(json);
        foreach (JsonProperty pair in document.RootElement.EnumerateObject())
        {
            metadata[destinationPrefix + pair.Name] = pair.Value.GetRawText();
        }
    }

    public TransportEnvelope Encode(ProtocolMessage message, ProtocolContext context)
    {
        ArgumentNullException.ThrowIfNull(message);
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(message.Payload);
        ImmutableDictionary<string, string>.Builder metadata = message.Metadata.ToBuilder();
        if (!metadata.ContainsKey("simukit.response.contentType"))
        {
            metadata["simukit.response.contentType"] = "application/json; charset=utf-8";
        }

        return new TransportEnvelope("http", bytes, message.Metadata.GetValueOrDefault("simukit.http.connectionId"),
            message.CorrelationId, metadata: metadata.ToImmutable());
    }
}
