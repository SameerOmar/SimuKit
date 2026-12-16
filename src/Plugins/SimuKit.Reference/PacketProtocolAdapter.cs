// -----------------------------------------------------------------------
//  <copyright file="PacketProtocolAdapter.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Collections.Immutable;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using SimuKit.Abstractions.Models;
using SimuKit.Abstractions.Plugins;

namespace SimuKit.Reference;

internal sealed class PacketProtocolAdapter : IProtocolAdapter
{
    private const int MaximumPacketBytes = 1024 * 1024;
    private readonly ImmutableArray<PacketField> _fields;
    private readonly Checksum? _checksum;
    private readonly int _packetLength;

    public PacketProtocolAdapter(JsonElement settings)
    {
        if (settings.ValueKind != JsonValueKind.Object || !settings.TryGetProperty("fields", out JsonElement fields) || fields.ValueKind != JsonValueKind.Array || fields.GetArrayLength() == 0)
        {
            throw new ArgumentException("protocol.packet requires a non-empty fields array.", nameof(settings));
        }

        ImmutableArray<PacketField>.Builder fieldBuilder = ImmutableArray.CreateBuilder<PacketField>();
        HashSet<string> names = new HashSet<string>(StringComparer.Ordinal);
        List<(int Start, int End)> occupied = new List<(int Start, int End)>();
        foreach (JsonElement item in fields.EnumerateArray())
        {
            string name = RequiredString(item, "name");
            if (!names.Add(name))
            {
                throw new ArgumentException($"Duplicate packet field '{name}'.", nameof(settings));
            }

            int offset = RequiredInt(item, "offset", 0, MaximumPacketBytes);
            string type = RequiredString(item, "type");
            int length = type switch
            {
                "uint8" or "int8" => 1,
                "uint16" or "int16" => 2,
                "uint32" or "int32" => 4,
                "hex" or "ascii" or "bytes" => RequiredInt(item, "length", 1, MaximumPacketBytes),
                _ => throw new ArgumentException($"Unsupported packet field type '{type}'.", nameof(settings))
            };
            int end = checked(offset + length);
            if (end > MaximumPacketBytes || occupied.Any(range => offset < range.End && end > range.Start))
            {
                throw new ArgumentException($"Packet field '{name}' is out of bounds or overlaps another field.", nameof(settings));
            }

            occupied.Add((offset, end));
            string? byteOrder = item.TryGetProperty("byteOrder", out JsonElement order) ? order.GetString() : "bigEndian";
            if (byteOrder is not ("bigEndian" or "littleEndian"))
            {
                throw new ArgumentException($"Packet field '{name}' has an invalid byteOrder.", nameof(settings));
            }

            string source = item.TryGetProperty("source", out JsonElement sourceElement) ? sourceElement.GetString() ?? string.Empty : "payload";
            if (source is not ("payload" or "constant" or "length"))
            {
                throw new ArgumentException($"Packet field '{name}' has an unsupported source.", nameof(settings));
            }

            JsonElement constantValue = default;
            if (source == "constant")
            {
                if (!item.TryGetProperty("constantValue", out JsonElement configuredValue) || configuredValue.ValueKind is not (JsonValueKind.Number or JsonValueKind.String))
                {
                    throw new ArgumentException($"Constant packet field '{name}' requires a numeric or string constantValue.", nameof(settings));
                }

                constantValue = configuredValue.Clone();
            }
            else if (item.TryGetProperty("constantValue", out _))
            {
                throw new ArgumentException($"Packet field '{name}' may only define constantValue when source is constant.", nameof(settings));
            }

            string? lengthOf = null;
            if (source == "length")
            {
                if (type is not ("uint8" or "uint16" or "uint32"))
                {
                    throw new ArgumentException($"Length field '{name}' must use an unsigned integer type.", nameof(settings));
                }

                lengthOf = RequiredString(item, "lengthOf");
            }
            else if (item.TryGetProperty("lengthOf", out _))
            {
                throw new ArgumentException($"Packet field '{name}' may only define lengthOf when source is length.", nameof(settings));
            }

            fieldBuilder.Add(new PacketField(name, offset, length, type, byteOrder == "bigEndian", source, constantValue, lengthOf));
        }

        if (settings.TryGetProperty("checksum", out JsonElement checksumElement) && checksumElement.ValueKind != JsonValueKind.Null)
        {
            string algorithm = RequiredString(checksumElement, "algorithm");
            int width = algorithm switch
            {
                "sum8" or "xor8" => 1,
                "crc16-modbus" => 2,
                "crc32-iso" => 4,
                "crc" => RequiredInt(checksumElement, "width", 8, 32) / 8,
                _ => throw new ArgumentException($"Unsupported checksum algorithm '{algorithm}'.", nameof(settings))
            };
            if (algorithm == "crc" && RequiredInt(checksumElement, "width", 8, 32) is not (8 or 16 or 32))
            {
                throw new ArgumentException("CRC width must be 8, 16, or 32 bits.", nameof(settings));
            }

            int offset = RequiredInt(checksumElement, "offset", 0, MaximumPacketBytes);
            if (occupied.Any(range => offset < range.End && offset + width > range.Start))
            {
                throw new ArgumentException("Checksum field overlaps a packet field.", nameof(settings));
            }

            bool bigEndian = checksumElement.TryGetProperty("byteOrder", out JsonElement order) ? order.GetString() == "bigEndian" : false;
            if (checksumElement.TryGetProperty("byteOrder", out order) && order.GetString() is not ("bigEndian" or "littleEndian"))
            {
                throw new ArgumentException("Checksum byteOrder must be bigEndian or littleEndian.", nameof(settings));
            }

            (int crcWidth, uint polynomial, uint initial, bool reflectInput, bool reflectOutput, uint xorOut) = algorithm switch
            {
                "crc16-modbus" => (16, 0xA001u, 0xFFFFu, true, true, 0u),
                "crc32-iso" => (32, 0xEDB88320u, 0xFFFFFFFFu, true, true, 0xFFFFFFFFu),
                "crc" => (RequiredInt(checksumElement, "width", 8, 32), RequiredUInt32(checksumElement, "polynomial"), RequiredUInt32(checksumElement, "initialValue"), RequiredBoolean(checksumElement, "reflectInput"), RequiredBoolean(checksumElement, "reflectOutput"), RequiredUInt32(checksumElement, "xorOut")),
                _ => (0, 0u, 0u, false, false, 0u)
            };
            int coverageStart = checksumElement.TryGetProperty("coverageStart", out _) ? RequiredInt(checksumElement, "coverageStart", 0, MaximumPacketBytes) : 0;
            int? coverageLength = checksumElement.TryGetProperty("coverageLength", out _) ? RequiredInt(checksumElement, "coverageLength", 1, MaximumPacketBytes) : (int?)null;
            if (algorithm == "crc" && polynomial == 0)
            {
                throw new ArgumentException("CRC polynomial must be nonzero.", nameof(settings));
            }

            _checksum = new Checksum(algorithm, offset, width, bigEndian, crcWidth, polynomial, initial, reflectInput, reflectOutput, xorOut, coverageStart, coverageLength);
            occupied.Add((offset, offset + width));
        }

        _fields = fieldBuilder.ToImmutable();
        foreach (PacketField field in _fields)
        {
            if (field.Source == "constant")
            {
                byte[] encoded = new byte[field.Length];
                EncodeField(field.ConstantValue, encoded, field);
            }
            else if (field.Source == "length")
            {
                PacketField target = _fields.FirstOrDefault(candidate => StringComparer.Ordinal.Equals(candidate.Name, field.LengthOf))
                    ?? throw new ArgumentException($"Length field '{field.Name}' references unknown field '{field.LengthOf}'.", nameof(settings));
                if (ReferenceEquals(target, field))
                {
                    throw new ArgumentException($"Length field '{field.Name}' cannot reference itself.", nameof(settings));
                }

                int maximum = field.Type switch { "uint8" => byte.MaxValue, "uint16" => ushort.MaxValue, _ => int.MaxValue };
                if (target.Length > maximum)
                {
                    throw new ArgumentException($"Length field '{field.Name}' cannot represent the byte length of '{target.Name}'.", nameof(settings));
                }
            }
        }
        _packetLength = occupied.Count == 0 ? 0 : occupied.Max(range => range.End);
        if (_packetLength is <= 0 or > MaximumPacketBytes)
        {
            throw new ArgumentException("Packet layout must be between 1 byte and 1 MiB.", nameof(settings));
        }

        if (_checksum is { CoverageLength: { } boundedCoverageLength } checksum && (checksum.CoverageStart + boundedCoverageLength > _packetLength))
        {
            throw new ArgumentException("Checksum coverage extends beyond the packet layout.", nameof(settings));
        }

        if (_checksum is { } selectedChecksum && selectedChecksum.CoverageStart >= _packetLength)
        {
            throw new ArgumentException("Checksum coverageStart must fall within the packet layout.", nameof(settings));
        }

        if (_checksum is { Algorithm: "crc" } customChecksum)
        {
            uint mask = customChecksum.CrcWidth == 32 ? uint.MaxValue : (1u << customChecksum.CrcWidth) - 1;
            if ((customChecksum.Polynomial & ~mask) != 0 || (customChecksum.InitialValue & ~mask) != 0 || (customChecksum.XorOut & ~mask) != 0)
            {
                throw new ArgumentException("CRC polynomial, initialValue, and xorOut must fit the configured width.", nameof(settings));
            }
        }

        if (settings.TryGetProperty("packetLength", out JsonElement configuredLength) && (configuredLength.ValueKind != JsonValueKind.Number || configuredLength.GetInt32() != _packetLength))
        {
            throw new ArgumentException("packetLength must equal the end offset of the configured fields.", nameof(settings));
        }
    }

    public ProtocolDecodeResult Decode(TransportEnvelope completeFrame, ProtocolContext context)
    {
        ArgumentNullException.ThrowIfNull(completeFrame);
        ReadOnlySpan<byte> bytes = completeFrame.Payload.AsSpan();
        if (bytes.Length != _packetLength)
        {
            return new ProtocolDecodeResult(ProtocolDecodeStatus.Invalid, null, "PACKET_LENGTH_INVALID");
        }

        if (_checksum is { } checksum && !ValidateChecksum(bytes, checksum))
        {
            return new ProtocolDecodeResult(ProtocolDecodeStatus.Invalid, null, "PACKET_CHECKSUM_INVALID");
        }

        JsonObject payload = new JsonObject();
        try
        {
            foreach (PacketField field in _fields)
            {
                ReadOnlySpan<byte> fieldBytes = bytes.Slice(field.Offset, field.Length);
                JsonNode? decodedValue = DecodeField(fieldBytes, field);
                if (field.Source == "constant")
                {
                    byte[] expected = new byte[field.Length];
                    EncodeField(field.ConstantValue, expected, field);
                    if (!fieldBytes.SequenceEqual(expected))
                    {
                        return new ProtocolDecodeResult(ProtocolDecodeStatus.Invalid, null, "PACKET_CONSTANT_INVALID");
                    }
                }
                else if (field.Source == "length")
                {
                    PacketField target = _fields.First(candidate => StringComparer.Ordinal.Equals(candidate.Name, field.LengthOf));
                    if (ReadUnsignedField(fieldBytes, field) != target.Length)
                    {
                        return new ProtocolDecodeResult(ProtocolDecodeStatus.Invalid, null, "PACKET_FIELD_INVALID");
                    }
                }

                payload[field.Name] = decodedValue;
            }

            using JsonDocument document = JsonDocument.Parse(payload.ToJsonString());
            ProtocolMessage message = new ProtocolMessage("protocol.packet", "packet", completeFrame.Payload, document.RootElement.Clone(), completeFrame.Metadata, completeFrame.CorrelationId);
            return new ProtocolDecodeResult(ProtocolDecodeStatus.Valid, message);
        }
        catch (Exception exception) when (exception is DecoderFallbackException or FormatException or OverflowException)
        {
            return new ProtocolDecodeResult(ProtocolDecodeStatus.Invalid, null, "PACKET_FIELD_INVALID");
        }
    }

    public TransportEnvelope Encode(ProtocolMessage message, ProtocolContext context)
    {
        ArgumentNullException.ThrowIfNull(message);
        if (message.Payload.ValueKind != JsonValueKind.Object)
        {
            throw new ArgumentException("protocol.packet payload must be a JSON object.", nameof(message));
        }

        byte[] bytes = new byte[_packetLength];
        foreach (PacketField field in _fields)
        {
            JsonElement value;
            if (field.Source == "constant")
            {
                value = field.ConstantValue;
            }
            else if (field.Source == "length")
            {
                PacketField target = _fields.First(candidate => StringComparer.Ordinal.Equals(candidate.Name, field.LengthOf));
                EncodeUnsigned(target.Length, bytes.AsSpan(field.Offset, field.Length), field);
                continue;
            }
            else if (!message.Payload.TryGetProperty(field.Name, out value))
            {
                throw new ArgumentException($"Packet payload is missing field '{field.Name}'.", nameof(message));
            }

            EncodeField(value, bytes.AsSpan(field.Offset, field.Length), field);
        }

        if (_checksum is { } checksum)
        {
            WriteChecksum(bytes, checksum);
        }

        return new TransportEnvelope("protocol.packet", bytes, correlationId: message.CorrelationId, metadata: message.Metadata);
    }

    private static void EncodeUnsigned(int value, Span<byte> target, PacketField field)
    {
        switch (field.Type)
        {
            case "uint8": target[0] = checked((byte)value); break;
            case "uint16": WriteUInt16(target, checked((ushort)value), field.BigEndian); break;
            case "uint32": WriteUInt32(target, checked((uint)value), field.BigEndian); break;
            default: throw new InvalidOperationException($"Length field '{field.Name}' must use an unsigned integer type.");
        }
    }

    private static int ReadUnsignedField(ReadOnlySpan<byte> data, PacketField field) => field.Type switch
    {
        "uint8" => data[0],
        "uint16" => field.BigEndian ? System.Buffers.Binary.BinaryPrimitives.ReadUInt16BigEndian(data) : System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(data),
        "uint32" => checked((int)(field.BigEndian ? System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(data) : System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(data))),
        _ => throw new InvalidOperationException($"Length field '{field.Name}' must use an unsigned integer type.")
    };

    private static JsonNode? DecodeField(ReadOnlySpan<byte> data, PacketField field)
    {
        return field.Type switch
        {
            "uint8" => JsonValue.Create(data[0]),
            "int8" => JsonValue.Create(unchecked((sbyte)data[0])),
            "uint16" => JsonValue.Create(field.BigEndian ? System.Buffers.Binary.BinaryPrimitives.ReadUInt16BigEndian(data) : System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(data)),
            "int16" => JsonValue.Create(field.BigEndian ? System.Buffers.Binary.BinaryPrimitives.ReadInt16BigEndian(data) : System.Buffers.Binary.BinaryPrimitives.ReadInt16LittleEndian(data)),
            "uint32" => JsonValue.Create(field.BigEndian ? System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(data) : System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(data)),
            "int32" => JsonValue.Create(field.BigEndian ? System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(data) : System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(data)),
            "hex" => JsonValue.Create(Convert.ToHexString(data)),
            "bytes" => JsonValue.Create(Convert.ToBase64String(data)),
            "ascii" => JsonValue.Create(Encoding.GetEncoding(20127, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback).GetString(data)),
            _ => throw new InvalidOperationException("Unsupported field type.")
        };
    }

    private static void EncodeField(JsonElement value, Span<byte> target, PacketField field)
    {
        switch (field.Type)
        {
            case "uint8":
                target[0] = checked((byte)ReadUnsigned(value, byte.MaxValue));
                break;
            case "int8":
                target[0] = unchecked((byte)checked((sbyte)ReadSigned(value, sbyte.MinValue, sbyte.MaxValue)));
                break;
            case "uint16":
                WriteUInt16(target, checked((ushort)ReadUnsigned(value, ushort.MaxValue)), field.BigEndian);
                break;
            case "int16":
                WriteInt16(target, checked((short)ReadSigned(value, short.MinValue, short.MaxValue)), field.BigEndian);
                break;
            case "uint32":
                WriteUInt32(target, checked((uint)ReadUnsigned(value, uint.MaxValue)), field.BigEndian);
                break;
            case "int32":
                WriteInt32(target, checked((int)ReadSigned(value, int.MinValue, int.MaxValue)), field.BigEndian);
                break;
            case "hex":
                if (value.ValueKind != JsonValueKind.String)
                {
                    throw new ArgumentException($"Field '{field.Name}' must be a hex string.");
                }

                byte[] hex = Convert.FromHexString(value.GetString()!);
                if (hex.Length != target.Length)
                {
                    throw new ArgumentException($"Field '{field.Name}' must encode exactly {target.Length} bytes.");
                }

                hex.CopyTo(target);
                break;
            case "bytes":
                if (value.ValueKind != JsonValueKind.String)
                {
                    throw new ArgumentException($"Field '{field.Name}' must be a Base64 string.");
                }

                byte[] raw = Convert.FromBase64String(value.GetString()!);
                if (raw.Length != target.Length)
                {
                    throw new ArgumentException($"Field '{field.Name}' must encode exactly {target.Length} bytes.");
                }

                raw.CopyTo(target);
                break;
            case "ascii":
                if (value.ValueKind != JsonValueKind.String)
                {
                    throw new ArgumentException($"Field '{field.Name}' must be a string.");
                }

                byte[] text = Encoding.GetEncoding(20127, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback).GetBytes(value.GetString()!);
                if (text.Length != target.Length)
                {
                    throw new ArgumentException($"Field '{field.Name}' must encode exactly {target.Length} bytes.");
                }

                text.CopyTo(target);
                break;
        }
    }

    private static bool ValidateChecksum(ReadOnlySpan<byte> bytes, Checksum checksum)
    {
        Span<byte> expected = stackalloc byte[4];
        ComputeChecksum(bytes, checksum, expected);
        return bytes.Slice(checksum.Offset, checksum.Width).SequenceEqual(expected[..checksum.Width]);
    }
    private static void WriteChecksum(Span<byte> bytes, Checksum checksum)
    {
        Span<byte> expected = stackalloc byte[4];
        ComputeChecksum(bytes, checksum, expected);
        expected[..checksum.Width].CopyTo(bytes.Slice(checksum.Offset, checksum.Width));
    }
    private static void ComputeChecksum(ReadOnlySpan<byte> bytes, Checksum checksum, Span<byte> output)
    {
        int sum = 0;
        int xor = 0;
        uint mask = checksum.CrcWidth == 32 ? uint.MaxValue : (1u << checksum.CrcWidth) - 1;
        uint crc = checksum.InitialValue & mask;
        int coverageStart = checksum.CoverageStart;
        int coverageEnd = checksum.CoverageLength is { } coverageLength ? coverageStart + coverageLength : bytes.Length;
        for (int index = coverageStart; index < coverageEnd; index++)
        {
            if (index >= checksum.Offset && index < checksum.Offset + checksum.Width)
            {
                continue;
            }

            byte value = bytes[index];
            sum = (sum + value) & 0xFF;
            xor ^= value;
            if (checksum.ReflectInput)
            {
                crc ^= value;
                for (int bit = 0; bit < 8; bit++)
                {
                    crc = (crc & 1) != 0 ? (crc >> 1) ^ checksum.Polynomial : crc >> 1;
                }
            }
            else
            {
                crc ^= (uint)value << (checksum.CrcWidth - 8);
                uint topBit = 1u << (checksum.CrcWidth - 1);
                for (int bit = 0; bit < 8; bit++)
                {
                    crc = (crc & topBit) != 0 ? (crc << 1) ^ checksum.Polynomial : crc << 1;
                }

                crc &= mask;
            }
        }

        switch (checksum.Algorithm)
        {
            case "sum8":
                output[0] = (byte)sum;
                break;
            case "xor8":
                output[0] = (byte)xor;
                break;
            case "crc16-modbus":
            case "crc32-iso":
            case "crc":
                if (checksum.ReflectInput != checksum.ReflectOutput)
                {
                    crc = Reflect(crc, checksum.CrcWidth);
                }

                crc = (crc ^ checksum.XorOut) & mask;
                if (checksum.Width == 1)
                {
                    output[0] = (byte)crc;
                }
                else if (checksum.Width == 2 && checksum.BigEndian)
                {
                    System.Buffers.Binary.BinaryPrimitives.WriteUInt16BigEndian(output, checked((ushort)crc));
                }
                else if (checksum.Width == 2)
                {
                    System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(output, checked((ushort)crc));
                }
                else if (checksum.BigEndian)
                {
                    System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(output, crc);
                }
                else
                {
                    System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(output, crc);
                }

                break;
        }
    }
    private static string RequiredString(JsonElement element, string property)
    {
        return element.TryGetProperty(property, out JsonElement value) && value.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(value.GetString()) ? value.GetString()! : throw new ArgumentException($"'{property}' is required.");
    }

    private static int RequiredInt(JsonElement element, string property, int minimum, int maximum)
    {
        return element.TryGetProperty(property, out JsonElement value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out int number) && number >= minimum && number <= maximum ? number : throw new ArgumentException($"'{property}' must be an integer from {minimum} to {maximum}.");
    }

    private static uint RequiredUInt32(JsonElement element, string property)
    {
        return element.TryGetProperty(property, out JsonElement value) && value.ValueKind == JsonValueKind.Number && value.TryGetUInt32(out uint number) ? number : throw new ArgumentException($"'{property}' must be an unsigned 32-bit integer.");
    }

    private static bool RequiredBoolean(JsonElement element, string property)
    {
        return element.TryGetProperty(property, out JsonElement value) && value.ValueKind is JsonValueKind.True or JsonValueKind.False ? value.GetBoolean() : throw new ArgumentException($"'{property}' must be boolean.");
    }

    private static uint Reflect(uint value, int width)
    {
        uint result = 0;
        for (int bit = 0; bit < width; bit++)
        {
            result = (result << 1) | (value & 1);
            value >>= 1;
        }

        return result;
    }
    private static long ReadUnsigned(JsonElement value, long maximum)
    {
        return value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out long number) && number >= 0 && number <= maximum ? number : throw new ArgumentException("Packet field value is outside its unsigned range.");
    }

    private static long ReadSigned(JsonElement value, long minimum, long maximum)
    {
        return value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out long number) && number >= minimum && number <= maximum ? number : throw new ArgumentException("Packet field value is outside its signed range.");
    }

    private static void WriteUInt16(Span<byte> target, ushort value, bool big)
    {
        if (big)
        {
            System.Buffers.Binary.BinaryPrimitives.WriteUInt16BigEndian(target, value);
        }
        else
        {
            System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(target, value);
        }
    }
    private static void WriteInt16(Span<byte> target, short value, bool big)
    {
        if (big)
        {
            System.Buffers.Binary.BinaryPrimitives.WriteInt16BigEndian(target, value);
        }
        else
        {
            System.Buffers.Binary.BinaryPrimitives.WriteInt16LittleEndian(target, value);
        }
    }
    private static void WriteUInt32(Span<byte> target, uint value, bool big)
    {
        if (big)
        {
            System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(target, value);
        }
        else
        {
            System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(target, value);
        }
    }
    private static void WriteInt32(Span<byte> target, int value, bool big)
    {
        if (big)
        {
            System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(target, value);
        }
        else
        {
            System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(target, value);
        }
    }
    private sealed record PacketField(string Name, int Offset, int Length, string Type, bool BigEndian, string Source, JsonElement ConstantValue, string? LengthOf);
    private sealed record Checksum(string Algorithm, int Offset, int Width, bool BigEndian, int CrcWidth, uint Polynomial, uint InitialValue, bool ReflectInput, bool ReflectOutput, uint XorOut, int CoverageStart, int? CoverageLength);
}
