// -----------------------------------------------------------------------
//  <copyright file="CcTalkProtocolAdapter.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Collections.Immutable;
using System.Text.Json;
using SimuKit.Abstractions.Models;
using SimuKit.Abstractions.Plugins;

namespace SimuKit.Reference;

/// <summary>Implements standard ccTalk packets with the 8-bit zero-sum checksum.</summary>
public sealed class CcTalkProtocolAdapter : IProtocolAdapter
{
    private const string ProtocolId = "protocol.cctalk";

    /// <inheritdoc />
    public ProtocolDecodeResult Decode(TransportEnvelope completeFrame, ProtocolContext context)
    {
        ArgumentNullException.ThrowIfNull(completeFrame);
        byte[] packet = completeFrame.Payload.ToArray();
        if (packet.Length < 5 || packet.Length != packet[1] + 5)
            return new(ProtocolDecodeStatus.Invalid, null, "CCTALK_LENGTH_INVALID");
        if (packet.Aggregate(0, (sum, value) => (sum + value) & 0xFF) != 0)
            return new(ProtocolDecodeStatus.Invalid, null, "CCTALK_CHECKSUM_INVALID");
        byte header = packet[3];
        string command = header switch { 0 => "ack", 254 => "simplePoll", _ => $"header.{header:D3}" };
        object payload = new { destinationAddress = packet[0], sourceAddress = packet[2], header, data = packet.AsSpan(4, packet[1]).ToArray() };
        ProtocolMessage message = new(ProtocolId, command, ImmutableArray.CreateRange(packet), JsonSerializer.SerializeToElement(payload), ImmutableDictionary<string, string>.Empty, completeFrame.CorrelationId);
        return new(ProtocolDecodeStatus.Valid, message);
    }

    /// <inheritdoc />
    public TransportEnvelope Encode(ProtocolMessage message, ProtocolContext context)
    {
        ArgumentNullException.ThrowIfNull(message);
        byte destination = message.Payload.GetProperty("destinationAddress").GetByte();
        byte source = message.Payload.TryGetProperty("sourceAddress", out JsonElement sourceElement) ? sourceElement.GetByte() : (byte)1;
        byte header = message.Command switch
        {
            "simplePoll" => 254,
            "ack" => 0,
            _ when message.Payload.TryGetProperty("header", out JsonElement headerElement) => headerElement.GetByte(),
            _ => throw new ArgumentException("ccTalk command must be simplePoll, ack, or include a numeric header.", nameof(message))
        };
        byte[] data = message.Payload.TryGetProperty("data", out JsonElement dataElement) ? dataElement.EnumerateArray().Select(item => item.GetByte()).ToArray() : [];
        if (data.Length > byte.MaxValue) throw new ArgumentOutOfRangeException(nameof(message), "ccTalk data is limited to 255 bytes.");
        byte[] packet = new byte[data.Length + 5];
        packet[0] = destination;
        packet[1] = (byte)data.Length;
        packet[2] = source;
        packet[3] = header;
        data.CopyTo(packet, 4);
        int sum = packet.Take(packet.Length - 1).Sum(value => value);
        packet[^1] = (byte)-sum;
        return new TransportEnvelope(ProtocolId, packet, correlationId: message.CorrelationId, metadata: message.Metadata);
    }
}
