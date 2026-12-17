// -----------------------------------------------------------------------
//  <copyright file="RecordingReader.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Collections.Immutable;

namespace SimuKit.Recording;

/// <summary>Validates and imports bounded version 1 JSONL captures.</summary>
public static class RecordingReader
{
    private static readonly JsonSerializerOptions JsonOptions = new() { Converters = { new JsonStringEnumConverter() } };
    /// <summary>Loads and validates a capture stream.</summary>
    public static async ValueTask<RecordingLoadResult> LoadAsync(Stream stream, long maximumBytes = 134_217_728, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (maximumBytes is < 1024 or > 536_870_912) throw new ArgumentOutOfRangeException(nameof(maximumBytes));
        using MemoryStream buffer = new();
        byte[] chunk = new byte[8192];
        while (true)
        {
            int read = await stream.ReadAsync(chunk, cancellationToken).ConfigureAwait(false);
            if (read == 0) break;
            if (buffer.Length + read > maximumBytes) return Failure("CAPTURE_TOO_LARGE", "Capture exceeds the import size limit.", 0);
            await buffer.WriteAsync(chunk.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
        }
        byte[] bytes = buffer.ToArray();
        string text;
        try { text = new UTF8Encoding(false, true).GetString(bytes); }
        catch (DecoderFallbackException) { return Failure("CAPTURE_ENCODING", "Capture is not valid UTF-8.", 0); }
        string[] lines = text.Split('\n');
        if (lines.Length < 3 || lines[^1].Length != 0) return Failure("CAPTURE_TRUNCATED", "Capture is incomplete.", lines.Length);
        try
        {
            using JsonDocument headerJson = JsonDocument.Parse(lines[0], new JsonDocumentOptions { MaxDepth = 16 });
            RejectDuplicateKeys(headerJson.RootElement);
            JsonObject headerNode = JsonNode.Parse(lines[0]) as JsonObject ?? throw new JsonException("Capture header must be an object.");
            JsonNode? canonicalSimulatorId = headerNode["SimulatorId"]?.DeepClone() ?? headerNode["simulatorId"]?.DeepClone();
            JsonNode? legacyDeviceId = headerNode["DeviceId"]?.DeepClone() ?? headerNode["deviceId"]?.DeepClone();
            bool hasSimulatorId = headerNode.ContainsKey("SimulatorId") || headerNode.ContainsKey("simulatorId");
            bool hasLegacyDeviceId = headerNode.ContainsKey("DeviceId") || headerNode.ContainsKey("deviceId");
            if (hasSimulatorId && hasLegacyDeviceId && !JsonNode.DeepEquals(canonicalSimulatorId, legacyDeviceId))
                return Failure("CAPTURE_SCHEMA", "Capture header contains conflicting 'simulatorId' and legacy 'deviceId' values.", 1);
            if (hasSimulatorId || hasLegacyDeviceId)
            {
                headerNode["SimulatorId"] = canonicalSimulatorId ?? legacyDeviceId;
                headerNode.Remove("simulatorId");
                headerNode.Remove("DeviceId");
                headerNode.Remove("deviceId");
            }
            RecordingHeader? header = JsonSerializer.Deserialize<RecordingHeader>(headerNode.ToJsonString(), JsonOptions);
            if (header is null || header.RecordType != "header" || header.SchemaVersion != "1.0" || string.IsNullOrWhiteSpace(header.CaptureId) || header.CaptureId.Length > 64 || string.IsNullOrWhiteSpace(header.TransportId) || header.TransportId.Length > 64) return Failure("CAPTURE_SCHEMA", "Unsupported or invalid capture header.", 1);
            if (header.PayloadMode is not ("raw" or "sanitized")) return Failure("CAPTURE_SCHEMA", "Capture payload mode is invalid.", 1);
            List<RecordingRecord> records = new();
            using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            long dataBytes = 0;
            for (int i = 1; i < lines.Length - 2; i++)
            {
                byte[] line = Encoding.UTF8.GetBytes(lines[i]);
                using JsonDocument json = JsonDocument.Parse(line, new JsonDocumentOptions { MaxDepth = 16, CommentHandling = JsonCommentHandling.Disallow });
                RejectDuplicateKeys(json.RootElement);
                RecordingRecord? item = JsonSerializer.Deserialize<RecordingRecord>(line, JsonOptions);
                if (item is null || item.RecordType != "record" || item.Sequence != records.Count + 1 || item.DeltaTicks < 0 || string.IsNullOrWhiteSpace(item.ConnectionId) || item.ConnectionId.Length > 128 || item.CorrelationId is { Length: > 128 })
                    return Failure("CAPTURE_RECORD", "Capture record is invalid.", i + 1);
                if (item.PayloadLength is < 0 or > 1_048_576 || !Enum.IsDefined(item.Direction)) return Failure("CAPTURE_RECORD", "Capture record fields exceed their bounds.", i + 1);
                if (item.Redacted != (item.PayloadBase64 is null)) return Failure("CAPTURE_REDACTION", "Capture redaction metadata is inconsistent.", i + 1);
                if ((header.PayloadMode == "sanitized") != item.Redacted) return Failure("CAPTURE_REDACTION", "Capture payload mode does not match record redaction.", i + 1);
                if (item.PayloadBase64 is not null)
                {
                    byte[] payload;
                    try { payload = Convert.FromBase64String(item.PayloadBase64); }
                    catch (FormatException) { return Failure("CAPTURE_PAYLOAD", "Capture payload encoding is invalid.", i + 1); }
                    if (payload.Length != item.PayloadLength || payload.Length > 1_048_576) return Failure("CAPTURE_PAYLOAD", "Capture payload length is invalid.", i + 1);
                }
                dataBytes += item.PayloadLength;
                records.Add(item);
                hash.AppendData(line);
                hash.AppendData("\n"u8);
            }
            using JsonDocument footerJson = JsonDocument.Parse(lines[^2], new JsonDocumentOptions { MaxDepth = 16 });
            RejectDuplicateKeys(footerJson.RootElement);
            RecordingFooter? footer = JsonSerializer.Deserialize<RecordingFooter>(lines[^2], JsonOptions);
            string digest = Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();
            if (footer is null || footer.RecordType != "footer" || !footer.Complete || footer.RecordCount != records.Count || footer.DataBytes != dataBytes || !CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(digest), Encoding.ASCII.GetBytes(footer.Sha256)))
                return Failure("CAPTURE_CHECKSUM", "Capture footer, count, or checksum is invalid.", lines.Length - 1);
            return new RecordingLoadResult(new RecordingDocument(header, records.ToImmutableArray(), footer), ImmutableArray<RecordingDiagnostic>.Empty);
        }
        catch (JsonException) { return Failure("CAPTURE_JSON", "Capture contains invalid JSON.", 0); }
        catch (InvalidOperationException) { return Failure("CAPTURE_JSON", "Capture structure is invalid.", 0); }
    }

    private static void RejectDuplicateKeys(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            HashSet<string> keys = new(StringComparer.Ordinal);
            foreach (JsonProperty property in element.EnumerateObject())
            {
                if (!keys.Add(property.Name)) throw new InvalidOperationException();
                RejectDuplicateKeys(property.Value);
            }
        }
        else if (element.ValueKind == JsonValueKind.Array) foreach (JsonElement child in element.EnumerateArray()) RejectDuplicateKeys(child);
    }

    private static RecordingLoadResult Failure(string code, string message, int line) => new(null, ImmutableArray.Create(new RecordingDiagnostic(code, message, line)));
}
