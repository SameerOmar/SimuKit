// -----------------------------------------------------------------------
//  <copyright file="ReferencePlugins.cs" company="Excerya">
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

namespace SimuKit.Reference;

/// <summary>Registers portable binary/ASCII codecs and basic framing algorithms.</summary>
public sealed class ReferencePlugins : ISimulatorPlugin
{
    /// <inheritdoc />
    public PluginDescriptor Descriptor { get; } = new("simukit.plugins.reference", new Version(1, 0), new Version(2, 0));
    /// <inheritdoc />
    public void Register(IPluginRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);
        registry.Register<IFaultInjectionStrategy>("fault.delay", new FaultStrategyFactory(FaultStrategyKind.Delay), CreateExtensionDescriptor<IFaultInjectionStrategy>("fault.delay", "Delay response"));
        registry.Register<IFaultInjectionStrategy>("fault.drop", new FaultStrategyFactory(FaultStrategyKind.Drop), CreateExtensionDescriptor<IFaultInjectionStrategy>("fault.drop", "Drop response"));
        registry.Register<IFaultInjectionStrategy>("fault.timeout", new FaultStrategyFactory(FaultStrategyKind.Drop), CreateExtensionDescriptor<IFaultInjectionStrategy>("fault.timeout", "Timeout response"));
        registry.Register<IFaultInjectionStrategy>("fault.corrupt", new FaultStrategyFactory(FaultStrategyKind.Corrupt), CreateExtensionDescriptor<IFaultInjectionStrategy>("fault.corrupt", "Corrupt response"));
        registry.Register<IFaultInjectionStrategy>("fault.fragment", new FaultStrategyFactory(FaultStrategyKind.Fragment), CreateExtensionDescriptor<IFaultInjectionStrategy>("fault.fragment", "Fragment response"));
        registry.Register<IFaultInjectionStrategy>("fault.disconnect", new FaultStrategyFactory(FaultStrategyKind.Disconnect), CreateExtensionDescriptor<IFaultInjectionStrategy>("fault.disconnect", "Disconnect transport"));
        registry.Register<IProtocolAdapter>("protocol.binary", new ProtocolFactory(CodecKind.Binary), CreateExtensionDescriptor<IProtocolAdapter>("protocol.binary", "Binary codec"));
        registry.Register<IProtocolAdapter>("protocol.ascii", new ProtocolFactory(CodecKind.Ascii), CreateExtensionDescriptor<IProtocolAdapter>("protocol.ascii", "ASCII codec"));
        registry.Register<IProtocolAdapter>("protocol.packet", new PacketProtocolFactory(), CreateExtensionDescriptor<IProtocolAdapter>("protocol.packet", "Configurable packet codec", "protocol-packet-settings.schema.json"));
        registry.Register<IProtocolAdapter>("protocol.modbus-rtu", new ReferenceProtocolAdapterFactory(() => new ModbusRtuProtocolAdapter()), CreateExtensionDescriptor<IProtocolAdapter>("protocol.modbus-rtu", "Modbus RTU subset", "protocol-modbus-rtu-settings.schema.json"));
        registry.Register<IProtocolAdapter>("protocol.cctalk", new ReferenceProtocolAdapterFactory(() => new CcTalkProtocolAdapter()), CreateExtensionDescriptor<IProtocolAdapter>("protocol.cctalk", "ccTalk simple checksum subset", "protocol-cctalk-settings.schema.json"));
        registry.Register<IProtocolAdapter>("protocol.escpos", new ReferenceProtocolAdapterFactory(() => new EscPosProtocolAdapter()), CreateExtensionDescriptor<IProtocolAdapter>("protocol.escpos", "ESC/POS fixed command subset", "protocol-escpos-settings.schema.json"));
        registry.Register<IFramingAdapter>("framing.passthrough", new FramingFactory(FramingKind.PassThrough), CreateExtensionDescriptor<IFramingAdapter>("framing.passthrough", "Pass-through framing"));
        registry.Register<IFramingAdapter>("framing.fixed", new FramingFactory(FramingKind.Fixed), CreateExtensionDescriptor<IFramingAdapter>("framing.fixed", "Fixed-length framing", "framing-fixed-settings.schema.json"));
        registry.Register<IFramingAdapter>("framing.delimiter", new FramingFactory(FramingKind.Delimiter), CreateExtensionDescriptor<IFramingAdapter>("framing.delimiter", "Delimiter framing", "framing-delimiter-settings.schema.json"));
        registry.Register<IFramingAdapter>("framing.length-prefix", new AdvancedFramingFactory(AdvancedFramingKind.LengthPrefix), CreateExtensionDescriptor<IFramingAdapter>("framing.length-prefix", "Length-prefix framing", "framing-length-prefix-settings.schema.json"));
        registry.Register<IFramingAdapter>("framing.time-gap", new AdvancedFramingFactory(AdvancedFramingKind.TimeGap), CreateExtensionDescriptor<IFramingAdapter>("framing.time-gap", "Time-gap framing", "framing-time-gap-settings.schema.json"));
        registry.Register<IFramingAdapter>("framing.escaped-delimiter", new AdvancedFramingFactory(AdvancedFramingKind.EscapedDelimiter), CreateExtensionDescriptor<IFramingAdapter>("framing.escaped-delimiter", "Escaped delimiter framing", "framing-escaped-delimiter-settings.schema.json"));
        registry.Register<IFramingAdapter>("framing.composite", new CompositeFramingFactory(), CreateExtensionDescriptor<IFramingAdapter>("framing.composite", "Composite control and data framing", "framing-composite-settings.schema.json"));
    }

    private static ExtensionDescriptor CreateExtensionDescriptor<T>(string id, string name, string? schema = null) where T : class
    {
        return new(typeof(T), id, name, new Version(1, 0), schema is null ? null : new Uri($"urn:simukit:settings:{SchemaName(schema)}:v1"));
    }

    private static string SchemaName(string schema)
    {
        const string suffix = ".schema.json";
        string fileName = Path.GetFileName(schema);
        return fileName.EndsWith(suffix, StringComparison.Ordinal)
            ? fileName[..^suffix.Length]
            : Path.GetFileNameWithoutExtension(fileName);
    }
    internal enum CodecKind
    {
        Binary, Ascii
    }
    internal enum FramingKind
    {
        PassThrough, Fixed, Delimiter
    }
    internal enum AdvancedFramingKind
    {
        LengthPrefix, TimeGap, EscapedDelimiter
    }
    private sealed class ProtocolFactory(CodecKind kind) : IProtocolAdapterFactory
    {
        public IProtocolAdapter Create(ExtensionContext context, JsonElement settings)
        {
            return new ReferenceProtocolAdapter(kind);
        }
    }
    private sealed class FramingFactory(FramingKind kind) : IFramingAdapterFactory
    {
        public IFramingAdapter Create(ExtensionContext context, JsonElement settings)
        {
            return new ReferenceFramingAdapter(kind, settings.Clone());
        }
    }
    private sealed class AdvancedFramingFactory(AdvancedFramingKind kind) : IFramingAdapterFactory
    {
        public IFramingAdapter Create(ExtensionContext context, JsonElement settings)
        {
            return new AdvancedFramingAdapter(kind, settings.Clone());
        }
    }
    private sealed class CompositeFramingFactory : IFramingAdapterFactory
    {
        public IFramingAdapter Create(ExtensionContext context, JsonElement settings) => new CompositeFramingAdapter(settings.Clone(), context);
    }
    private sealed class PacketProtocolFactory : IProtocolAdapterFactory
    {
        public IProtocolAdapter Create(ExtensionContext context, JsonElement settings)
        {
            return new PacketProtocolAdapter(settings.Clone());
        }
    }

    internal enum FaultStrategyKind { Delay, Drop, Corrupt, Fragment, Disconnect }
    private sealed class FaultStrategyFactory(FaultStrategyKind kind) : IExtensionFactory<IFaultInjectionStrategy>
    {
        public IFaultInjectionStrategy Create(ExtensionContext context, JsonElement settings)
        {
            ReferenceFaultStrategy.Validate(kind, settings);
            return new ReferenceFaultStrategy(kind);
        }
    }
}

internal sealed class ReferenceFaultStrategy(ReferencePlugins.FaultStrategyKind kind) : IFaultInjectionStrategy
{
    internal static void Validate(ReferencePlugins.FaultStrategyKind kind, JsonElement settings)
    {
        switch (kind)
        {
            case ReferencePlugins.FaultStrategyKind.Delay: _ = ReadInt(settings, "durationMs", 0, 86_400_000, 0); break;
            case ReferencePlugins.FaultStrategyKind.Corrupt:
                _ = ReadInt(settings, "offset", 0, 1_048_576, 0);
                _ = ReadInt(settings, "xor", 0, 255, 1);
                break;
            case ReferencePlugins.FaultStrategyKind.Fragment: _ = ReadInt(settings, "fragmentBytes", 1, 1_048_576, 1); break;
        }
    }

    public FaultDecision Evaluate(FaultContext context, JsonElement settings)
    {
        if (kind == ReferencePlugins.FaultStrategyKind.Disconnect) return new(context.Outgoing, RequestDisconnect: true, OutcomeCode: "FAULT_DISCONNECT_REQUESTED");
        if (kind == ReferencePlugins.FaultStrategyKind.Drop) return new([], OutcomeCode: "FaultDropped");
        if (kind == ReferencePlugins.FaultStrategyKind.Delay)
        {
            int delay = ReadInt(settings, "durationMs", 0, 86_400_000, 0);
            return new(context.Outgoing, DelayMilliseconds: delay, OutcomeCode: "FaultDelayed");
        }
        if (kind == ReferencePlugins.FaultStrategyKind.Corrupt)
        {
            int offset = ReadInt(settings, "offset", 0, 1_048_576, 0);
            byte xor = (byte)ReadInt(settings, "xor", 0, 255, 1);
            ImmutableArray<TransportEnvelope> changed = context.Outgoing.Select(envelope =>
            {
                byte[] payload = envelope.Payload.ToArray();
                if (payload.Length > 0) payload[Math.Min(offset, payload.Length - 1)] ^= xor;
                return new TransportEnvelope(envelope.EndpointId, payload, envelope.ConnectionId, envelope.CorrelationId, envelope.Timestamp, envelope.Metadata);
            }).ToImmutableArray();
            return new(changed, OutcomeCode: "FaultCorrupted");
        }
        int fragmentBytes = ReadInt(settings, "fragmentBytes", 1, 1_048_576, 1);
        ImmutableArray<TransportEnvelope> fragments = context.Outgoing.SelectMany(envelope => Enumerable.Range(0, (envelope.Payload.Length + fragmentBytes - 1) / fragmentBytes)
            .Select(index => new TransportEnvelope(envelope.EndpointId, envelope.Payload.AsSpan(index * fragmentBytes, Math.Min(fragmentBytes, envelope.Payload.Length - index * fragmentBytes)), envelope.ConnectionId, envelope.CorrelationId, envelope.Timestamp, envelope.Metadata))).ToImmutableArray();
        return new(fragments, OutcomeCode: "FaultFragmented");
    }

    private static int ReadInt(JsonElement settings, string name, int minimum, int maximum, int fallback)
    {
        if (settings.ValueKind != JsonValueKind.Object || !settings.TryGetProperty(name, out JsonElement value)) return fallback;
        if (!value.TryGetInt32(out int result) || result < minimum || result > maximum) throw new ArgumentException($"Fault setting '{name}' must be in range {minimum}..{maximum}.");
        return result;
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}

internal sealed class ReferenceProtocolAdapter(ReferencePlugins.CodecKind kind) : IProtocolAdapter
{
    public ProtocolDecodeResult Decode(TransportEnvelope completeFrame, ProtocolContext context)
    {
        ArgumentNullException.ThrowIfNull(completeFrame);
        try
        {
            if (kind == ReferencePlugins.CodecKind.Binary)
            {
                byte[] bytes = completeFrame.Payload.ToArray();
                using JsonDocument payload = JsonDocument.Parse(JsonSerializer.Serialize(Convert.ToBase64String(bytes)));
                return new ProtocolDecodeResult(ProtocolDecodeStatus.Valid,
                    new ProtocolMessage("protocol.binary", Convert.ToHexString(bytes), completeFrame.Payload, payload.RootElement.Clone(), completeFrame.Metadata, completeFrame.CorrelationId));
            }

            string text = Encoding.GetEncoding(20127, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback).GetString(completeFrame.Payload.AsSpan());
            using JsonDocument asciiPayload = JsonDocument.Parse(JsonSerializer.Serialize(text));
            return new ProtocolDecodeResult(ProtocolDecodeStatus.Valid,
                new ProtocolMessage("protocol.ascii", text, completeFrame.Payload, asciiPayload.RootElement.Clone(), completeFrame.Metadata, completeFrame.CorrelationId));
        }
        catch (DecoderFallbackException) { return new ProtocolDecodeResult(ProtocolDecodeStatus.Invalid, null, "PROTOCOL_ASCII_INVALID"); }
    }

    public TransportEnvelope Encode(ProtocolMessage message, ProtocolContext context)
    {
        ArgumentNullException.ThrowIfNull(message);
        if (kind == ReferencePlugins.CodecKind.Binary)
        {
            byte[] binaryBytes = message.Payload.ValueKind == JsonValueKind.String
                ? Convert.FromBase64String(message.Payload.GetString()!)
                : message.RawFrame.ToArray();
            return new TransportEnvelope("protocol.binary", binaryBytes, correlationId: message.CorrelationId, metadata: message.Metadata);
        }

        string text = message.Payload.ValueKind == JsonValueKind.String ? message.Payload.GetString()! : message.Command;
        byte[] bytes = Encoding.GetEncoding(20127, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback).GetBytes(text);
        return new TransportEnvelope("protocol.ascii", bytes, correlationId: message.CorrelationId, metadata: message.Metadata);
    }
}

internal sealed class ReferenceFramingAdapter : IFramingAdapter
{
    private readonly ReferencePlugins.FramingKind kind;
    private readonly JsonElement settings;
    public ReferenceFramingAdapter(ReferencePlugins.FramingKind kind, JsonElement settings)
    {
        this.kind = kind;
        this.settings = settings.Clone();
        if (kind == ReferencePlugins.FramingKind.Fixed)
        {
            _ = RequiredPositiveSetting("frameLength", this.settings);
        }

        if (kind == ReferencePlugins.FramingKind.Delimiter)
        {
            byte[] start = ParseHexSetting("startBytes", this.settings);
            byte[] end = ParseHexSetting("endBytes", this.settings);
            int maximum = ReadPositiveSetting("maximumFrameSize", this.settings, 1024 * 1024);
            if (start.Length == 0 || end.Length == 0 || maximum < start.Length + end.Length)
            {
                throw new ArgumentException("Delimiter framing requires non-empty start/end byte sequences that fit maximumFrameSize.", nameof(settings));
            }
        }
    }

    public FrameDecodeResult TryReadFrame(ReadOnlySequence<byte> buffer, FramingContext context)
    {
        if (buffer.IsEmpty)
        {
            return Incomplete(0);
        }

        byte[] bytes = buffer.ToArray();
        if (kind == ReferencePlugins.FramingKind.PassThrough)
        {
            return Complete(bytes, bytes.Length);
        }

        if (kind == ReferencePlugins.FramingKind.Fixed)
        {
            int length = RequiredPositiveSetting("frameLength", settings);
            if (bytes.Length < length)
            {
                return Incomplete(bytes.Length);
            }

            return Complete(bytes.AsSpan(0, length).ToArray(), length);
        }

        byte[] start = ParseHexSetting("startBytes", settings);
        byte[] end = ParseHexSetting("endBytes", settings);
        int maximum = ReadPositiveSetting("maximumFrameSize", settings, 1024 * 1024);
        if (start.Length == 0 || end.Length == 0)
        {
            return Invalid(Math.Max(1, bytes.Length));
        }

        int startIndex = IndexOf(bytes, start, 0);
        if (startIndex < 0)
        {
            int keep = LongestSuffixPrefix(bytes, start);
            int discard = bytes.Length - keep;
            return discard == 0 ? Incomplete(bytes.Length) : Invalid(discard);
        }

        if (startIndex > 0)
        {
            return Invalid(startIndex);
        }

        int endIndex = IndexOf(bytes, end, start.Length);
        if (endIndex < 0)
        {
            return bytes.Length > maximum ? Invalid(1) : Incomplete(bytes.Length);
        }

        int frameLength = endIndex + end.Length;
        return frameLength > maximum ? Invalid(1) : Complete(bytes.AsSpan(0, frameLength).ToArray(), frameLength);
    }

    public ImmutableArray<byte> Frame(ReadOnlyMemory<byte> payload, FramingContext context)
    {
        if (kind == ReferencePlugins.FramingKind.PassThrough)
        {
            return ImmutableArray.CreateRange(payload.ToArray());
        }

        if (kind == ReferencePlugins.FramingKind.Fixed)
        {
            int expected = RequiredPositiveSetting("frameLength", settings);
            if (payload.Length != expected)
            {
                throw new ArgumentException($"Payload must be exactly {expected} bytes for fixed-length framing.", nameof(payload));
            }

            return ImmutableArray.CreateRange(payload.ToArray());
        }

        byte[] start = ParseHexSetting("startBytes", settings);
        byte[] end = ParseHexSetting("endBytes", settings);
        byte[] result = new byte[start.Length + payload.Length + end.Length];
        start.CopyTo(result, 0);
        payload.Span.CopyTo(result.AsSpan(start.Length));
        end.CopyTo(result, start.Length + payload.Length);
        if (result.Length > ReadPositiveSetting("maximumFrameSize", settings, 1024 * 1024))
        {
            throw new ArgumentException("Framed payload exceeds maximumFrameSize.", nameof(payload));
        }

        return ImmutableArray.CreateRange(result);
    }

    private static FrameDecodeResult Incomplete(int examined)
    {
        return new(FrameDecodeStatus.Incomplete, 0, examined, []);
    }

    private static FrameDecodeResult Invalid(int consumed)
    {
        return new(FrameDecodeStatus.Invalid, consumed, consumed, []);
    }

    private static FrameDecodeResult Complete(byte[] frame, int consumed)
    {
        return new(FrameDecodeStatus.Complete, consumed, consumed, ImmutableArray.CreateRange(frame));
    }

    private static int RequiredPositiveSetting(string name, JsonElement settings)
    {
        return ReadPositiveSetting(name, settings, null);
    }

    private static int ReadPositiveSetting(string name, JsonElement settings, int? fallback)
    {
        if (settings.ValueKind == JsonValueKind.Object && settings.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out int number) && number is > 0 and <= 64 * 1024 * 1024)
        {
            return number;
        }

        if (fallback is not null && (settings.ValueKind != JsonValueKind.Object || !settings.TryGetProperty(name, out _)))
        {
            return fallback.Value;
        }

        throw new ArgumentException($"Framing setting '{name}' must be a positive integer.");
    }
    private static byte[] ParseHexSetting(string name, JsonElement settings)
    {
        if (settings.ValueKind != JsonValueKind.Object || !settings.TryGetProperty(name, out JsonElement value) || value.ValueKind != JsonValueKind.String)
        {
            return [];
        }

        string text = value.GetString()!;
        string normalized = string.Concat(text.Where(c => !char.IsWhiteSpace(c)));
        return Convert.FromHexString(normalized);
    }
    private static int IndexOf(byte[] source, byte[] value, int start)
    {
        for (int i = start; i <= source.Length - value.Length; i++)
        {
            if (source.AsSpan(i, value.Length).SequenceEqual(value))
            {
                return i;
            }
        }

        return -1;
    }
    private static int LongestSuffixPrefix(byte[] source, byte[] prefix)
    {
        for (int length = Math.Min(source.Length, prefix.Length - 1); length > 0; length--)
        {
            if (source.AsSpan(source.Length - length).SequenceEqual(prefix.AsSpan(0, length)))
            {
                return length;
            }
        }

        return 0;
    }
}
