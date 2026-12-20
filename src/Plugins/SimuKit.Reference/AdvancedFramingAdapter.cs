// -----------------------------------------------------------------------
//  <copyright file="AdvancedFramingAdapter.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Buffers;
using System.Collections.Immutable;
using System.Text.Json;
using SimuKit.Abstractions.Plugins;

namespace SimuKit.Reference;

internal sealed class AdvancedFramingAdapter : IFramingAdapter, IWireByteOwnership
{
    private const int AbsoluteMaximumFrameSize = 64 * 1024 * 1024;
    private readonly ReferencePlugins.AdvancedFramingKind _kind;
    private readonly JsonElement _settings;
    private readonly int _maximum;
    private readonly int _gapMilliseconds;
    private DateTimeOffset? _lastTimestamp;

    public IReadOnlySet<WireByteRole> OwnedWireByteRoles => _kind switch
    {
        ReferencePlugins.AdvancedFramingKind.LengthPrefix => ImmutableHashSet.Create(WireByteRole.FrameLength),
        ReferencePlugins.AdvancedFramingKind.EscapedDelimiter => ImmutableHashSet.Create(WireByteRole.StartMarker, WireByteRole.EndMarker),
        _ => ImmutableHashSet<WireByteRole>.Empty
    };

    public AdvancedFramingAdapter(ReferencePlugins.AdvancedFramingKind kind, JsonElement settings)
    {
        _kind = kind;
        _settings = settings.Clone();
        _maximum = Positive("maximumFrameSize", 1024 * 1024);
        if (_maximum > AbsoluteMaximumFrameSize)
        {
            throw new ArgumentException("maximumFrameSize exceeds the 64 MiB safety limit.", nameof(settings));
        }

        if (kind == ReferencePlugins.AdvancedFramingKind.LengthPrefix)
        {
            int width = RequiredPositive("lengthFieldWidth");
            if (width is not (1 or 2 or 4))
            {
                throw new ArgumentException("lengthFieldWidth must be 1, 2, or 4.", nameof(settings));
            }

            int offset = ReadNonNegative("lengthFieldOffset", 0);
            if (offset + width > _maximum)
            {
                throw new ArgumentException("Length field is outside maximumFrameSize.", nameof(settings));
            }
        }
        else if (kind == ReferencePlugins.AdvancedFramingKind.TimeGap)
        {
            _gapMilliseconds = RequiredPositive("gapMilliseconds");
            if (_gapMilliseconds > 60_000)
            {
                throw new ArgumentException("gapMilliseconds cannot exceed 60000.", nameof(settings));
            }
        }
        else
        {
            _ = ParseByte("startByte");
            _ = ParseByte("endByte");
            _ = ParseByte("escapeByte");
            _ = ReadByte("escapeXor", 0x20);
            if (new[] { ParseByte("startByte"), ParseByte("endByte"), ParseByte("escapeByte") }.Distinct().Count() != 3)
            {
                throw new ArgumentException("Start, end, and escape bytes must differ.", nameof(settings));
            }
        }
    }

    public FrameDecodeResult TryReadFrame(ReadOnlySequence<byte> buffer, FramingContext context)
    {
        if (buffer.Length > _maximum)
        {
            return Invalid(1);
        }

        if (_kind == ReferencePlugins.AdvancedFramingKind.TimeGap)
        {
            return ReadTimeGap(buffer, context);
        }

        byte[] bytes = buffer.ToArray();
        return _kind == ReferencePlugins.AdvancedFramingKind.LengthPrefix ? ReadLengthPrefixed(bytes) : ReadEscapedDelimited(bytes);
    }

    public TimeSpan? GetIdleFrameTimeout(FramingContext context)
    {
        return _kind == ReferencePlugins.AdvancedFramingKind.TimeGap ? TimeSpan.FromMilliseconds(_gapMilliseconds) : null;
    }

    public ImmutableArray<byte> Frame(ReadOnlyMemory<byte> payload, FramingContext context)
    {
        if (payload.Length > _maximum)
        {
            throw new ArgumentOutOfRangeException(nameof(payload), "Payload exceeds maximumFrameSize.");
        }

        if (_kind == ReferencePlugins.AdvancedFramingKind.TimeGap)
        {
            return ImmutableArray.CreateRange(payload.ToArray());
        }

        if (_kind == ReferencePlugins.AdvancedFramingKind.LengthPrefix)
        {
            int width = RequiredPositive("lengthFieldWidth");
            int offset = ReadNonNegative("lengthFieldOffset", 0);
            bool includesPrefix = ReadBoolean("lengthIncludesPrefix", false);
            int length = checked(payload.Length + (includesPrefix ? width : 0));
            uint maxValue = width == 4 ? uint.MaxValue : (1u << (width * 8)) - 1;
            if ((uint)length > maxValue)
            {
                throw new ArgumentOutOfRangeException(nameof(payload), "Length does not fit the configured prefix.");
            }

            byte[] result = new byte[checked(offset + width + payload.Length)];
            WriteLength(result.AsSpan(offset, width), (uint)length, ReadByteOrder());
            payload.Span.CopyTo(result.AsSpan(offset + width));
            if (result.Length > _maximum)
            {
                throw new ArgumentOutOfRangeException(nameof(payload), "Framed payload exceeds maximumFrameSize.");
            }

            return ImmutableArray.CreateRange(result);
        }

        byte start = ParseByte("startByte");
        byte end = ParseByte("endByte");
        byte escape = ParseByte("escapeByte");
        byte xor = ReadByte("escapeXor", 0x20);
        List<byte> resultBytes = new List<byte>(payload.Length + 2) { start };
        foreach (byte value in payload.Span)
        {
            if (value == escape || value == start || value == end)
            {
                resultBytes.Add(escape);
                resultBytes.Add((byte)(value ^ xor));
            }
            else
            {
                resultBytes.Add(value);
            }
        }

        resultBytes.Add(end);
        if (resultBytes.Count > _maximum)
        {
            throw new ArgumentOutOfRangeException(nameof(payload), "Escaped frame exceeds maximumFrameSize.");
        }

        return ImmutableArray.CreateRange(resultBytes);
    }

    private FrameDecodeResult ReadLengthPrefixed(byte[] bytes)
    {
        int width = RequiredPositive("lengthFieldWidth");
        int offset = ReadNonNegative("lengthFieldOffset", 0);
        if (bytes.Length < offset + width)
        {
            return Incomplete(bytes.Length);
        }

        uint declared = ReadLength(bytes.AsSpan(offset, width), ReadByteOrder());
        bool includes = ReadBoolean("lengthIncludesPrefix", false);
        if (includes && declared < width)
        {
            return Invalid(offset + width);
        }

        long contentLength = includes ? declared - width : declared;
        long total = checked((long)offset + width + contentLength);
        if (total > _maximum || total < offset + width)
        {
            return Invalid(offset + width);
        }

        int boundedTotal = (int)total;
        return bytes.Length < boundedTotal ? Incomplete(bytes.Length) : Complete(new ReadOnlySpan<byte>(bytes, 0, boundedTotal).ToArray(), boundedTotal);
    }

    private FrameDecodeResult ReadEscapedDelimited(byte[] bytes)
    {
        if (bytes.Length == 0)
        {
            return Incomplete(0);
        }

        byte start = ParseByte("startByte");
        byte end = ParseByte("endByte");
        byte escape = ParseByte("escapeByte");
        byte xor = ReadByte("escapeXor", 0x20);
        if (bytes[0] != start)
        {
            return Invalid(Array.IndexOf(bytes, start) is var index and > 0 ? index : Math.Max(1, bytes.Length));
        }

        for (int index = 1; index < bytes.Length; index++)
        {
            if (bytes[index] == escape)
            {
                if (index + 1 == bytes.Length)
                {
                    return Incomplete(bytes.Length);
                }

                byte decoded = (byte)(bytes[++index] ^ xor);
                if (decoded != escape && decoded != start && decoded != end)
                {
                    return Invalid(index + 1);
                }
            }
            else if (bytes[index] == end)
            {
                return Complete(bytes.AsSpan(0, index + 1).ToArray(), index + 1);
            }
        }

        return bytes.Length >= _maximum ? Invalid(1) : Incomplete(bytes.Length);
    }

    private FrameDecodeResult ReadTimeGap(ReadOnlySequence<byte> buffer, FramingContext context)
    {
        DateTimeOffset timestamp = context.ReceiveTimestamp ?? context.TimeProvider?.GetUtcNow() ?? TimeProvider.System.GetUtcNow();

        int incomingCount = Math.Clamp(context.CurrentInputByteCount, 0, (int)buffer.Length);
        int bufferedCount = (int)buffer.Length - incomingCount;
        bool hasGap = _lastTimestamp is { } previous && timestamp >= previous && timestamp - previous >= TimeSpan.FromMilliseconds(_gapMilliseconds);
        _lastTimestamp = timestamp;
        if (context.IsIdleFlush)
        {
            return hasGap ? Complete(buffer.ToArray(), (int)buffer.Length) : Incomplete((int)buffer.Length);
        }

        if (!hasGap || bufferedCount == 0)
        {
            return buffer.Length > _maximum ? Invalid(1) : Incomplete((int)buffer.Length);
        }

        byte[] bytes = buffer.Slice(0, bufferedCount).ToArray();
        return Complete(bytes, bufferedCount);
    }

    private int Positive(string name, int fallback)
    {
        if (_settings.ValueKind != JsonValueKind.Object || !_settings.TryGetProperty(name, out JsonElement value))
        {
            return fallback;
        }

        return value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out int number) && number > 0
            ? number : throw new ArgumentException($"{name} must be a positive integer.", nameof(_settings));
    }
    private int RequiredPositive(string name)
    {
        return Positive(name, 0) is var value && value > 0 ? value : throw new ArgumentException($"{name} is required and must be positive.", nameof(_settings));
    }

    private int ReadNonNegative(string name, int fallback)
    {
        return _settings.TryGetProperty(name, out JsonElement value)
            ? value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out int number) && number >= 0 ? number : throw new ArgumentException($"{name} must be a non-negative integer.", nameof(_settings))
            : fallback;
    }

    private bool ReadBoolean(string name, bool fallback)
    {
        return _settings.TryGetProperty(name, out JsonElement value)
            ? value.ValueKind is JsonValueKind.True or JsonValueKind.False ? value.GetBoolean() : throw new ArgumentException($"{name} must be boolean.", nameof(_settings))
            : fallback;
    }

    private byte ParseByte(string name)
    {
        if (!_settings.TryGetProperty(name, out JsonElement value) || value.ValueKind != JsonValueKind.String)
        {
            throw new ArgumentException($"{name} must be a two-digit hexadecimal byte.", nameof(_settings));
        }

        string text = value.GetString()!;
        return text.Length == 2 && byte.TryParse(text, System.Globalization.NumberStyles.HexNumber, null, out byte result)
            ? result : throw new ArgumentException($"{name} must be a two-digit hexadecimal byte.", nameof(_settings));
    }
    private byte ReadByte(string name, byte fallback)
    {
        return _settings.TryGetProperty(name, out JsonElement value)
        ? value.ValueKind == JsonValueKind.Number && value.TryGetByte(out byte number) ? number : throw new ArgumentException($"{name} must be a byte value.", nameof(_settings))
        : fallback;
    }

    private bool ReadByteOrder()
    {
        if (!_settings.TryGetProperty("byteOrder", out JsonElement value))
        {
            return true;
        }

        if (value.ValueKind != JsonValueKind.String || value.GetString() is not ("bigEndian" or "littleEndian"))
        {
            throw new ArgumentException("byteOrder must be bigEndian or littleEndian.", nameof(_settings));
        }

        return value.GetString() == "bigEndian";
    }
    private static uint ReadLength(ReadOnlySpan<byte> bytes, bool bigEndian)
    {
        return bytes.Length switch
        {
            1 => bytes[0],
            2 => bigEndian ? System.Buffers.Binary.BinaryPrimitives.ReadUInt16BigEndian(bytes) : System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(bytes),
            4 => bigEndian ? System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(bytes) : System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(bytes),
            _ => throw new InvalidOperationException("Unsupported length prefix width.")
        };
    }

    private static void WriteLength(Span<byte> bytes, uint value, bool bigEndian)
    {
        if (bytes.Length == 1)
        {
            bytes[0] = checked((byte)value);
        }
        else if (bytes.Length == 2 && bigEndian)
        {
            System.Buffers.Binary.BinaryPrimitives.WriteUInt16BigEndian(bytes, checked((ushort)value));
        }
        else if (bytes.Length == 2)
        {
            System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(bytes, checked((ushort)value));
        }
        else if (bigEndian)
        {
            System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(bytes, value);
        }
        else
        {
            System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(bytes, value);
        }
    }
    private static FrameDecodeResult Incomplete(int examined)
    {
        return new(FrameDecodeStatus.Incomplete, 0, examined, []);
    }

    private static FrameDecodeResult Invalid(int consumed)
    {
        return new(FrameDecodeStatus.Invalid, consumed, consumed, []);
    }

    private static FrameDecodeResult Complete(byte[] bytes, int consumed)
    {
        return new(FrameDecodeStatus.Complete, consumed, consumed, ImmutableArray.CreateRange(bytes));
    }
}
