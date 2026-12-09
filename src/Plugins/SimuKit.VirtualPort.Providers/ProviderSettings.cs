// -----------------------------------------------------------------------
//  <copyright file="ProviderSettings.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Text.Json;

namespace SimuKit.VirtualPort.Providers;

internal sealed record ProviderProcessSettings(string ExecutablePath, int OperationTimeoutMilliseconds)
{
    public static ProviderProcessSettings ParseProcessSettings(JsonElement settings, string name, bool allowPathDefault)
    {
        if (settings.ValueKind != JsonValueKind.Object)
        {
            throw new ArgumentException($"{name} settings must be an object.", nameof(settings));
        }

        string[] allowed = new[] { "executablePath", "operationTimeoutMs" };
        if (settings.EnumerateObject().Any(property => !allowed.Contains(property.Name, StringComparer.Ordinal)))
        {
            throw new ArgumentException($"{name} settings contain an unsupported property.", nameof(settings));
        }

        string? configuredPath = null;
        if (settings.TryGetProperty("executablePath", out JsonElement path))
        {
            if (path.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(path.GetString()))
            {
                throw new ArgumentException($"{name}.executablePath must be a non-empty absolute path.", nameof(settings));
            }

            configuredPath = path.GetString();
        }

        int timeout = 15_000;
        if (settings.TryGetProperty("operationTimeoutMs", out JsonElement configuredTimeout) &&
            (configuredTimeout.ValueKind != JsonValueKind.Number || !configuredTimeout.TryGetInt32(out timeout) || timeout is < 100 or > 120_000))
        {
            throw new ArgumentOutOfRangeException(nameof(settings), $"{name}.operationTimeoutMs must be between 100 and 120000.");
        }

        string? executable = configuredPath ?? (allowPathDefault ? GetSerialLoomDefaultPath() : null);
        if (executable is null || !Path.IsPathFullyQualified(executable))
        {
            throw new ArgumentException($"{name} requires an absolute executablePath.", nameof(settings));
        }

        executable = Path.GetFullPath(executable);
        return new ProviderProcessSettings(executable, timeout);
    }

    public static void RequireEmptyObject(JsonElement settings, string name)
    {
        if (settings.ValueKind != JsonValueKind.Object || settings.EnumerateObject().Any())
        {
            throw new ArgumentException($"{name} has no provider-specific settings; port names are supplied by VirtualSerialPortOptions.", nameof(settings));
        }
    }

    private static string? GetSerialLoomDefaultPath()
    {
        if (!OperatingSystem.IsWindows())
        {
            return null;
        }

        string programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        return string.IsNullOrWhiteSpace(programFiles) ? null : Path.Combine(programFiles, "SerialLoom", "serialloom-cli.exe");
    }
}
