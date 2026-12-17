// -----------------------------------------------------------------------
//  <copyright file="P16ReferenceProtocolTests.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Collections.Immutable;
using System.Text.Json;
using SimuKit.Abstractions.Models;
using SimuKit.Abstractions.Plugins;
using SimuKit.Defaults;
using SimuKit.PluginHost;
using SimuKit.Reference;
using Xunit;

namespace SimuKit.ReferencePlugins.Tests;

/// <summary>Verifies P16 protocol vectors, malformed frames, registration, and independent plugin contracts.</summary>
public sealed class P16ReferenceProtocolTests
{
    /// <summary>Matches Modbus RTU read and write request vectors and validates response CRCs.</summary>
    [Fact]
    public void ModbusRtuMatchesPublishedFrameVectors()
    {
        ModbusRtuProtocolAdapter adapter = new();
        ProtocolContext context = Context();
        ProtocolMessage read = Message("protocol.modbus-rtu", "readHoldingRegisters", """{"unitId":1,"startAddress":0,"quantity":10}""");
        TransportEnvelope readFrame = adapter.Encode(read, context);
        Assert.Equal("01030000000AC5CD", Convert.ToHexString(readFrame.Payload.AsSpan()));
        ProtocolMessage write = Message("protocol.modbus-rtu", "writeSingleRegister", """{"unitId":1,"address":1,"value":3}""");
        Assert.Equal("010600010003980B", Convert.ToHexString(adapter.Encode(write, context).Payload.AsSpan()));
        Assert.Equal((ushort)0x4B37, ModbusRtuProtocolAdapter.Crc16("123456789"u8));
        Assert.Equal(ProtocolDecodeStatus.Valid, adapter.Decode(readFrame, context).Status);
        byte[] corrupt = readFrame.Payload.ToArray();
        corrupt[^1] ^= 0xFF;
        Assert.Equal("MODBUS_RTU_CRC_OR_LENGTH", adapter.Decode(new TransportEnvelope("test", corrupt), context).ErrorCode);
    }

    /// <summary>Matches ccTalk simple-poll and ACK vectors and rejects bad checksums.</summary>
    [Fact]
    public void CcTalkMatchesSimplePollAndAckVectors()
    {
        CcTalkProtocolAdapter adapter = new();
        ProtocolContext context = Context();
        ProtocolMessage poll = Message("protocol.cctalk", "simplePoll", """{"destinationAddress":2,"sourceAddress":1}""");
        TransportEnvelope request = adapter.Encode(poll, context);
        Assert.Equal("020001FEFF", Convert.ToHexString(request.Payload.AsSpan()));
        Assert.Equal("01000200FD", Convert.ToHexString(adapter.Encode(Message("protocol.cctalk", "ack", """{"destinationAddress":1,"sourceAddress":2}"""), context).Payload.AsSpan()));
        Assert.Equal("ack", adapter.Decode(new TransportEnvelope("test", new byte[] { 1, 0, 2, 0, 0xFD }), context).Message!.Command);
        Assert.Equal("CCTALK_CHECKSUM_INVALID", adapter.Decode(new TransportEnvelope("test", new byte[] { 2, 0, 1, 0xFE, 0 }), context).ErrorCode);
    }

    /// <summary>Supports only the documented ESC/POS fixed command vectors and rejects unknown commands.</summary>
    [Fact]
    public void EscPosSubsetMatchesCommandVectors()
    {
        EscPosProtocolAdapter adapter = new();
        ProtocolContext context = Context();
        Assert.Equal("1B40", Convert.ToHexString(adapter.Encode(Message("protocol.escpos", "initialize", "{}"), context).Payload.AsSpan()));
        Assert.Equal("1D5600", Convert.ToHexString(adapter.Encode(Message("protocol.escpos", "partialCut", "{}"), context).Payload.AsSpan()));
        Assert.Equal("1B6404", Convert.ToHexString(adapter.Encode(Message("protocol.escpos", "feedLines", """{"lines":4}"""), context).Payload.AsSpan()));
        Assert.Equal("partialCut", adapter.Decode(new TransportEnvelope("test", new byte[] { 0x1D, 0x56, 0 }), context).Message!.Command);
        Assert.Equal("ESCPOS_COMMAND_UNSUPPORTED", adapter.Decode(new TransportEnvelope("test", new byte[] { 0x1D, 0x56, 9 }), context).ErrorCode);
    }

    /// <summary>Registers reference identifiers and independently composes the sample plugin through public contracts.</summary>
    [Fact]
    public void P16PluginsRegisterThroughPublicContracts()
    {
        using DefaultPluginSet defaults = DefaultPluginSet.Create();
        Assert.Contains(defaults.Catalog.Describe<IProtocolAdapter>(), item => item.Id == "protocol.modbus-rtu");
        Assert.Contains(defaults.Catalog.Describe<IProtocolAdapter>(), item => item.Id == "protocol.cctalk");
        Assert.Contains(defaults.Catalog.Describe<IProtocolAdapter>(), item => item.Id == "protocol.escpos");

        using PluginCatalog catalog = new PluginCatalogBuilder(new PluginHostOptions(new Version(2, 0))).AddPlugin(new SimuKit.SamplePlugin.SamplePlugin()).Build();
        using JsonDocument settings = JsonDocument.Parse("{}");
        IProtocolAdapter adapter = catalog.Create<IProtocolAdapter>("protocol.example.length-prefixed-echo", settings.RootElement, new ExtensionContext(catalog, TimeProvider.System, _ => { }));
        ProtocolMessage message = Message("protocol.example.length-prefixed-echo", "echo", "\"AQID\"");
        TransportEnvelope encoded = adapter.Encode(message, new ProtocolContext("Simulator", settings.RootElement));
        Assert.Equal(new byte[] { 0, 3, 1, 2, 3 }, encoded.Payload.ToArray());
        Assert.Equal("AQID", adapter.Decode(encoded, new ProtocolContext("Simulator", settings.RootElement)).Message!.Payload.GetString());
    }

    private static ProtocolContext Context()
    {
        return new("test", JsonDocument.Parse("{}").RootElement.Clone());
    }

    private static ProtocolMessage Message(string protocolId, string command, string json)
    {
        using JsonDocument document = JsonDocument.Parse(json);
        return new ProtocolMessage(protocolId, command, ImmutableArray<byte>.Empty, document.RootElement.Clone(), ImmutableDictionary<string, string>.Empty);
    }
}
