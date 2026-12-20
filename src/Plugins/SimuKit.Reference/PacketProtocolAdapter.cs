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

internal sealed class PacketProtocolAdapter : IProtocolAdapter, IWireByteOwnership
{
    private const int MaximumPacketBytes = 1024 * 1024;
    private readonly ImmutableArray<PacketField> _fields;
    private readonly Checksum? _checksum;
    private readonly PacketField? _payloadSizedField;
    private readonly int _packetLength;
    private readonly ImmutableDictionary<string, NamedLayout>? _layouts;
    private readonly ImmutableHashSet<WireByteRole> _wireByteRoles;

    public IReadOnlySet<WireByteRole> OwnedWireByteRoles => _wireByteRoles;

    public PacketProtocolAdapter(JsonElement settings)
    {
        if (settings.ValueKind == JsonValueKind.Object && settings.TryGetProperty("layouts", out JsonElement layoutsElement))
        {
            _fields = ImmutableArray<PacketField>.Empty;
            _checksum = null;
            _payloadSizedField = null;
            _packetLength = 0;
            _layouts = ParseLayouts(layoutsElement, settings);
            _wireByteRoles = _layouts.Values.SelectMany(layout => layout.Adapter.OwnedWireByteRoles).ToImmutableHashSet();
            return;
        }

        _layouts = null;
        if (settings.ValueKind != JsonValueKind.Object || !settings.TryGetProperty("fields", out JsonElement fields) || fields.ValueKind != JsonValueKind.Array || fields.GetArrayLength() == 0)
        {
            throw new ArgumentException("protocol.packet requires a non-empty fields array.", nameof(settings));
        }

        ImmutableArray<PacketField>.Builder fieldBuilder = ImmutableArray.CreateBuilder<PacketField>();
        HashSet<string> names = new HashSet<string>(StringComparer.Ordinal);
        HashSet<WireByteRole> wireByteRoles = [];
        List<(int Start, int End)> occupied = new List<(int Start, int End)>();
        int configuredPacketLength = settings.TryGetProperty("packetLength", out JsonElement declaredLength)
            ? declaredLength.ValueKind == JsonValueKind.Number && declaredLength.TryGetInt32(out int parsedLength) && parsedLength is > 0 and <= MaximumPacketBytes
                ? parsedLength : throw new ArgumentException("packetLength must be between 1 byte and 1 MiB.", nameof(settings))
            : 0;
        int sequentialOffset = 0;
        bool optionalFieldSeen = false;
        foreach (JsonElement item in fields.EnumerateArray())
        {
            string name = RequiredString(item, "name");
            if (!names.Add(name))
            {
                throw new ArgumentException($"Duplicate packet field '{name}'.", nameof(settings));
            }

            string type = RequiredString(item, "type");
            string lengthMode = item.TryGetProperty("lengthMode", out JsonElement lengthModeElement) && lengthModeElement.ValueKind == JsonValueKind.String
                ? lengthModeElement.GetString()! : "fixed";
            if (lengthMode is not ("fixed" or "payload"))
                throw new ArgumentException($"Packet field '{name}' has an unsupported lengthMode.", nameof(settings));
            int length = type switch
            {
                "uint8" or "int8" => 1,
                "uint16" or "int16" => 2,
                "uint32" or "int32" => 4,
                "hex" or "ascii" or "bytes" => RequiredInt(item, "length", 1, MaximumPacketBytes),
                _ => throw new ArgumentException($"Unsupported packet field type '{type}'.", nameof(settings))
            };
            string offsetMode = item.TryGetProperty("offsetMode", out JsonElement modeElement) && modeElement.ValueKind == JsonValueKind.String
                ? modeElement.GetString()! : "absolute";
            int offset;
            if (offsetMode == "sequential")
            {
                if (item.TryGetProperty("offset", out _) || item.TryGetProperty("relativeTo", out _))
                    throw new ArgumentException($"Sequential packet field '{name}' cannot define offset or relativeTo.", nameof(settings));
                offset = sequentialOffset;
            }
            else if (offsetMode == "relative")
            {
                if (item.TryGetProperty("offsetMode", out _) && !item.TryGetProperty("offset", out _))
                    throw new ArgumentException($"Relative packet field '{name}' requires offset displacement.", nameof(settings));
                string relativeTo = RequiredString(item, "relativeTo");
                PacketField anchor = fieldBuilder.FirstOrDefault(candidate => StringComparer.Ordinal.Equals(candidate.Name, relativeTo))
                    ?? throw new ArgumentException($"Relative packet field '{name}' must reference an earlier field.", nameof(settings));
                int displacement = RequiredInt(item, "offset", 0, MaximumPacketBytes);
                offset = checked(anchor.Offset + anchor.Length + displacement);
            }
            else if (offsetMode == "endRelative")
            {
                if (item.TryGetProperty("relativeTo", out _))
                    throw new ArgumentException($"End-relative packet field '{name}' cannot define relativeTo.", nameof(settings));
                if (configuredPacketLength == 0)
                    throw new ArgumentException($"End-relative packet field '{name}' requires packetLength.", nameof(settings));
                int distanceFromEnd = RequiredInt(item, "offset", 0, MaximumPacketBytes);
                offset = checked(configuredPacketLength - distanceFromEnd - length);
                if (offset < 0) throw new ArgumentException($"End-relative packet field '{name}' is outside packetLength.", nameof(settings));
            }
            else if (offsetMode == "absolute")
            {
                if (item.TryGetProperty("relativeTo", out _))
                    throw new ArgumentException($"Absolute packet field '{name}' cannot define relativeTo.", nameof(settings));
                offset = RequiredInt(item, "offset", 0, MaximumPacketBytes);
            }
            else
            {
                throw new ArgumentException($"Packet field '{name}' has an unsupported offsetMode '{offsetMode}'.", nameof(settings));
            }
            int end = checked(offset + length);
            if (end > MaximumPacketBytes || occupied.Any(range => offset < range.End && end > range.Start))
            {
                throw new ArgumentException($"Packet field '{name}' is out of bounds or overlaps another field.", nameof(settings));
            }

            occupied.Add((offset, end));
            sequentialOffset = Math.Max(sequentialOffset, end);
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

            bool payloadSized = lengthMode == "payload";
            bool optional = item.TryGetProperty("optional", out JsonElement optionalElement) && optionalElement.ValueKind == JsonValueKind.True;
            if (item.TryGetProperty("optional", out optionalElement) && optionalElement.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                throw new ArgumentException($"Packet field '{name}' optional must be a boolean.", nameof(settings));
            string? conditionField = null;
            JsonElement conditionValue = default;
            if (item.TryGetProperty("when", out JsonElement whenElement))
            {
                if (whenElement.ValueKind != JsonValueKind.Object)
                    throw new ArgumentException($"Packet field '{name}' when must be an object.", nameof(settings));
                conditionField = RequiredString(whenElement, "field");
                PacketField? earlierField = fieldBuilder.FirstOrDefault(candidate => StringComparer.Ordinal.Equals(candidate.Name, conditionField));
                if (earlierField is null || earlierField.Source != "payload" || earlierField.PayloadSized || earlierField.Optional || earlierField.ConditionField is not null)
                    throw new ArgumentException($"Conditional packet field '{name}' must reference an earlier fixed payload field.", nameof(settings));
                if (!whenElement.TryGetProperty("equals", out JsonElement equalsElement) || equalsElement.ValueKind is not (JsonValueKind.Number or JsonValueKind.String or JsonValueKind.True or JsonValueKind.False))
                    throw new ArgumentException($"Conditional packet field '{name}' requires a scalar when.equals value.", nameof(settings));
                conditionValue = equalsElement.Clone();
            }
            bool presenceControlled = optional || conditionField is not null;
            if (presenceControlled && (optionalFieldSeen || fieldBuilder.Count != fields.GetArrayLength() - 1 || payloadSized || source != "payload" || optional && conditionField is not null))
                throw new ArgumentException("At most one optional or conditional field is supported; it must be the final fixed payload field and cannot combine optional with when.", nameof(settings));
            optionalFieldSeen |= presenceControlled;
            if (payloadSized && (source != "payload" || type is not ("hex" or "ascii" or "bytes")))
                throw new ArgumentException($"Payload-sized field '{name}' must use payload source and hex, ascii, or bytes type.", nameof(settings));
            if (item.TryGetProperty("wireRole", out JsonElement roleElement))
            {
                WireByteRole role = ParseWireRole(roleElement, name);
                if (source == "length" && role is not (WireByteRole.ProtocolLength or WireByteRole.FrameLength))
                    throw new ArgumentException($"Generated length field '{name}' must declare a length wireRole.", nameof(settings));
                wireByteRoles.Add(role);
            }

            if (source == "length" && !item.TryGetProperty("wireRole", out _)) wireByteRoles.Add(WireByteRole.ProtocolLength);
            fieldBuilder.Add(new PacketField(name, offset, length, type, byteOrder == "bigEndian", source, constantValue, lengthOf, payloadSized, optional, conditionField, conditionValue));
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
            bool offsetFromEnd = checksumElement.TryGetProperty("offsetMode", out JsonElement checksumOffsetMode)
                && checksumOffsetMode.ValueKind == JsonValueKind.String && checksumOffsetMode.GetString() == "endRelative";
            if (checksumElement.TryGetProperty("offsetMode", out checksumOffsetMode)
                && (checksumOffsetMode.ValueKind != JsonValueKind.String || checksumOffsetMode.GetString() is not ("absolute" or "endRelative")))
                throw new ArgumentException("Checksum offsetMode must be absolute or endRelative.", nameof(settings));
            int checksumOffset = offsetFromEnd
                ? configuredPacketLength > 0 ? checked(configuredPacketLength - offset - width) : throw new ArgumentException("End-relative checksum requires packetLength.", nameof(settings))
                : offset;
            if (checksumOffset < 0 || occupied.Any(range => checksumOffset < range.End && checksumOffset + width > range.Start))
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

            _checksum = new Checksum(algorithm, offset, width, bigEndian, offsetFromEnd, crcWidth, polynomial, initial, reflectInput, reflectOutput, xorOut, coverageStart, coverageLength);
            wireByteRoles.Add(WireByteRole.Checksum);
            occupied.Add((checksumOffset, checksumOffset + width));
        }

        _fields = fieldBuilder.ToImmutable();
        _wireByteRoles = wireByteRoles.ToImmutableHashSet();
        PacketField[] payloadSizedFields = _fields.Where(static field => field.PayloadSized).ToArray();
        if (payloadSizedFields.Length > 1)
            throw new ArgumentException("A packet layout may contain at most one payload-sized field.", nameof(settings));
        _payloadSizedField = payloadSizedFields.SingleOrDefault();
        if (_fields.Any(static field => field.Optional || field.ConditionField is not null)
            && _checksum is { OffsetFromEnd: false } or { CoverageLength: not null })
            throw new ArgumentException("Optional or conditional packet fields require an end-relative checksum with coverage through the actual packet end.", nameof(settings));
        PacketField? presenceTail = _fields.LastOrDefault(static field => field.Optional || field.ConditionField is not null);
        if (presenceTail is not null && _fields.Where(field => !ReferenceEquals(field, presenceTail)).Any(field => field.Offset + field.Length > presenceTail.Offset))
            throw new ArgumentException("An optional or conditional field must follow all preceding packet fields.", nameof(settings));
        if (_payloadSizedField is { } variableField && _fields.Any(field => !ReferenceEquals(field, variableField) && field.Offset >= variableField.Offset + variableField.Length))
            throw new ArgumentException($"Payload-sized field '{variableField.Name}' must be the final packet field.", nameof(settings));
        if (_payloadSizedField is not null && _checksum is { OffsetFromEnd: false })
            throw new ArgumentException("A payload-sized field with a checksum requires an end-relative checksum position.", nameof(settings));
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
        int inferredPacketLength = occupied.Count == 0 ? 0 : occupied.Max(range => range.End);
        _packetLength = configuredPacketLength != 0 && (_payloadSizedField is not null || _checksum is { OffsetFromEnd: true })
            ? configuredPacketLength : inferredPacketLength;
        if (_packetLength is <= 0 or > MaximumPacketBytes)
        {
            throw new ArgumentException("Packet layout must be between 1 byte and 1 MiB.", nameof(settings));
        }
        if (configuredPacketLength != 0 && inferredPacketLength > configuredPacketLength)
            throw new ArgumentException("Configured packetLength is smaller than the maximum configured field and checksum extent.", nameof(settings));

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

        if (configuredPacketLength != 0 && _payloadSizedField is null && _checksum is not { OffsetFromEnd: true } && configuredPacketLength != _packetLength)
        {
            throw new ArgumentException("packetLength must equal the end offset of the configured fields.", nameof(settings));
        }
    }

    public ProtocolDecodeResult Decode(TransportEnvelope completeFrame, ProtocolContext context)
    {
        ArgumentNullException.ThrowIfNull(completeFrame);
        if (_layouts is not null)
        {
            List<(NamedLayout Layout, ProtocolMessage Message)> matches = new();
            foreach (NamedLayout layout in _layouts.Values)
            {
                ProtocolDecodeResult candidate = layout.Adapter.Decode(completeFrame, context);
                if (candidate.Status != ProtocolDecodeStatus.Valid || candidate.Message is null
                    || !candidate.Message.Payload.TryGetProperty(layout.DiscriminatorField, out JsonElement discriminator)
                    || !JsonValuesEqual(discriminator, layout.DiscriminatorValue))
                    continue;

                JsonObject layoutPayload = JsonNode.Parse(candidate.Message.Payload.GetRawText()) as JsonObject ?? new JsonObject();
                layoutPayload["$layout"] = layout.Name;
                using JsonDocument document = JsonDocument.Parse(layoutPayload.ToJsonString());
                ProtocolMessage message = candidate.Message with { Payload = document.RootElement.Clone() };
                matches.Add((layout, message));
            }

            return matches.Count switch
            {
                1 => new ProtocolDecodeResult(ProtocolDecodeStatus.Valid, matches[0].Message),
                0 => new ProtocolDecodeResult(ProtocolDecodeStatus.Invalid, null, "PACKET_LAYOUT_UNMATCHED"),
                _ => new ProtocolDecodeResult(ProtocolDecodeStatus.Invalid, null, "PACKET_LAYOUT_AMBIGUOUS")
            };
        }

        ReadOnlySpan<byte> bytes = completeFrame.Payload.AsSpan();
        PacketField? presenceField = _fields.LastOrDefault(static field => field.Optional || field.ConditionField is not null);
        int minimumLength = presenceField is null ? (_payloadSizedField?.Offset ?? _packetLength) : GetAbsentPresencePacketLength(presenceField);
        if (_payloadSizedField is null
            ? presenceField is null ? bytes.Length != _packetLength : bytes.Length != minimumLength && bytes.Length != _packetLength
            : bytes.Length > _packetLength || bytes.Length < _payloadSizedField.Offset)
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
                bool conditionIncludesField = field.ConditionField is null || payload[field.ConditionField] is JsonNode conditionNode && JsonValuesEqual(conditionNode, field.ConditionValue);
                if (field.ConditionField is not null && !conditionIncludesField)
                {
                    if (bytes.Length != field.Offset)
                        return new ProtocolDecodeResult(ProtocolDecodeStatus.Invalid, null, "PACKET_LENGTH_INVALID");
                    continue;
                }
                if (field.Optional && bytes.Length == field.Offset)
                    continue;
                int fieldLength = field.PayloadSized ? GetPayloadSizedLength(bytes.Length, field) : field.Length;
                if (fieldLength < 0 || fieldLength > field.Length || field.Offset > bytes.Length - fieldLength)
                    return new ProtocolDecodeResult(ProtocolDecodeStatus.Invalid, null, "PACKET_LENGTH_INVALID");
                ReadOnlySpan<byte> fieldBytes = bytes.Slice(field.Offset, fieldLength);
                PacketField effectiveField = field.PayloadSized ? field with { Length = fieldLength } : field;
                JsonNode? decodedValue = DecodeField(fieldBytes, effectiveField);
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
                    int expectedLength = target.PayloadSized
                        ? GetPayloadSizedLength(bytes.Length, target)
                        : target.Optional || target.ConditionField is not null
                            ? bytes.Length == GetAbsentPresencePacketLength(target) ? 0 : target.Length
                            : target.Length;
                    if (ReadUnsignedField(fieldBytes, field) != expectedLength)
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
        if (_layouts is not null)
        {
            NamedLayout layout = SelectLayout(message);
            if (message.Metadata.TryGetValue("direction", out string? direction)
                && layout.Direction != "both" && !StringComparer.OrdinalIgnoreCase.Equals(layout.Direction, direction))
                throw new ArgumentException($"Packet layout '{layout.Name}' is configured for {layout.Direction} traffic, not {direction}.", nameof(message));
            if (message.Payload.TryGetProperty(layout.DiscriminatorField, out JsonElement suppliedDiscriminator)
                && !JsonValuesEqual(suppliedDiscriminator, layout.DiscriminatorValue))
                throw new ArgumentException($"Payload discriminator does not match packet layout '{layout.Name}'.", nameof(message));
            return layout.Adapter.Encode(message, context);
        }

        if (message.Payload.ValueKind != JsonValueKind.Object)
        {
            throw new ArgumentException("protocol.packet payload must be a JSON object.", nameof(message));
        }

        Dictionary<string, int> encodedLengths = new(StringComparer.Ordinal);
        byte[]? variableBytes = null;
        if (_payloadSizedField is { } variableField)
        {
            if (!message.Payload.TryGetProperty(variableField.Name, out JsonElement variableValue))
                throw new ArgumentException($"Packet payload is missing field '{variableField.Name}'.", nameof(message));
            variableBytes = EncodePayloadSizedField(variableValue, variableField);
            encodedLengths[variableField.Name] = variableBytes.Length;
        }

        int packetLength = _packetLength;
        if (_payloadSizedField is { } sizedField)
        {
            int requiredLength = checked(sizedField.Offset + variableBytes!.Length + (_checksum?.Width ?? 0) + (_checksum is { OffsetFromEnd: true } endChecksum ? endChecksum.Offset : 0));
            packetLength = Math.Max(requiredLength, _fields.Where(field => !field.PayloadSized).Select(static field => field.Offset + field.Length).DefaultIfEmpty(0).Max());
            if (packetLength > _packetLength)
                throw new ArgumentException("Encoded payload exceeds configured packetLength.", nameof(message));
        }

        PacketField? presenceTail = _fields.LastOrDefault(static field => field.Optional || field.ConditionField is not null);
        bool includePresenceTail = presenceTail is not null && (presenceTail.ConditionField is null || ConditionMatches(message.Payload, presenceTail));
        if (presenceTail is not null && (!includePresenceTail || presenceTail.Optional && !message.Payload.TryGetProperty(presenceTail.Name, out _)))
            packetLength = GetAbsentPresencePacketLength(presenceTail);
        foreach (PacketField lengthField in _fields.Where(static field => field.Source == "length"))
        {
            PacketField target = _fields.First(candidate => StringComparer.Ordinal.Equals(candidate.Name, lengthField.LengthOf));
            int targetLength = target.PayloadSized
                ? variableBytes!.Length
                : target.Optional || target.ConditionField is not null
                    ? packetLength == GetAbsentPresencePacketLength(target) ? 0 : target.Length
                    : target.Length;
            encodedLengths[target.Name] = targetLength;
        }
        byte[] bytes = new byte[packetLength];
        foreach (PacketField field in _fields)
        {
            if (field.ConditionField is not null && !ConditionMatches(message.Payload, field))
                continue;
            if (field.Optional && !message.Payload.TryGetProperty(field.Name, out _))
                continue;
            if (field.PayloadSized)
            {
                variableBytes!.CopyTo(bytes, field.Offset);
                continue;
            }
            JsonElement value;
            if (field.Source == "constant")
            {
                value = field.ConstantValue;
            }
            else if (field.Source == "length")
            {
                PacketField target = _fields.First(candidate => StringComparer.Ordinal.Equals(candidate.Name, field.LengthOf));
                EncodeUnsigned(encodedLengths.TryGetValue(target.Name, out int encodedLength) ? encodedLength : target.Length, bytes.AsSpan(field.Offset, field.Length), field);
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

    private NamedLayout SelectLayout(ProtocolMessage message)
    {
        if (message.Payload.ValueKind != JsonValueKind.Object)
            throw new ArgumentException("protocol.packet payload must be a JSON object.", nameof(message));
        if (message.Payload.TryGetProperty("$layout", out JsonElement selected))
        {
            if (selected.ValueKind != JsonValueKind.String || !_layouts!.TryGetValue(selected.GetString()!, out NamedLayout? explicitLayout))
                throw new ArgumentException("$layout must name a configured packet layout.", nameof(message));
            return explicitLayout;
        }

        NamedLayout[] matches = _layouts!.Values.Where(layout => message.Payload.TryGetProperty(layout.DiscriminatorField, out JsonElement value)
            && JsonValuesEqual(value, layout.DiscriminatorValue)).ToArray();
        return matches.Length == 1 ? matches[0]
            : throw new ArgumentException(matches.Length == 0
                ? "No packet layout discriminator matches the payload; provide $layout or the configured discriminator field."
                : "Packet payload matches more than one layout discriminator; provide $layout.", nameof(message));
    }

    private static ImmutableDictionary<string, NamedLayout> ParseLayouts(JsonElement layouts, JsonElement settings)
    {
        if (layouts.ValueKind != JsonValueKind.Array || layouts.GetArrayLength() == 0)
            throw new ArgumentException("protocol.packet layouts must be a non-empty array.", nameof(settings));
        ImmutableDictionary<string, NamedLayout>.Builder result = ImmutableDictionary.CreateBuilder<string, NamedLayout>(StringComparer.Ordinal);
        List<(string Field, JsonElement Value)> discriminators = new();
        if (layouts.GetArrayLength() > 64)
            throw new ArgumentException("protocol.packet supports at most 64 named layouts.", nameof(settings));
        foreach (JsonElement item in layouts.EnumerateArray())
        {
            string name = RequiredString(item, "name");
            string direction = item.TryGetProperty("direction", out JsonElement directionElement)
                ? directionElement.ValueKind == JsonValueKind.String ? directionElement.GetString()! : ""
                : "both";
            if (direction is not ("request" or "response" or "both"))
                throw new ArgumentException($"Packet layout '{name}' has an invalid direction.", nameof(settings));
            if (!item.TryGetProperty("discriminator", out JsonElement discriminator) || discriminator.ValueKind != JsonValueKind.Object)
                throw new ArgumentException($"Packet layout '{name}' requires a discriminator object.", nameof(settings));
            string discriminatorField = RequiredString(discriminator, "field");
            if (!discriminator.TryGetProperty("value", out JsonElement discriminatorValue)
                || discriminatorValue.ValueKind is not (JsonValueKind.Number or JsonValueKind.String))
                throw new ArgumentException($"Packet layout '{name}' discriminator value must be a number or string.", nameof(settings));
            if (discriminators.Any(existing => StringComparer.Ordinal.Equals(existing.Field, discriminatorField) && JsonValuesEqual(existing.Value, discriminatorValue)))
                throw new ArgumentException($"Packet layout discriminator '{discriminatorField}' is duplicated.", nameof(settings));
            discriminators.Add((discriminatorField, discriminatorValue.Clone()));
            if (item.TryGetProperty("layouts", out _))
                throw new ArgumentException("Nested packet layouts are not supported.", nameof(settings));
            PacketProtocolAdapter adapter = new PacketProtocolAdapter(item);
            if (adapter._fields.Any(static field => StringComparer.Ordinal.Equals(field.Name, "$layout")))
                throw new ArgumentException("'$layout' is reserved for selecting a named packet layout.", nameof(settings));
            PacketField? discriminatorPacketField = adapter._fields.FirstOrDefault(field => StringComparer.Ordinal.Equals(field.Name, discriminatorField));
            if (discriminatorPacketField is null)
                throw new ArgumentException($"Packet layout '{name}' discriminator references an unknown field '{discriminatorField}'.", nameof(settings));
            if (discriminatorPacketField.Source == "constant" && !JsonValuesEqual(discriminatorPacketField.ConstantValue, discriminatorValue))
                throw new ArgumentException($"Packet layout '{name}' constant discriminator field does not match its configured discriminator value.", nameof(settings));
            NamedLayout layout = new NamedLayout(name, direction, discriminatorField, discriminatorValue.Clone(), adapter);
            if (!result.TryAdd(name, layout))
                throw new ArgumentException($"Duplicate packet layout '{name}'.", nameof(settings));
        }

        return result.ToImmutable();
    }

    private static bool JsonValuesEqual(JsonElement left, JsonElement right)
    {
        if (left.ValueKind != right.ValueKind) return false;
        if (left.ValueKind == JsonValueKind.String)
            return StringComparer.Ordinal.Equals(left.GetString(), right.GetString());
        return left.ValueKind == JsonValueKind.Number
            && left.TryGetDecimal(out decimal leftNumber) && right.TryGetDecimal(out decimal rightNumber)
            && leftNumber == rightNumber;
    }

    private static bool ConditionMatches(JsonElement payload, PacketField field)
    {
        if (field.ConditionField is null)
            return true;
        if (!payload.TryGetProperty(field.ConditionField, out JsonElement value))
            throw new ArgumentException($"Packet payload is missing condition field '{field.ConditionField}'.");
        return JsonValuesEqual(value, field.ConditionValue);
    }

    private static bool JsonValuesEqual(JsonNode left, JsonElement right)
    {
        using JsonDocument document = JsonDocument.Parse(left.ToJsonString());
        return JsonValuesEqual(document.RootElement, right);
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

    private int GetPayloadSizedLength(int packetLength, PacketField field)
    {
        int end = _checksum is { OffsetFromEnd: true } checksum
            ? packetLength - checksum.Offset - checksum.Width
            : packetLength;
        return checked(end - field.Offset);
    }

    private int GetAbsentPresencePacketLength(PacketField field)
        => _checksum is { OffsetFromEnd: true } checksum
            ? checked(field.Offset + checksum.Width + checksum.Offset)
            : field.Offset;

    private static byte[] EncodePayloadSizedField(JsonElement value, PacketField field)
    {
        if (value.ValueKind != JsonValueKind.String)
            throw new ArgumentException($"Payload-sized field '{field.Name}' requires a string value in {field.Type} representation.");
        string text = value.GetString()!;
        if ((field.Type == "hex" && (text.Length > (long)field.Length * 2 || text.Length % 2 != 0))
            || (field.Type == "bytes" && text.Length > ((long)field.Length + 2) / 3 * 4)
            || (field.Type == "ascii" && text.Length > field.Length))
            throw new ArgumentException($"Payload-sized field '{field.Name}' exceeds its configured maximum of {field.Length} bytes.");
        byte[] result = field.Type switch
        {
            "hex" => Convert.FromHexString(text),
            "bytes" => Convert.FromBase64String(text),
            "ascii" => Encoding.GetEncoding(20127, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback).GetBytes(text),
            _ => throw new ArgumentException($"Unsupported payload-sized field type '{field.Type}'.")
        };
        if (result.Length > field.Length)
            throw new ArgumentException($"Payload-sized field '{field.Name}' exceeds its configured maximum of {field.Length} bytes.");
        return result;
    }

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
        int offset = GetChecksumOffset(bytes.Length, checksum);
        return offset >= 0 && offset <= bytes.Length - checksum.Width && bytes.Slice(offset, checksum.Width).SequenceEqual(expected[..checksum.Width]);
    }
    private static void WriteChecksum(Span<byte> bytes, Checksum checksum)
    {
        Span<byte> expected = stackalloc byte[4];
        ComputeChecksum(bytes, checksum, expected);
        int offset = GetChecksumOffset(bytes.Length, checksum);
        expected[..checksum.Width].CopyTo(bytes.Slice(offset, checksum.Width));
    }
    private static void ComputeChecksum(ReadOnlySpan<byte> bytes, Checksum checksum, Span<byte> output)
    {
        int sum = 0;
        int xor = 0;
        int checksumOffset = GetChecksumOffset(bytes.Length, checksum);
        uint mask = checksum.CrcWidth == 32 ? uint.MaxValue : (1u << checksum.CrcWidth) - 1;
        uint crc = checksum.InitialValue & mask;
        int coverageStart = checksum.CoverageStart;
        int coverageEnd = checksum.CoverageLength is { } coverageLength ? coverageStart + coverageLength : bytes.Length;
        for (int index = coverageStart; index < coverageEnd; index++)
        {
            if (index >= checksumOffset && index < checksumOffset + checksum.Width)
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
    private static int GetChecksumOffset(int packetLength, Checksum checksum) => checksum.OffsetFromEnd
        ? packetLength - checksum.Offset - checksum.Width
        : checksum.Offset;
    private static string RequiredString(JsonElement element, string property)
    {
        return element.TryGetProperty(property, out JsonElement value) && value.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(value.GetString()) ? value.GetString()! : throw new ArgumentException($"'{property}' is required.");
    }

    private static WireByteRole ParseWireRole(JsonElement element, string fieldName)
    {
        if (element.ValueKind != JsonValueKind.String)
            throw new ArgumentException($"Packet field '{fieldName}' wireRole must be a string.");
        return element.GetString() switch
        {
            "protocolLength" => WireByteRole.ProtocolLength,
            "frameLength" => WireByteRole.FrameLength,
            "checksum" => WireByteRole.Checksum,
            "startMarker" => WireByteRole.StartMarker,
            "endMarker" => WireByteRole.EndMarker,
            "header" => WireByteRole.Header,
            _ => throw new ArgumentException($"Packet field '{fieldName}' has an unsupported wireRole.")
        };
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
    private sealed record PacketField(string Name, int Offset, int Length, string Type, bool BigEndian, string Source, JsonElement ConstantValue, string? LengthOf, bool PayloadSized, bool Optional, string? ConditionField, JsonElement ConditionValue);
    private sealed record Checksum(string Algorithm, int Offset, int Width, bool BigEndian, bool OffsetFromEnd, int CrcWidth, uint Polynomial, uint InitialValue, bool ReflectInput, bool ReflectOutput, uint XorOut, int CoverageStart, int? CoverageLength);
    private sealed record NamedLayout(string Name, string Direction, string DiscriminatorField, JsonElement DiscriminatorValue, PacketProtocolAdapter Adapter);
}
