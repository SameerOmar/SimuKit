// -----------------------------------------------------------------------
//  <copyright file="StudioSerialDiagnosticsService.cs" company="Excerya">
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.IO.Ports;
using System.Text.Json;

namespace SimuKit.Studio.Core;

/// <summary>Performs explicit, temporary serial endpoint diagnostics for Studio.</summary>
public sealed class StudioSerialDiagnosticsService : IStudioSerialDiagnosticsService
{
    /// <inheritdoc />
    public Task<IReadOnlyList<string>> GetPhysicalPortsAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.Run<IReadOnlyList<string>>(() => SerialPort.GetPortNames()
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
            .ToArray(), cancellationToken);
    }

    /// <inheritdoc />
    public async Task<SerialOpenDiagnostic> TestOpenAsync(string portName, JsonElement settings, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(portName);
        if (settings.ValueKind != JsonValueKind.Object)
            throw new ArgumentException("Serial settings must be a JSON object.", nameof(settings));

        using SerialPort port = CreatePort(portName, settings);
        using CancellationTokenRegistration cancellation = cancellationToken.Register(static state =>
        {
            try { ((SerialPort)state!).Close(); }
            catch (ObjectDisposedException) { }
            catch (InvalidOperationException) { }
        }, port);
        try
        {
            await Task.Run(() =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                port.Open();
            }, CancellationToken.None).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            return new SerialOpenDiagnostic(portName, true, "The endpoint opened successfully and was closed immediately. Bidirectional communication was not tested.");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
        {
            if (cancellationToken.IsCancellationRequested) throw new OperationCanceledException(cancellationToken);
            return new SerialOpenDiagnostic(portName, false, $"Open failed: {exception.Message}");
        }
    }

    private static SerialPort CreatePort(string portName, JsonElement settings)
    {
        int baudRate = GetInt(settings, "baudRate", 9600);
        int dataBits = GetInt(settings, "dataBits", 8);
        Parity parity = GetEnum(settings, "parity", Parity.None);
        StopBits stopBits = GetEnum(settings, "stopBits", StopBits.One);
        Handshake handshake = GetEnum(settings, "handshake", Handshake.None);
        return new SerialPort(portName, baudRate, parity, dataBits, stopBits)
        {
            Handshake = handshake,
            DtrEnable = GetBool(settings, "dtrEnable", false),
            RtsEnable = GetBool(settings, "rtsEnable", false),
            ReadTimeout = 500,
            WriteTimeout = 500
        };
    }

    private static int GetInt(JsonElement settings, string name, int fallback) =>
        settings.TryGetProperty(name, out JsonElement value) && value.TryGetInt32(out int result) ? result : fallback;

    private static bool GetBool(JsonElement settings, string name, bool fallback) =>
        settings.TryGetProperty(name, out JsonElement value) && value.ValueKind is JsonValueKind.True or JsonValueKind.False
            ? value.GetBoolean() : fallback;

    private static TEnum GetEnum<TEnum>(JsonElement settings, string name, TEnum fallback) where TEnum : struct, Enum =>
        settings.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String &&
        Enum.TryParse(value.GetString(), ignoreCase: true, out TEnum result) && Enum.IsDefined(result) ? result : fallback;
}
