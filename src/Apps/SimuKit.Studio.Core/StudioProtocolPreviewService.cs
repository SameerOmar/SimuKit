using System.Collections.Immutable;
using System.Text;
using System.Text.Json;
using SimuKit.Abstractions.Models;
using SimuKit.Abstractions.Plugins;

namespace SimuKit.Studio.Core;

/// <summary>Runs sample protocol encoding and decoding through the host's registered adapter factories.</summary>
public sealed class StudioProtocolPreviewService(IExtensionResolver resolver, TimeProvider timeProvider)
{
    /// <summary>Describes currently registered protocol adapters for graphically selectable codecs.</summary>
    public IReadOnlyList<ExtensionDescriptor> ProtocolAdapters => resolver.Describe<IProtocolAdapter>();
    /// <summary>Describes currently registered framing adapters for graphically selectable framing.</summary>
    public IReadOnlyList<ExtensionDescriptor> FramingAdapters => resolver.Describe<IFramingAdapter>();
    /// <summary>Describes registered fault strategies for the graphical fault editor.</summary>
    public IReadOnlyList<ExtensionDescriptor> FaultStrategies => resolver.Describe<IFaultInjectionStrategy>();

    /// <summary>Encodes a JSON sample through the selected registered adapter and its profile settings.</summary>
    public StudioProtocolPreview Encode(string profileJson, string sampleJson)
    {
        ArgumentNullException.ThrowIfNull(profileJson);
        ArgumentNullException.ThrowIfNull(sampleJson);
        using JsonDocument profile = JsonDocument.Parse(profileJson);
        JsonElement protocol = GetObjectProperty(profile.RootElement, "protocol");
        string id = GetStringProperty(protocol, "plugin");
        JsonElement settings = GetOptionalObjectProperty(protocol, "settings");
        using JsonDocument sample = JsonDocument.Parse(sampleJson);
        if (sample.RootElement.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("Sample message must be a JSON object.");
        ExtensionContext context = new(resolver, timeProvider, static _ => { });
        IProtocolAdapter adapter = resolver.Create<IProtocolAdapter>(id, settings, context);
        ProtocolMessage message = new(id, "studio-preview", [], sample.RootElement.Clone(), ImmutableDictionary<string, string>.Empty);
        TransportEnvelope encoded = adapter.Encode(message, new ProtocolContext("studio-preview", settings));
        ProtocolDecodeResult decoded = adapter.Decode(encoded, new ProtocolContext("studio-preview", settings));
        string decodedJson = decoded.Status == ProtocolDecodeStatus.Valid && decoded.Message is not null
            ? JsonSerializer.Serialize(decoded.Message.Payload, new JsonSerializerOptions { WriteIndented = true })
            : decoded.ErrorCode ?? "Decode failed without a diagnostic code.";
        return new(Convert.ToHexString(encoded.Payload.AsSpan()), ToAscii(encoded.Payload.AsSpan()), decodedJson,
            decoded.Status == ProtocolDecodeStatus.Valid ? "Sample encoded and decoded with the registered adapter." : $"Encoded; decode returned {decoded.ErrorCode}.");
    }

    /// <summary>Decodes a space-separated or compact hexadecimal sample through its registered adapter.</summary>
    public StudioProtocolPreview Decode(string profileJson, string hexadecimal)
    {
        ArgumentNullException.ThrowIfNull(profileJson);
        ArgumentNullException.ThrowIfNull(hexadecimal);
        using JsonDocument profile = JsonDocument.Parse(profileJson);
        JsonElement protocol = GetObjectProperty(profile.RootElement, "protocol");
        string id = GetStringProperty(protocol, "plugin");
        JsonElement settings = GetOptionalObjectProperty(protocol, "settings");
        if (hexadecimal.Length > 2_097_152) throw new InvalidDataException("Sample exceeds the 1 MiB byte limit.");
        StringBuilder normalized = new(hexadecimal.Length);
        foreach (char value in hexadecimal)
        {
            if (char.IsWhiteSpace(value) || value is '-' or ':') continue;
            if (!Uri.IsHexDigit(value)) throw new InvalidDataException("Sample contains an invalid hexadecimal value.");
            normalized.Append(value);
        }
        string compact = normalized.ToString();
        if (compact.Length == 0 || compact.Length % 2 != 0 || compact.Length > 2_097_152)
            throw new InvalidDataException("Enter an even number of hexadecimal digits, up to 1 MiB of bytes.");
        byte[] bytes;
        try { bytes = Convert.FromHexString(compact); }
        catch (FormatException exception) { throw new InvalidDataException("Sample contains an invalid hexadecimal value.", exception); }
        ExtensionContext context = new(resolver, timeProvider, static _ => { });
        IProtocolAdapter adapter = resolver.Create<IProtocolAdapter>(id, settings, context);
        ProtocolDecodeResult result = adapter.Decode(new TransportEnvelope("studio-preview", bytes), new ProtocolContext("studio-preview", settings));
        string json = result.Status == ProtocolDecodeStatus.Valid && result.Message is not null
            ? JsonSerializer.Serialize(result.Message.Payload, new JsonSerializerOptions { WriteIndented = true })
            : result.ErrorCode ?? "Decode failed without a diagnostic code.";
        return new(Convert.ToHexString(bytes), ToAscii(bytes), json,
            result.Status == ProtocolDecodeStatus.Valid ? "Sample decoded with the registered adapter." : $"Adapter rejected sample ({result.ErrorCode}).");
    }

    private static JsonElement GetObjectProperty(JsonElement element, string name) =>
        element.TryGetProperty(name, out JsonElement property) && property.ValueKind == JsonValueKind.Object
            ? property : throw new InvalidDataException($"Profile is missing the '{name}' object.");

    private static JsonElement GetOptionalObjectProperty(JsonElement element, string name)
    {
        if (element.TryGetProperty(name, out JsonElement property) && property.ValueKind == JsonValueKind.Object) return property;
        using JsonDocument empty = JsonDocument.Parse("{}");
        return empty.RootElement.Clone();
    }

    private static string GetStringProperty(JsonElement element, string name) =>
        element.TryGetProperty(name, out JsonElement property) && property.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(property.GetString())
            ? property.GetString()! : throw new InvalidDataException($"Profile is missing the '{name}' string.");

    private static string ToAscii(ReadOnlySpan<byte> bytes)
    {
        StringBuilder output = new(bytes.Length);
        foreach (byte value in bytes) output.Append(value is >= 0x20 and <= 0x7E ? (char)value : '.');
        return output.ToString();
    }
}

/// <summary>Hex, ASCII and decoded representation produced by a protocol adapter preview.</summary>
public sealed record StudioProtocolPreview(string Hex, string Ascii, string DecodedJson, string Status);
