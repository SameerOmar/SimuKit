// -----------------------------------------------------------------------
//  <copyright file="EscPosProtocolAdapter.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Collections.Immutable;
using System.Text.Json;
using SimuKit.Abstractions.Models;
using SimuKit.Abstractions.Plugins;

namespace SimuKit.Reference;

/// <summary>Recognizes and emits only the documented fixed-length ESC/POS command subset.</summary>
public sealed class EscPosProtocolAdapter : IProtocolAdapter
{
    private const string ProtocolId = "protocol.escpos";

    /// <inheritdoc />
    public ProtocolDecodeResult Decode(TransportEnvelope completeFrame, ProtocolContext context)
    {
        ArgumentNullException.ThrowIfNull(completeFrame);
        byte[] bytes = completeFrame.Payload.ToArray();
        string? command = bytes switch
        {
            [0x1B, 0x40] => "initialize",
            [0x0A] => "lineFeed",
            [0x1D, 0x56, 0] => "partialCut",
            [0x1D, 0x56, 1] => "fullCut",
            [0x1B, 0x64, var n] => "feedLines",
            _ => null
        };
        if (command is null) return new(ProtocolDecodeStatus.Invalid, null, "ESCPOS_COMMAND_UNSUPPORTED");
        object payload = command == "feedLines" ? (object)new { lines = bytes[2] } : new { value = (int?)null };
        ProtocolMessage message = new(ProtocolId, command, ImmutableArray.CreateRange(bytes), JsonSerializer.SerializeToElement(payload), ImmutableDictionary<string, string>.Empty, completeFrame.CorrelationId);
        return new(ProtocolDecodeStatus.Valid, message);
    }

    /// <inheritdoc />
    public TransportEnvelope Encode(ProtocolMessage message, ProtocolContext context)
    {
        ArgumentNullException.ThrowIfNull(message);
        byte[] bytes = message.Command switch
        {
            "initialize" => [0x1B, 0x40],
            "lineFeed" => [0x0A],
            "partialCut" => [0x1D, 0x56, 0],
            "fullCut" => [0x1D, 0x56, 1],
            "feedLines" => [0x1B, 0x64, RequiredByte(message.Payload, "lines")],
            _ => throw new ArgumentException("ESC/POS supports initialize, lineFeed, partialCut, fullCut, and feedLines in this subset.", nameof(message))
        };
        return new TransportEnvelope(ProtocolId, bytes, correlationId: message.CorrelationId, metadata: message.Metadata);
    }

    private static byte RequiredByte(JsonElement json, string name) => json.GetProperty(name).GetByte();
}
