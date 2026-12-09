// -----------------------------------------------------------------------
//  <copyright file="SampleEchoAdapter.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Collections.Immutable;
using System.Text.Json;
using SimuKit.Abstractions.Models;
using SimuKit.Abstractions.Plugins;

namespace SimuKit.SamplePlugin;

/// <summary>Encodes and decodes a two-byte big-endian length prefix followed by opaque payload bytes.</summary>
public sealed class SampleEchoAdapter : IProtocolAdapter
{
    private const string ProtocolId = "protocol.example.length-prefixed-echo";
    private const int MaximumPayloadLength = 65_535;

    /// <inheritdoc />
    public ProtocolDecodeResult Decode(TransportEnvelope completeFrame, ProtocolContext context)
    {
        ArgumentNullException.ThrowIfNull(completeFrame);
        ReadOnlySpan<byte> bytes = completeFrame.Payload.AsSpan();
        if (bytes.Length < 2) return new(ProtocolDecodeStatus.Invalid, null, "EXAMPLE_FRAME_TOO_SHORT");
        int length = (bytes[0] << 8) | bytes[1];
        if (length > MaximumPayloadLength || bytes.Length != length + 2) return new(ProtocolDecodeStatus.Invalid, null, "EXAMPLE_LENGTH_INVALID");
        JsonElement payload = JsonSerializer.SerializeToElement(Convert.ToBase64String(bytes[2..]));
        ProtocolMessage message = new(ProtocolId, "echo", ImmutableArray.CreateRange(bytes.ToArray()), payload, completeFrame.Metadata, completeFrame.CorrelationId);
        return new(ProtocolDecodeStatus.Valid, message);
    }

    /// <inheritdoc />
    public TransportEnvelope Encode(ProtocolMessage message, ProtocolContext context)
    {
        ArgumentNullException.ThrowIfNull(message);
        byte[] body = message.Payload.ValueKind == JsonValueKind.String
            ? Convert.FromBase64String(message.Payload.GetString()!)
            : throw new ArgumentException("Sample echo payload must be base64 text.", nameof(message));
        if (body.Length > MaximumPayloadLength) throw new ArgumentOutOfRangeException(nameof(message));
        byte[] frame = new byte[body.Length + 2];
        frame[0] = (byte)(body.Length >> 8);
        frame[1] = (byte)body.Length;
        body.CopyTo(frame, 2);
        return new TransportEnvelope(ProtocolId, frame, correlationId: message.CorrelationId, metadata: message.Metadata);
    }
}
