// -----------------------------------------------------------------------
//  <copyright file="ModbusRtuProtocolAdapter.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Collections.Immutable;
using System.Text.Json;
using SimuKit.Abstractions.Models;
using SimuKit.Abstractions.Plugins;

namespace SimuKit.Reference;

/// <summary>Implements Modbus RTU function codes 03, 06, and exception responses.</summary>
public sealed class ModbusRtuProtocolAdapter : IProtocolAdapter
{
    private const string ProtocolId = "protocol.modbus-rtu";

    /// <inheritdoc />
    public ProtocolDecodeResult Decode(TransportEnvelope completeFrame, ProtocolContext context)
    {
        ArgumentNullException.ThrowIfNull(completeFrame);
        byte[] frame = completeFrame.Payload.ToArray();
        if (frame.Length is < 5 or > 256 || Crc16(frame.AsSpan(0, frame.Length - 2)) != (ushort)(frame[^2] | frame[^1] << 8)) return Invalid("MODBUS_RTU_CRC_OR_LENGTH");
        byte unit = frame[0];
        byte function = frame[1];
        if (function == 0x83 && frame.Length == 5)
            return Valid("exception", frame, new { unitId = unit, functionCode = 3, exceptionCode = frame[2] });
        if (function == 0x86 && frame.Length == 5)
            return Valid("exception", frame, new { unitId = unit, functionCode = 6, exceptionCode = frame[2] });
        if (function == 0x03)
        {
            if (frame.Length == 8)
                return Valid("readHoldingRegisters", frame, new { unitId = unit, startAddress = ReadUInt16(frame, 2), quantity = ReadUInt16(frame, 4) });
            int count = frame[2];
            if (frame.Length != count + 5 || count == 0 || (count & 1) != 0) return Invalid("MODBUS_RTU_READ_RESPONSE");
            ushort[] registers = new ushort[count / 2];
            for (int index = 0; index < registers.Length; index++) registers[index] = ReadUInt16(frame, 3 + (index * 2));
            return Valid("readHoldingRegistersResponse", frame, new { unitId = unit, registers });
        }

        if (function == 0x06 && frame.Length == 8)
            return Valid("writeSingleRegister", frame, new { unitId = unit, address = ReadUInt16(frame, 2), value = ReadUInt16(frame, 4) });
        return Invalid("MODBUS_RTU_FUNCTION_UNSUPPORTED");
    }

    /// <inheritdoc />
    public TransportEnvelope Encode(ProtocolMessage message, ProtocolContext context)
    {
        ArgumentNullException.ThrowIfNull(message);
        JsonElement payload = message.Payload;
        byte[] frame = message.Command switch
        {
            "readHoldingRegisters" => BuildReadRequest(RequiredByte(payload, "unitId"), RequiredUInt16(payload, "startAddress"), RequiredRange(payload, "quantity", 1, 125)),
            "writeSingleRegister" => BuildWriteRequest(RequiredByte(payload, "unitId"), RequiredUInt16(payload, "address"), RequiredUInt16(payload, "value")),
            _ => throw new ArgumentException("Supported Modbus RTU commands are readHoldingRegisters and writeSingleRegister.", nameof(message))
        };
        return new TransportEnvelope(ProtocolId, frame, correlationId: message.CorrelationId, metadata: message.Metadata);
    }

    /// <summary>Computes the standard Modbus RTU CRC-16 value.</summary>
    public static ushort Crc16(ReadOnlySpan<byte> bytes)
    {
        ushort crc = 0xFFFF;
        foreach (byte value in bytes)
        {
            crc ^= value;
            for (int bit = 0; bit < 8; bit++) crc = (ushort)((crc & 1) != 0 ? (crc >> 1) ^ 0xA001 : crc >> 1);
        }
        return crc;
    }

    private static byte[] BuildReadRequest(byte unit, ushort address, int quantity) => AppendCrc([unit, 0x03, (byte)(address >> 8), (byte)address, 0, (byte)quantity]);
    private static byte[] BuildWriteRequest(byte unit, ushort address, ushort value) => AppendCrc([unit, 0x06, (byte)(address >> 8), (byte)address, (byte)(value >> 8), (byte)value]);

    private static byte[] AppendCrc(byte[] pdu)
    {
        ushort crc = Crc16(pdu);
        return [.. pdu, (byte)crc, (byte)(crc >> 8)];
    }

    private static ProtocolDecodeResult Valid(string command, byte[] frame, object payload) => new(ProtocolDecodeStatus.Valid,
        new ProtocolMessage(ProtocolId, command, ImmutableArray.CreateRange(frame), JsonSerializer.SerializeToElement(payload), ImmutableDictionary<string, string>.Empty));
    private static ProtocolDecodeResult Invalid(string code) => new(ProtocolDecodeStatus.Invalid, null, code);
    private static ushort ReadUInt16(byte[] bytes, int offset) => (ushort)((bytes[offset] << 8) | bytes[offset + 1]);
    private static byte RequiredByte(JsonElement json, string name) => json.GetProperty(name).GetByte();
    private static ushort RequiredUInt16(JsonElement json, string name) => json.GetProperty(name).GetUInt16();
    private static int RequiredRange(JsonElement json, string name, int minimum, int maximum)
    {
        int value = json.GetProperty(name).GetInt32();
        return value >= minimum && value <= maximum ? value : throw new ArgumentOutOfRangeException(name);
    }
}
