// -----------------------------------------------------------------------
//  <copyright file="ReferenceAdapterTests.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Buffers;
using System.Collections.Immutable;
using System.Text;
using System.Text.Json;
using SimuKit.Abstractions.Models;
using SimuKit.Abstractions.Plugins;
using SimuKit.Defaults;
using SimuKit.PluginHost;
using SimuKit.Transport.InMemory;
using Xunit;

namespace SimuKit.ReferencePlugins.Tests;

/// <summary>Tests reference codec/framer behavior and in-memory transport bounds.</summary>
public sealed class ReferenceAdapterTests
{
    /// <summary>Verifies descriptor schema URIs align with the local schema IDs.</summary>
    [Fact]
    public void ExtensionSettingsSchemaIdsMatchShippedSchemaDocuments()
    {
        PluginCatalogBuilder builder = new PluginCatalogBuilder(new PluginHostOptions(new Version(2, 0)));
        builder.AddPlugin(new SimuKit.Reference.ReferencePlugins());
        using PluginCatalog catalog = builder.Build();
        IReadOnlyList<ExtensionDescriptor> descriptors = catalog.Describe<IFramingAdapter>();
        Assert.Equal(new Uri("urn:simukit:settings:framing-delimiter-settings:v1"), descriptors.Single(extension => extension.Id == "framing.delimiter").SettingsSchema);
        Assert.Equal(new Uri("urn:simukit:settings:framing-length-prefix-settings:v1"), descriptors.Single(extension => extension.Id == "framing.length-prefix").SettingsSchema);
        IReadOnlyList<ExtensionDescriptor> protocols = catalog.Describe<IProtocolAdapter>();
        Assert.Equal(new Uri("urn:simukit:settings:protocol-modbus-rtu-settings:v1"), protocols.Single(extension => extension.Id == "protocol.modbus-rtu").SettingsSchema);
        Assert.Equal(new Uri("urn:simukit:settings:protocol-cctalk-settings:v1"), protocols.Single(extension => extension.Id == "protocol.cctalk").SettingsSchema);
        Assert.Equal(new Uri("urn:simukit:settings:protocol-escpos-settings:v1"), protocols.Single(extension => extension.Id == "protocol.escpos").SettingsSchema);
    }

    /// <summary>Registers fault strategies through the public extension resolver and validates settings during creation.</summary>
    [Fact]
    public async Task FaultStrategiesAreRegisteredAndValidateBeforeEvaluation()
    {
        using DefaultPluginSet plugins = DefaultPluginSet.Create();
        IReadOnlyList<ExtensionDescriptor> descriptors = plugins.Catalog.Describe<IFaultInjectionStrategy>();
        Assert.Contains(descriptors, descriptor => descriptor.Id == "fault.delay");
        using JsonDocument valid = JsonDocument.Parse("{\"durationMs\":25}");
        IFaultInjectionStrategy delay = plugins.Catalog.Create<IFaultInjectionStrategy>("fault.delay", valid.RootElement, Context(plugins));
        TransportEnvelope envelope = new("fake", new byte[] { 0x41 });
        FaultDecision decision = delay.Evaluate(new FaultContext("Simulator", "fault-1", "rule", 1, null, [envelope]), valid.RootElement);
        Assert.Equal(25, decision.DelayMilliseconds);
        Assert.Equal("FaultDelayed", decision.OutcomeCode);
        await delay.DisposeAsync();

        using JsonDocument invalid = JsonDocument.Parse("{\"durationMs\":-1}");
        PluginHostException exception = Assert.Throws<PluginHostException>(() => plugins.Catalog.Create<IFaultInjectionStrategy>("fault.delay", invalid.RootElement, Context(plugins)));
        Assert.IsType<ArgumentException>(exception.InnerException);
    }
    /// <summary>The default static composition contains only the non-owned virtual-port provider.</summary>
    [Fact]
    public void DefaultCompositionRegistersExistingProviderWithoutExternalTools()
    {
        using DefaultPluginSet plugins = DefaultPluginSet.Create();
        IReadOnlyList<ExtensionDescriptor> providers = plugins.Catalog.Describe<IVirtualSerialPortProvider>();
        ExtensionDescriptor provider = Assert.Single(providers);
        Assert.Equal("virtualport.existing", provider.Id);
    }

    /// <summary>Frames and incrementally decodes split and coalesced delimiter messages.</summary>
    [Fact]
    public void DelimiterFramerHandlesSplitAndCoalescedFrames()
    {
        using DefaultPluginSet plugins = DefaultPluginSet.Create();
        using JsonDocument settings = JsonDocument.Parse("""{"startBytes":"02","endBytes":"03","maximumFrameSize":16}""");
        IFramingAdapter framing = plugins.Catalog.Create<IFramingAdapter>("framing.delimiter", settings.RootElement, Context(plugins));
        FrameDecodeResult split = framing.TryReadFrame(new ReadOnlySequence<byte>(new byte[] { 0x02, 0x11 }), new FramingContext("x", settings.RootElement));
        Assert.Equal(FrameDecodeStatus.Incomplete, split.Status);
        FrameDecodeResult combined = framing.TryReadFrame(new ReadOnlySequence<byte>(new byte[] { 0x02, 0x11, 0x03, 0x02, 0x22, 0x03 }), new FramingContext("x", settings.RootElement));
        Assert.Equal(FrameDecodeStatus.Complete, combined.Status);
        Assert.Equal(3, combined.Consumed);
        Assert.Equal(new byte[] { 0x02, 0x11, 0x03 }, combined.Frame.ToArray());
        FrameDecodeResult next = framing.TryReadFrame(new ReadOnlySequence<byte>(new byte[] { 0x02, 0x22, 0x03 }), new FramingContext("x", settings.RootElement));
        Assert.Equal(new byte[] { 0x02, 0x22, 0x03 }, next.Frame.ToArray());
    }

    /// <summary>Supports fixed-length and pass-through framing without data loss.</summary>
    [Fact]
    public void FixedAndPassThroughFramersRespectBoundaries()
    {
        using DefaultPluginSet plugins = DefaultPluginSet.Create();
        using JsonDocument fixedSettings = JsonDocument.Parse("""{"frameLength":2}""");
        using JsonDocument passSettings = JsonDocument.Parse("{}");
        IFramingAdapter fixedAdapter = plugins.Catalog.Create<IFramingAdapter>("framing.fixed", fixedSettings.RootElement, Context(plugins));
        IFramingAdapter passAdapter = plugins.Catalog.Create<IFramingAdapter>("framing.passthrough", passSettings.RootElement, Context(plugins));
        Assert.Equal(FrameDecodeStatus.Incomplete, fixedAdapter.TryReadFrame(new ReadOnlySequence<byte>(new byte[] { 1 }), new FramingContext("x", fixedSettings.RootElement)).Status);
        Assert.Equal(new byte[] { 1, 2 }, fixedAdapter.TryReadFrame(new ReadOnlySequence<byte>(new byte[] { 1, 2, 3 }), new FramingContext("x", fixedSettings.RootElement)).Frame.ToArray());
        Assert.Equal(new byte[] { 1, 2, 3 }, passAdapter.TryReadFrame(new ReadOnlySequence<byte>(new byte[] { 1, 2, 3 }), new FramingContext("x", passSettings.RootElement)).Frame.ToArray());
    }

    /// <summary>Binary preserves every octet and ASCII rejects bytes outside its declared encoding.</summary>
    [Fact]
    public void BinaryAndAsciiCodecsPreserveAndValidateBytes()
    {
        using DefaultPluginSet plugins = DefaultPluginSet.Create();
        using JsonDocument settings = JsonDocument.Parse("{}");
        ExtensionContext context = Context(plugins);
        IProtocolAdapter binary = plugins.Catalog.Create<IProtocolAdapter>("protocol.binary", settings.RootElement, context);
        byte[] bytes = new byte[] { 0, 0x7F, 0x80, 0xFF };
        ProtocolDecodeResult binaryResult = binary.Decode(new TransportEnvelope("memory://x", bytes), new ProtocolContext("x", settings.RootElement));
        Assert.Equal(ProtocolDecodeStatus.Valid, binaryResult.Status);
        Assert.Equal(bytes, binaryResult.Message!.RawFrame.ToArray());
        Assert.Equal(bytes, binary.Encode(binaryResult.Message, new ProtocolContext("x", settings.RootElement)).Payload.ToArray());
        IProtocolAdapter ascii = plugins.Catalog.Create<IProtocolAdapter>("protocol.ascii", settings.RootElement, context);
        Assert.Equal(ProtocolDecodeStatus.Valid, ascii.Decode(new TransportEnvelope("memory://x", Encoding.ASCII.GetBytes("HELLO")), new ProtocolContext("x", settings.RootElement)).Status);
        Assert.Equal("PROTOCOL_ASCII_INVALID", ascii.Decode(new TransportEnvelope("memory://x", new byte[] { 0xFF }), new ProtocolContext("x", settings.RootElement)).ErrorCode);
        ProtocolMessage textMessage = ascii.Decode(new TransportEnvelope("memory://x", Encoding.ASCII.GetBytes("HELLO")), new ProtocolContext("x", settings.RootElement)).Message!;
        Assert.Equal(Encoding.ASCII.GetBytes("HELLO"), ascii.Encode(textMessage, new ProtocolContext("x", settings.RootElement)).Payload.ToArray());
    }

    /// <summary>Frames big-endian length prefixes and rejects impossible declared lengths while making progress.</summary>
    [Fact]
    public void LengthPrefixFramerEncodesDecodesAndRejectsOversizeDeclarations()
    {
        using DefaultPluginSet plugins = DefaultPluginSet.Create();
        using JsonDocument settings = JsonDocument.Parse("""{"lengthFieldWidth":2,"byteOrder":"bigEndian","lengthIncludesPrefix":true,"maximumFrameSize":16}""");
        IFramingAdapter framing = plugins.Catalog.Create<IFramingAdapter>("framing.length-prefix", settings.RootElement, Context(plugins));
        ImmutableArray<byte> wire = framing.Frame(new byte[] { 0x12, 0x34 }, new FramingContext("x", settings.RootElement));
        Assert.Equal(new byte[] { 0, 4, 0x12, 0x34 }, wire.ToArray());
        FrameDecodeResult decoded = framing.TryReadFrame(new ReadOnlySequence<byte>(wire.ToArray()), new FramingContext("x", settings.RootElement));
        Assert.Equal(FrameDecodeStatus.Complete, decoded.Status);
        Assert.Equal(wire.ToArray(), decoded.Frame.ToArray());
        FrameDecodeResult invalid = framing.TryReadFrame(new ReadOnlySequence<byte>(new byte[] { 0, 17 }), new FramingContext("x", settings.RootElement));
        Assert.Equal(FrameDecodeStatus.Invalid, invalid.Status);
        Assert.True(invalid.Consumed > 0);
    }

    /// <summary>Exercises deterministic malformed byte sequences and checks every framing result remains within its input.</summary>
    [Fact]
    public void LengthPrefixFramerFuzzInputsNeverReturnOutOfRangePositions()
    {
        using DefaultPluginSet plugins = DefaultPluginSet.Create();
        using JsonDocument settings = JsonDocument.Parse("""{"lengthFieldWidth":1,"maximumFrameSize":32}""");
        IFramingAdapter framing = plugins.Catalog.Create<IFramingAdapter>("framing.length-prefix", settings.RootElement, Context(plugins));
        Random random = new Random(0x51A7);
        for (int iteration = 0; iteration < 1000; iteration++)
        {
            byte[] bytes = new byte[random.Next(0, 80)];
            random.NextBytes(bytes);
            FrameDecodeResult result = framing.TryReadFrame(new ReadOnlySequence<byte>(bytes), new FramingContext("fuzz", settings.RootElement));
            Assert.InRange(result.Consumed, 0, bytes.Length);
            Assert.InRange(result.Examined, 0, bytes.Length);
            if (result.Status == FrameDecodeStatus.Invalid)
            {
                Assert.True(result.Consumed > 0);
            }

            if (result.Status == FrameDecodeStatus.Complete)
            {
                Assert.True(result.Consumed > 0 && result.Frame.Length <= 32);
            }
        }
    }

    /// <summary>Uses receive timestamps to split stream chunks at an observed inter-chunk gap.</summary>
    [Fact]
    public void TimeGapFramerCompletesPriorBytesWhenNextChunkArrivesAfterGap()
    {
        using DefaultPluginSet plugins = DefaultPluginSet.Create();
        using JsonDocument settings = JsonDocument.Parse("""{"gapMilliseconds":10,"maximumFrameSize":16}""");
        IFramingAdapter framing = plugins.Catalog.Create<IFramingAdapter>("framing.time-gap", settings.RootElement, Context(plugins));
        DateTimeOffset firstTime = DateTimeOffset.Parse("2026-01-01T00:00:00Z");
        Assert.Equal(FrameDecodeStatus.Incomplete, framing.TryReadFrame(new ReadOnlySequence<byte>(new byte[] { 1, 2 }), new FramingContext("x", settings.RootElement, firstTime, 2)).Status);
        FrameDecodeResult result = framing.TryReadFrame(new ReadOnlySequence<byte>(new byte[] { 1, 2, 3 }), new FramingContext("x", settings.RootElement, firstTime.AddMilliseconds(10), 1));
        Assert.Equal(FrameDecodeStatus.Complete, result.Status);
        Assert.Equal(new byte[] { 1, 2 }, result.Frame.ToArray());
        Assert.Equal(2, result.Consumed);
    }

    /// <summary>Escapes reserved marker bytes and incrementally recognizes the escaped frame boundary.</summary>
    [Fact]
    public void EscapedDelimiterRoundTripsReservedBytesAndWaitsForEscapeContinuation()
    {
        using DefaultPluginSet plugins = DefaultPluginSet.Create();
        using JsonDocument settings = JsonDocument.Parse("""{"startByte":"02","endByte":"03","escapeByte":"10","escapeXor":32,"maximumFrameSize":16}""");
        IFramingAdapter framing = plugins.Catalog.Create<IFramingAdapter>("framing.escaped-delimiter", settings.RootElement, Context(plugins));
        ImmutableArray<byte> wire = framing.Frame(new byte[] { 0x02, 0x03, 0x10, 0x55 }, new FramingContext("x", settings.RootElement));
        Assert.Equal(new byte[] { 2, 0x10, 0x22, 0x10, 0x23, 0x10, 0x30, 0x55, 3 }, wire.ToArray());
        Assert.Equal(FrameDecodeStatus.Incomplete, framing.TryReadFrame(new ReadOnlySequence<byte>(wire.Take(wire.Length - 1).ToArray()), new FramingContext("x", settings.RootElement)).Status);
        FrameDecodeResult decoded = framing.TryReadFrame(new ReadOnlySequence<byte>(wire.ToArray()), new FramingContext("x", settings.RootElement));
        Assert.Equal(FrameDecodeStatus.Complete, decoded.Status);
        Assert.Equal(wire.ToArray(), decoded.Frame.ToArray());
    }

    /// <summary>Encodes constants and calculated payload lengths without requiring those fields in the message JSON.</summary>
    [Fact]
    public void PacketCodecEncodesConstantAndCalculatedLengthFields()
    {
        using DefaultPluginSet plugins = DefaultPluginSet.Create();
        using JsonDocument settings = JsonDocument.Parse("""
            {"fields":[
              {"name":"start","offset":0,"type":"uint8","source":"constant","constantValue":2},
              {"name":"command","offset":1,"type":"uint8"},
              {"name":"length","offset":2,"type":"uint8","source":"length","lengthOf":"payload"},
              {"name":"payload","offset":3,"type":"bytes","length":3},
              {"name":"end","offset":6,"type":"uint8","source":"constant","constantValue":3}
            ]}
            """);
        IProtocolAdapter protocol = plugins.Catalog.Create<IProtocolAdapter>("protocol.packet", settings.RootElement, Context(plugins));
        Assert.Contains(WireByteRole.ProtocolLength, Assert.IsAssignableFrom<IWireByteOwnership>(protocol).OwnedWireByteRoles);
        using JsonDocument payload = JsonDocument.Parse("""{"command":16,"payload":"AAEC"}""");
        ProtocolMessage message = new("protocol.packet", "packet", [], payload.RootElement.Clone(), ImmutableDictionary<string, string>.Empty);

        TransportEnvelope encoded = protocol.Encode(message, new ProtocolContext("x", settings.RootElement));

        Assert.Equal("02100300010203", Convert.ToHexString(encoded.Payload.AsSpan()));
        ProtocolDecodeResult decoded = protocol.Decode(encoded, new ProtocolContext("x", settings.RootElement));
        Assert.Equal(ProtocolDecodeStatus.Valid, decoded.Status);
        Assert.Equal(2, decoded.Message!.Payload.GetProperty("start").GetInt32());
        Assert.Equal(3, decoded.Message.Payload.GetProperty("length").GetInt32());
        Assert.Equal("AAEC", decoded.Message.Payload.GetProperty("payload").GetString());

        TransportEnvelope invalidStart = new("test", [0x01, 0x10, 0x03, 0xAA, 0x01, 0x02, 0x03]);
        Assert.Equal("PACKET_CONSTANT_INVALID", protocol.Decode(invalidStart, new ProtocolContext("x", settings.RootElement)).ErrorCode);
    }

    /// <summary>Allows one final fixed payload field to be omitted and distinguishes presence by packet length.</summary>
    [Fact]
    public void PacketCodecSupportsOptionalTrailingField()
    {
        using DefaultPluginSet plugins = DefaultPluginSet.Create();
        using JsonDocument settings = JsonDocument.Parse("""{"fields":[{"name":"command","offset":0,"type":"uint8"},{"name":"extension","offset":1,"type":"uint16","optional":true}]}""");
        IProtocolAdapter protocol = plugins.Catalog.Create<IProtocolAdapter>("protocol.packet", settings.RootElement, Context(plugins));
        using JsonDocument withoutExtension = JsonDocument.Parse("""{"command":7}""");
        ProtocolMessage shortMessage = new("protocol.packet", "packet", [], withoutExtension.RootElement.Clone(), ImmutableDictionary<string, string>.Empty);
        TransportEnvelope shortPacket = protocol.Encode(shortMessage, new ProtocolContext("x", settings.RootElement));
        Assert.Equal("07", Convert.ToHexString(shortPacket.Payload.AsSpan()));
        ProtocolDecodeResult shortDecoded = protocol.Decode(shortPacket, new ProtocolContext("x", settings.RootElement));
        Assert.Equal(ProtocolDecodeStatus.Valid, shortDecoded.Status);
        Assert.False(shortDecoded.Message!.Payload.TryGetProperty("extension", out _));

        using JsonDocument withExtension = JsonDocument.Parse("""{"command":7,"extension":4660}""");
        ProtocolMessage longMessage = shortMessage with { Payload = withExtension.RootElement.Clone() };
        TransportEnvelope longPacket = protocol.Encode(longMessage, new ProtocolContext("x", settings.RootElement));
        Assert.Equal("071234", Convert.ToHexString(longPacket.Payload.AsSpan()));
        Assert.Equal(4660, protocol.Decode(longPacket, new ProtocolContext("x", settings.RootElement)).Message!.Payload.GetProperty("extension").GetInt32());
        Assert.Equal("PACKET_LENGTH_INVALID", protocol.Decode(new TransportEnvelope("test", [7, 0x12]), new ProtocolContext("x", settings.RootElement)).ErrorCode);
    }

    /// <summary>Includes a trailing field only when an earlier payload discriminator matches.</summary>
    [Fact]
    public void PacketCodecSupportsConditionalTrailingField()
    {
        using DefaultPluginSet plugins = DefaultPluginSet.Create();
        using JsonDocument settings = JsonDocument.Parse("""{"fields":[{"name":"mode","offset":0,"type":"uint8"},{"name":"extension","offset":1,"type":"uint16","when":{"field":"mode","equals":1}}]}""");
        IProtocolAdapter protocol = plugins.Catalog.Create<IProtocolAdapter>("protocol.packet", settings.RootElement, Context(plugins));
        using JsonDocument extendedPayload = JsonDocument.Parse("""{"mode":1,"extension":4660}""");
        ProtocolMessage extendedMessage = new("protocol.packet", "packet", [], extendedPayload.RootElement.Clone(), ImmutableDictionary<string, string>.Empty);
        TransportEnvelope extended = protocol.Encode(extendedMessage, new ProtocolContext("x", settings.RootElement));
        Assert.Equal("011234", Convert.ToHexString(extended.Payload.AsSpan()));
        Assert.Equal(ProtocolDecodeStatus.Valid, protocol.Decode(extended, new ProtocolContext("x", settings.RootElement)).Status);

        using JsonDocument basicPayload = JsonDocument.Parse("""{"mode":2}""");
        ProtocolMessage basicMessage = extendedMessage with { Payload = basicPayload.RootElement.Clone() };
        TransportEnvelope basic = protocol.Encode(basicMessage, new ProtocolContext("x", settings.RootElement));
        Assert.Equal("02", Convert.ToHexString(basic.Payload.AsSpan()));
        Assert.Equal(ProtocolDecodeStatus.Valid, protocol.Decode(basic, new ProtocolContext("x", settings.RootElement)).Status);
        Assert.Equal("PACKET_LENGTH_INVALID", protocol.Decode(new TransportEnvelope("test", [2, 0, 0]), new ProtocolContext("x", settings.RootElement)).ErrorCode);
        using JsonDocument missingRequiredPayload = JsonDocument.Parse("""{"mode":1}""");
        Assert.Throws<ArgumentException>(() => protocol.Encode(extendedMessage with { Payload = missingRequiredPayload.RootElement.Clone() }, new ProtocolContext("x", settings.RootElement)));
    }

    /// <summary>Encodes and validates calculated byte counts when a conditional trailing field is present or omitted.</summary>
    [Fact]
    public void PacketCodecCalculatesLengthForConditionalTrailingField()
    {
        using DefaultPluginSet plugins = DefaultPluginSet.Create();
        using JsonDocument settings = JsonDocument.Parse("""{"fields":[{"name":"mode","offset":0,"type":"uint8"},{"name":"extensionLength","offset":1,"type":"uint8","source":"length","lengthOf":"extension"},{"name":"extension","offset":2,"type":"uint16","when":{"field":"mode","equals":1}}]}""");
        IProtocolAdapter protocol = plugins.Catalog.Create<IProtocolAdapter>("protocol.packet", settings.RootElement, Context(plugins));

        using JsonDocument extendedPayload = JsonDocument.Parse("""{"mode":1,"extension":4660}""");
        ProtocolMessage extendedMessage = new("protocol.packet", "packet", [], extendedPayload.RootElement.Clone(), ImmutableDictionary<string, string>.Empty);
        TransportEnvelope extended = protocol.Encode(extendedMessage, new ProtocolContext("x", settings.RootElement));
        Assert.Equal("01021234", Convert.ToHexString(extended.Payload.AsSpan()));
        ProtocolDecodeResult extendedDecoded = protocol.Decode(extended, new ProtocolContext("x", settings.RootElement));
        Assert.Equal(ProtocolDecodeStatus.Valid, extendedDecoded.Status);
        Assert.Equal(2, extendedDecoded.Message!.Payload.GetProperty("extensionLength").GetInt32());

        using JsonDocument basicPayload = JsonDocument.Parse("""{"mode":2}""");
        ProtocolMessage basicMessage = extendedMessage with { Payload = basicPayload.RootElement.Clone() };
        TransportEnvelope basic = protocol.Encode(basicMessage, new ProtocolContext("x", settings.RootElement));
        Assert.Equal("0200", Convert.ToHexString(basic.Payload.AsSpan()));
        ProtocolDecodeResult basicDecoded = protocol.Decode(basic, new ProtocolContext("x", settings.RootElement));
        Assert.Equal(ProtocolDecodeStatus.Valid, basicDecoded.Status);
        Assert.Equal(0, basicDecoded.Message!.Payload.GetProperty("extensionLength").GetInt32());
        Assert.Equal("PACKET_FIELD_INVALID", protocol.Decode(new TransportEnvelope("test", [2, 2]), new ProtocolContext("x", settings.RootElement)).ErrorCode);
    }

    /// <summary>Places an end-relative checksum after either encoded shape of an optional final field.</summary>
    [Fact]
    public void PacketCodecChecksumsOptionalTrailingFieldAtActualPacketEnd()
    {
        using DefaultPluginSet plugins = DefaultPluginSet.Create();
        using JsonDocument settings = JsonDocument.Parse("""{"packetLength":3,"fields":[{"name":"command","offset":0,"type":"uint8"},{"name":"extension","offset":1,"type":"uint8","optional":true}],"checksum":{"algorithm":"xor8","offset":0,"offsetMode":"endRelative"}}""");
        IProtocolAdapter protocol = plugins.Catalog.Create<IProtocolAdapter>("protocol.packet", settings.RootElement, Context(plugins));
        using JsonDocument shortPayload = JsonDocument.Parse("""{"command":7}""");
        ProtocolMessage shortMessage = new("protocol.packet", "packet", [], shortPayload.RootElement.Clone(), ImmutableDictionary<string, string>.Empty);
        TransportEnvelope shortPacket = protocol.Encode(shortMessage, new ProtocolContext("x", settings.RootElement));
        Assert.Equal("0707", Convert.ToHexString(shortPacket.Payload.AsSpan()));
        Assert.Equal(ProtocolDecodeStatus.Valid, protocol.Decode(shortPacket, new ProtocolContext("x", settings.RootElement)).Status);

        using JsonDocument longPayload = JsonDocument.Parse("""{"command":7,"extension":3}""");
        ProtocolMessage longMessage = shortMessage with { Payload = longPayload.RootElement.Clone() };
        TransportEnvelope longPacket = protocol.Encode(longMessage, new ProtocolContext("x", settings.RootElement));
        Assert.Equal("070304", Convert.ToHexString(longPacket.Payload.AsSpan()));
        Assert.Equal(ProtocolDecodeStatus.Valid, protocol.Decode(longPacket, new ProtocolContext("x", settings.RootElement)).Status);
        Assert.Equal("PACKET_CHECKSUM_INVALID", protocol.Decode(new TransportEnvelope("test", [7, 0]), new ProtocolContext("x", settings.RootElement)).ErrorCode);
    }

    /// <summary>Encodes and decodes a configurable packet against the published CRC-16/MODBUS check vector.</summary>
    [Fact]
    public void PacketCodecMatchesCrc16ModbusKnownVectorAndDetectsCorruption()
    {
        using DefaultPluginSet plugins = DefaultPluginSet.Create();
        using JsonDocument settings = JsonDocument.Parse("""
            {"fields":[{"name":"data","offset":0,"type":"ascii","length":9}],"checksum":{"algorithm":"crc16-modbus","offset":9,"byteOrder":"littleEndian"}}
            """);
        IProtocolAdapter protocol = plugins.Catalog.Create<IProtocolAdapter>("protocol.packet", settings.RootElement, Context(plugins));
        Assert.Contains(WireByteRole.Checksum, Assert.IsAssignableFrom<IWireByteOwnership>(protocol).OwnedWireByteRoles);
        using JsonDocument payload = JsonDocument.Parse("""{"data":"123456789"}""");
        ProtocolMessage message = new ProtocolMessage("protocol.packet", "packet", [], payload.RootElement.Clone(), ImmutableDictionary<string, string>.Empty);
        TransportEnvelope encoded = protocol.Encode(message, new ProtocolContext("x", settings.RootElement));
        Assert.Equal("313233343536373839374B", Convert.ToHexString(encoded.Payload.AsSpan()));
        ProtocolDecodeResult decoded = protocol.Decode(encoded, new ProtocolContext("x", settings.RootElement));
        Assert.Equal(ProtocolDecodeStatus.Valid, decoded.Status);
        Assert.Equal("123456789", decoded.Message!.Payload.GetProperty("data").GetString());
        TransportEnvelope corrupted = new TransportEnvelope("test", encoded.Payload.AsSpan().ToArray().Select((value, index) => index == 0 ? (byte)(value ^ 1) : value).ToArray());
        Assert.Equal("PACKET_CHECKSUM_INVALID", protocol.Decode(corrupted, new ProtocolContext("x", settings.RootElement)).ErrorCode);
    }

    /// <summary>Matches common additive, XOR and CRC-32 checksum vectors for the standard ASCII test string.</summary>
    [Theory]
    [InlineData("sum8", "DD")]
    [InlineData("xor8", "31")]
    [InlineData("crc32-iso", "2639F4CB")]
    public void PacketCodecMatchesAdditionalChecksumVectors(string algorithm, string expectedSuffix)
    {
        using DefaultPluginSet plugins = DefaultPluginSet.Create();
        using JsonDocument settings = JsonDocument.Parse($$"""{"fields":[{"name":"data","offset":0,"type":"ascii","length":9}],"checksum":{"algorithm":"{{algorithm}}","offset":9} }""");
        IProtocolAdapter protocol = plugins.Catalog.Create<IProtocolAdapter>("protocol.packet", settings.RootElement, Context(plugins));
        using JsonDocument payload = JsonDocument.Parse("""{"data":"123456789"}""");
        ProtocolMessage message = new ProtocolMessage("protocol.packet", "packet", [], payload.RootElement.Clone(), ImmutableDictionary<string, string>.Empty);
        ImmutableArray<byte> bytes = protocol.Encode(message, new ProtocolContext("x", settings.RootElement)).Payload;
        Assert.EndsWith(expectedSuffix, Convert.ToHexString(bytes.AsSpan()), StringComparison.Ordinal);
    }

    /// <summary>Supports explicit CRC parameters and coverage while reproducing CRC-16/MODBUS.</summary>
    [Fact]
    public void PacketCodecAcceptsConfigurableCrcParametersAndCoverage()
    {
        using DefaultPluginSet plugins = DefaultPluginSet.Create();
        using JsonDocument settings = JsonDocument.Parse("""
            {"fields":[{"name":"data","offset":0,"type":"ascii","length":9}],"checksum":{"algorithm":"crc","offset":9,"width":16,"polynomial":40961,"initialValue":65535,"reflectInput":true,"reflectOutput":true,"xorOut":0,"coverageStart":0,"coverageLength":9}}
            """);
        IProtocolAdapter protocol = plugins.Catalog.Create<IProtocolAdapter>("protocol.packet", settings.RootElement, Context(plugins));
        using JsonDocument payload = JsonDocument.Parse("""{"data":"123456789"}""");
        ProtocolMessage message = new ProtocolMessage("protocol.packet", "packet", [], payload.RootElement.Clone(), ImmutableDictionary<string, string>.Empty);
        Assert.Equal("313233343536373839374B", Convert.ToHexString(protocol.Encode(message, new ProtocolContext("x", settings.RootElement)).Payload.AsSpan()));
    }

    /// <summary>Resolves sequential, field-relative, and packet-end-relative offsets without changing absolute layouts.</summary>
    [Fact]
    public void PacketCodecResolvesDeclarativeOffsets()
    {
        using DefaultPluginSet plugins = DefaultPluginSet.Create();
        using JsonDocument settings = JsonDocument.Parse("""
            {"packetLength":6,"fields":[
              {"name":"marker","offset":0,"type":"uint8","source":"constant","constantValue":170},
              {"name":"command","offsetMode":"sequential","type":"uint8"},
              {"name":"argument","offsetMode":"relative","relativeTo":"command","offset":1,"type":"uint8"},
              {"name":"tail","offsetMode":"endRelative","offset":0,"type":"uint16","byteOrder":"bigEndian"}
            ]}
            """);
        IProtocolAdapter protocol = plugins.Catalog.Create<IProtocolAdapter>("protocol.packet", settings.RootElement, Context(plugins));
        using JsonDocument payload = JsonDocument.Parse("""{"command":16,"argument":32,"tail":4660}""");
        ProtocolMessage message = new("protocol.packet", "packet", [], payload.RootElement.Clone(), ImmutableDictionary<string, string>.Empty);

        ImmutableArray<byte> encoded = protocol.Encode(message, new ProtocolContext("x", settings.RootElement)).Payload;

        Assert.Equal("AA1000201234", Convert.ToHexString(encoded.AsSpan()));
        Assert.Equal(ProtocolDecodeStatus.Valid, protocol.Decode(new TransportEnvelope("test", encoded.AsSpan().ToArray()), new ProtocolContext("x", settings.RootElement)).Status);
    }

    /// <summary>Uses payload byte count for a runtime-sized field and places checksum bytes at the packet end.</summary>
    [Fact]
    public void PacketCodecEncodesPayloadSizedFieldsAndEndRelativeChecksum()
    {
        using DefaultPluginSet plugins = DefaultPluginSet.Create();
        using JsonDocument settings = JsonDocument.Parse("""
            {"packetLength":10,"fields":[
              {"name":"length","offset":0,"type":"uint8","source":"length","lengthOf":"payload"},
              {"name":"payload","offset":1,"type":"bytes","length":8,"lengthMode":"payload"}
            ],"checksum":{"algorithm":"xor8","offset":0,"offsetMode":"endRelative"}}
            """);
        IProtocolAdapter protocol = plugins.Catalog.Create<IProtocolAdapter>("protocol.packet", settings.RootElement, Context(plugins));
        using JsonDocument payload = JsonDocument.Parse("""{"payload":"AAEC"}""");
        ProtocolMessage message = new("protocol.packet", "packet", [], payload.RootElement.Clone(), ImmutableDictionary<string, string>.Empty);

        ImmutableArray<byte> encoded = protocol.Encode(message, new ProtocolContext("x", settings.RootElement)).Payload;

        Assert.Equal("0300010200", Convert.ToHexString(encoded.AsSpan()));
        ProtocolDecodeResult decoded = protocol.Decode(new TransportEnvelope("test", encoded.AsSpan().ToArray()), new ProtocolContext("x", settings.RootElement));
        Assert.Equal(ProtocolDecodeStatus.Valid, decoded.Status);
        Assert.Equal(3, decoded.Message!.Payload.GetProperty("length").GetInt32());
        Assert.Equal("AAEC", decoded.Message.Payload.GetProperty("payload").GetString());
        using JsonDocument oversizedPayload = JsonDocument.Parse("""{"payload":"AAECAwQFBgcI"}""");
        ProtocolMessage oversizedMessage = new("protocol.packet", "packet", [], oversizedPayload.RootElement.Clone(), ImmutableDictionary<string, string>.Empty);
        Assert.Throws<ArgumentException>(() => protocol.Encode(oversizedMessage, new ProtocolContext("x", settings.RootElement)));
        Assert.Equal(ProtocolDecodeStatus.Invalid, protocol.Decode(new TransportEnvelope("test", new byte[11]), new ProtocolContext("x", settings.RootElement)).Status);
    }

    /// <summary>Selects named request/response layouts by command discriminator and preserves the selected layout in decode output.</summary>
    [Fact]
    public void PacketCodecSelectsNamedLayoutsByDiscriminator()
    {
        using DefaultPluginSet plugins = DefaultPluginSet.Create();
        using JsonDocument settings = JsonDocument.Parse("""
            {"layouts":[
              {"name":"read-request","direction":"request","discriminator":{"field":"command","value":16},"fields":[
                {"name":"command","offset":0,"type":"uint8"},{"name":"address","offsetMode":"sequential","type":"uint8"}]},
              {"name":"read-response","direction":"response","discriminator":{"field":"command","value":144},"fields":[
                {"name":"command","offset":0,"type":"uint8"},{"name":"value","offsetMode":"sequential","type":"uint16","byteOrder":"bigEndian"}]}
            ]}
            """);
        IProtocolAdapter protocol = plugins.Catalog.Create<IProtocolAdapter>("protocol.packet", settings.RootElement, Context(plugins));
        using JsonDocument requestPayload = JsonDocument.Parse("""{"command":16,"address":7}""");
        ProtocolMessage request = new("protocol.packet", "packet", [], requestPayload.RootElement.Clone(),
            ImmutableDictionary<string, string>.Empty.Add("direction", "request"));

        TransportEnvelope encodedRequest = protocol.Encode(request, new ProtocolContext("x", settings.RootElement));
        ProtocolDecodeResult decodedRequest = protocol.Decode(encodedRequest, new ProtocolContext("x", settings.RootElement));

        Assert.Equal("1007", Convert.ToHexString(encodedRequest.Payload.AsSpan()));
        Assert.Equal(ProtocolDecodeStatus.Valid, decodedRequest.Status);
        Assert.Equal("read-request", decodedRequest.Message!.Payload.GetProperty("$layout").GetString());
        using JsonDocument responsePayload = JsonDocument.Parse("""{"command":144,"value":4660}""");
        ProtocolMessage response = new("protocol.packet", "packet", [], responsePayload.RootElement.Clone(),
            ImmutableDictionary<string, string>.Empty.Add("direction", "response"));
        TransportEnvelope encodedResponse = protocol.Encode(response, new ProtocolContext("x", settings.RootElement));
        Assert.Equal("901234", Convert.ToHexString(encodedResponse.Payload.AsSpan()));
        Assert.Throws<ArgumentException>(() => protocol.Encode(response with { Metadata = ImmutableDictionary<string, string>.Empty.Add("direction", "request") }, new ProtocolContext("x", settings.RootElement)));
    }

    /// <summary>Combines standalone control bytes and marker-wrapped length-prefixed data with incremental recovery.</summary>
    [Fact]
    public void CompositeFramingReadsControlsPartialFramesAndCoalescedData()
    {
        using DefaultPluginSet plugins = DefaultPluginSet.Create();
        using JsonDocument settings = JsonDocument.Parse("""
            {"maximumFrameSize":32,"outboundFrame":"data","frames":[
              {"name":"ack","type":"control","bytes":"06","priority":10},
              {"name":"data","type":"frame","adapter":"framing.length-prefix","settings":{"lengthFieldWidth":1,"maximumFrameSize":30},"startMarker":"F2","endMarker":"03","maximumFrameSize":32}
            ]}
            """);
        IFramingAdapter framing = plugins.Catalog.Create<IFramingAdapter>("framing.composite", settings.RootElement, Context(plugins));

        ImmutableArray<byte> outbound = framing.Frame(new byte[] { 0xAA, 0xBB }, new FramingContext("x", settings.RootElement));
        Assert.Equal("F202AABB03", Convert.ToHexString(outbound.AsSpan()));
        FrameDecodeResult control = framing.TryReadFrame(new ReadOnlySequence<byte>(new byte[] { 0x06, 0xF2, 0x02, 0xAA, 0xBB, 0x03 }), new FramingContext("x", settings.RootElement));
        Assert.Equal(FrameDecodeStatus.Complete, control.Status);
        Assert.Equal("06", Convert.ToHexString(control.Frame.AsSpan()));
        Assert.Equal(1, control.Consumed);

        byte[] dataAndNext = [0xF2, 0x02, 0xAA, 0xBB, 0x03, 0xF2, 0x01, 0x44, 0x03];
        FrameDecodeResult first = framing.TryReadFrame(new ReadOnlySequence<byte>(dataAndNext), new FramingContext("x", settings.RootElement));
        Assert.Equal(FrameDecodeStatus.Complete, first.Status);
        Assert.Equal("F202AABB03", Convert.ToHexString(first.Frame.AsSpan()));
        FrameDecodeResult second = framing.TryReadFrame(new ReadOnlySequence<byte>(dataAndNext.AsMemory(first.Consumed)), new FramingContext("x", settings.RootElement));
        Assert.Equal(FrameDecodeStatus.Complete, second.Status);
        Assert.Equal("F2014403", Convert.ToHexString(second.Frame.AsSpan()));

        FrameDecodeResult partial = framing.TryReadFrame(new ReadOnlySequence<byte>(new byte[] { 0xF2, 0x02, 0xAA }), new FramingContext("x", settings.RootElement));
        Assert.Equal(FrameDecodeStatus.Incomplete, partial.Status);
        FrameDecodeResult invalidTrailer = framing.TryReadFrame(new ReadOnlySequence<byte>(new byte[] { 0xF2, 0x01, 0x44, 0x00 }), new FramingContext("x", settings.RootElement));
        Assert.Equal(FrameDecodeStatus.Invalid, invalidTrailer.Status);
        Assert.Equal(1, invalidTrailer.Consumed);
        FrameDecodeResult oversized = framing.TryReadFrame(new ReadOnlySequence<byte>(new byte[33]), new FramingContext("x", settings.RootElement));
        Assert.Equal(FrameDecodeStatus.Invalid, oversized.Status);
        Assert.Equal(1, oversized.Consumed);
    }

    /// <summary>Rejects overlapping, duplicate, and out-of-range packet layouts before encode/decode.</summary>
    [Theory]
    [InlineData("{\"fields\":[{\"name\":\"a\",\"offset\":0,\"type\":\"uint16\"},{\"name\":\"b\",\"offset\":1,\"type\":\"uint8\"}]}")]
    [InlineData("{\"fields\":[{\"name\":\"a\",\"offset\":0,\"type\":\"uint8\"},{\"name\":\"a\",\"offset\":1,\"type\":\"uint8\"}]}")]
    [InlineData("{\"fields\":[{\"name\":\"a\",\"offset\":1048576,\"type\":\"uint8\"}]}")]
    [InlineData("{\"fields\":[{\"name\":\"marker\",\"offset\":0,\"type\":\"uint8\",\"source\":\"constant\"}]}")]
    [InlineData("{\"fields\":[{\"name\":\"length\",\"offset\":0,\"type\":\"uint8\",\"source\":\"length\",\"lengthOf\":\"missing\"}]}")]
    public void PacketCodecRejectsInvalidLayouts(string configuration)
    {
        using DefaultPluginSet plugins = DefaultPluginSet.Create();
        using JsonDocument settings = JsonDocument.Parse(configuration);
        PluginHostException exception = Assert.Throws<PluginHostException>(() => plugins.Catalog.Create<IProtocolAdapter>("protocol.packet", settings.RootElement, Context(plugins)));
        Assert.IsType<ArgumentException>(exception.InnerException);
    }

    /// <summary>Rejects a second client and payloads that exceed configured bounds.</summary>
    [Fact]
    public async Task InMemoryEndpointIsSingleClientAndPayloadBounded()
    {
        using DefaultPluginSet plugins = DefaultPluginSet.Create();
        using JsonDocument settings = JsonDocument.Parse("""{"queueCapacity":1,"maximumPayloadBytes":2}""");
        ITransportAdapter transport = plugins.Catalog.Create<ITransportAdapter>("transport.memory", settings.RootElement, Context(plugins));
        SimulationEndpoint endpoint = await transport.StartAsync(new TransportStartContext("x", default), default);
        await using InMemoryTransportClient client = plugins.InMemory.Connect(endpoint);
        Assert.Throws<InvalidOperationException>(() => plugins.InMemory.Connect(endpoint));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => client.SendAsync(new byte[] { 1, 2, 3 }).AsTask());
        await client.SendAsync(new byte[] { 1 });
        using CancellationTokenSource cancellation = new CancellationTokenSource();
        Task blocked = client.SendAsync(new byte[] { 2 }, cancellationToken: cancellation.Token).AsTask();
        Assert.False(blocked.IsCompleted);
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => blocked);
        await using IAsyncEnumerator<TransportEnvelope> receive = transport.ReceiveAsync(default).GetAsyncEnumerator();
        Assert.True(await receive.MoveNextAsync());
        Assert.Equal(new byte[] { 1 }, receive.Current.Payload.ToArray());
        await transport.StopAsync(default);
        await transport.DisposeAsync();
    }

    private static ExtensionContext Context(DefaultPluginSet plugins)
    {
        return new(plugins.Catalog, TimeProvider.System, _ => { });
    }
}
