// -----------------------------------------------------------------------
//  <copyright file="SerialPortConfiguration.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.IO.Ports;
using System.Text.Json;

namespace SimuKit.Transport.Serial;

internal enum SerialPortMode
{
    Physical, Virtual
}

internal sealed record SerialPortConfiguration(
    SerialPortMode Mode,
    string? PortName,
    int BaudRate,
    int DataBits,
    Parity Parity,
    StopBits StopBits,
    Handshake Handshake,
    bool DtrEnable,
    bool? RtsEnable,
    int ReadTimeoutMilliseconds,
    int WriteTimeoutMilliseconds,
    int ReadBufferSize,
    int MaximumWriteBytes,
    int QueueCapacity,
    JsonElement? VirtualPort)
{
    public static SerialPortConfiguration Parse(JsonElement settings)
    {
        if (settings.ValueKind != JsonValueKind.Object)
        {
            throw new ArgumentException("Serial transport settings must be a JSON object.", nameof(settings));
        }

        string modeText = ReadString(settings, "portMode", "physical");
        SerialPortMode mode = modeText.ToLowerInvariant() switch
        {
            "physical" => SerialPortMode.Physical,
            "virtual" => SerialPortMode.Virtual,
            _ => throw new ArgumentException("Serial portMode must be 'physical' or 'virtual'.", nameof(settings))
        };
        string? portName = ReadOptionalString(settings, "portName");
        if (mode == SerialPortMode.Physical && string.IsNullOrWhiteSpace(portName))
        {
            throw new ArgumentException("Physical serial mode requires a non-empty portName.", nameof(settings));
        }

        JsonElement? virtualPort = null;
        if (mode == SerialPortMode.Virtual)
        {
            if (!settings.TryGetProperty("virtualPort", out JsonElement virtualValue) || virtualValue.ValueKind != JsonValueKind.Object)
            {
                throw new ArgumentException("Virtual serial mode requires a virtualPort provider selection.", nameof(settings));
            }

            virtualPort = virtualValue.Clone();
            if (!virtualValue.TryGetProperty("plugin", out JsonElement providerId) || providerId.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(providerId.GetString()))
            {
                throw new ArgumentException("virtualPort.plugin must select a provider or 'auto'.", nameof(settings));
            }
        }

        int baudRate = ReadInt(settings, "baudRate", 9600, 1, 12_000_000);
        int dataBits = ReadInt(settings, "dataBits", 8, 5, 8);
        Parity parity = ReadEnum(settings, "parity", Parity.None);
        StopBits stopBits = ReadEnum(settings, "stopBits", StopBits.One);
        if (stopBits == StopBits.None)
        {
            throw new ArgumentException("Serial stopBits must be One, OnePointFive, or Two.", nameof(settings));
        }

        Handshake handshake = ReadEnum(settings, "handshake", Handshake.None);
        bool? rts = ReadOptionalBoolean(settings, "rtsEnable");
        if (handshake is Handshake.RequestToSend or Handshake.RequestToSendXOnXOff && rts is not null)
        {
            throw new ArgumentException("rtsEnable cannot be set when handshake controls RTS.", nameof(settings));
        }

        return new SerialPortConfiguration(
            mode, portName, baudRate, dataBits, parity, stopBits, handshake,
            ReadBoolean(settings, "dtrEnable", false), rts,
            ReadInt(settings, "readTimeoutMs", 0, 0, 600_000),
            ReadInt(settings, "writeTimeoutMs", 0, 0, 600_000),
            ReadInt(settings, "readBufferSize", 4096, 1, 65_536),
            ReadInt(settings, "maximumWriteBytes", 1024 * 1024, 1, 64 * 1024 * 1024),
            ReadInt(settings, "queueCapacity", 64, 1, 8192), virtualPort);
    }

    private static string ReadString(JsonElement element, string name, string fallback)
    {
        if (!element.TryGetProperty(name, out JsonElement value))
        {
            return fallback;
        }

        return value.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(value.GetString())
            ? value.GetString()!
            : throw new ArgumentException($"Serial setting '{name}' must be a non-empty string.");
    }
    private static string? ReadOptionalString(JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out JsonElement value))
        {
            return null;
        }

        return value.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(value.GetString())
            ? value.GetString()
            : throw new ArgumentException($"Serial setting '{name}' must be a non-empty string.");
    }
    private static int ReadInt(JsonElement element, string name, int fallback, int minimum, int maximum)
    {
        if (!element.TryGetProperty(name, out JsonElement value))
        {
            return fallback;
        }

        if (value.ValueKind != JsonValueKind.Number || !value.TryGetInt32(out int result) || result < minimum || result > maximum)
        {
            throw new ArgumentOutOfRangeException(name, $"Serial setting '{name}' must be between {minimum} and {maximum}.");
        }

        return result;
    }
    private static bool ReadBoolean(JsonElement element, string name, bool fallback)
    {
        return ReadOptionalBoolean(element, name) ?? fallback;
    }

    private static bool? ReadOptionalBoolean(JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out JsonElement value))
        {
            return null;
        }

        return value.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            _ => throw new ArgumentException($"Serial setting '{name}' must be a boolean.")
        };
    }
    private static TEnum ReadEnum<TEnum>(JsonElement element, string name, TEnum fallback) where TEnum : struct, Enum
    {
        if (!element.TryGetProperty(name, out JsonElement value))
        {
            return fallback;
        }

        if (value.ValueKind != JsonValueKind.String || !Enum.TryParse<TEnum>(value.GetString(), true, out TEnum parsed) || !Enum.IsDefined(parsed))
        {
            throw new ArgumentException($"Serial setting '{name}' is not a supported {typeof(TEnum).Name} value.");
        }

        return parsed;
    }
}
