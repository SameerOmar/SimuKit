// -----------------------------------------------------------------------
//  <copyright file="StudioTraceExportService.cs" company="Excerya">
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Globalization;
using System.Text;
using System.Text.Json;

namespace SimuKit.Studio.Core;

/// <summary>Exports bounded, payload-free Studio trace snapshots as JSON, CSV, or plain text.</summary>
public sealed class StudioTraceExportService
{
    private const int MaximumRecords = 20_000;
    private const int MaximumOutputBytes = 10 * 1024 * 1024;
    private const int MaximumFieldCharacters = 4_096;

    /// <summary>Serializes trace metadata and session provenance as versioned JSON.</summary>
    public string ExportJson(IReadOnlyList<StudioTraceSnapshot> records, Guid? sessionId, DateTimeOffset exportedAt)
    {
        Validate(records);
        return JsonSerializer.Serialize(new
        {
            schemaVersion = "1.0",
            sessionId = sessionId?.ToString("D"),
            exportedAt,
            payloadMode = "metadata-only",
            recordCount = records.Count,
            records
        }, new JsonSerializerOptions { WriteIndented = true, MaxDepth = 16 });
    }

    /// <summary>Writes trace metadata as RFC 4180-compatible comma-separated records.</summary>
    public string ExportCsv(IReadOnlyList<StudioTraceSnapshot> records, Guid? sessionId)
    {
        Validate(records);
        StringBuilder csv = new();
        csv.AppendLine("SessionId,Sequence,Timestamp,SimulatorId,Direction,Kind,CorrelationId,PayloadLength,DiagnosticCode");
        string session = sessionId?.ToString("D") ?? string.Empty;
        foreach (StudioTraceSnapshot record in records)
        {
            csv.Append(Csv(session)).Append(',')
                .Append(record.Sequence.ToString(CultureInfo.InvariantCulture)).Append(',')
                .Append(Csv(record.Timestamp.ToString("O", CultureInfo.InvariantCulture))).Append(',')
                .Append(Csv(record.SimulatorId ?? string.Empty)).Append(',')
                .Append(Csv(record.Direction)).Append(',')
                .Append(Csv(record.Kind)).Append(',')
                .Append(Csv(record.CorrelationId ?? string.Empty)).Append(',')
                .Append(record.PayloadLength.ToString(CultureInfo.InvariantCulture)).Append(',')
                .Append(Csv(record.DiagnosticCode ?? string.Empty)).AppendLine();
        }
        return csv.ToString();
    }

    /// <summary>Writes one readable, payload-free metadata line per trace record.</summary>
    public string ExportPlainText(IReadOnlyList<StudioTraceSnapshot> records, Guid? sessionId)
    {
        Validate(records);
        StringBuilder text = new();
        text.Append("Session: ").AppendLine(sessionId?.ToString("D") ?? "unknown");
        text.AppendLine("Payload mode: metadata-only");
        foreach (StudioTraceSnapshot record in records)
        {
            text.Append(record.Timestamp.ToString("O", CultureInfo.InvariantCulture)).Append(" #")
                .Append(record.Sequence.ToString(CultureInfo.InvariantCulture)).Append(' ')
                .Append(record.Direction).Append(' ')
                .Append(record.SimulatorId ?? "(no simulator)").Append(' ')
                .Append(record.Kind).Append(" bytes=")
                .Append(record.PayloadLength.ToString(CultureInfo.InvariantCulture));
            if (!string.IsNullOrWhiteSpace(record.CorrelationId)) text.Append(" correlation=").Append(record.CorrelationId);
            if (!string.IsNullOrWhiteSpace(record.DiagnosticCode)) text.Append(" diagnostic=").Append(record.DiagnosticCode);
            text.AppendLine();
        }
        return text.ToString();
    }

    /// <summary>Atomically writes a bounded UTF-8 export without leaving partial destination files.</summary>
    public async Task WriteAtomicAsync(string path, string content, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(content);
        byte[] bytes = new UTF8Encoding(false, true).GetBytes(content);
        if (bytes.Length > MaximumOutputBytes) throw new InvalidDataException("Trace export exceeds the 10 MiB output limit.");
        string destination = Path.GetFullPath(path);
        string directory = Path.GetDirectoryName(destination) ?? throw new InvalidDataException("Trace export path has no parent directory.");
        Directory.CreateDirectory(directory);
        string temporary = Path.Combine(directory, $".{Path.GetFileName(destination)}.{Guid.NewGuid():N}.tmp");
        try
        {
            FileStream stream = new(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 8192, FileOptions.Asynchronous | FileOptions.WriteThrough);
            await using (stream.ConfigureAwait(false))
            {
                await stream.WriteAsync(bytes, cancellationToken).ConfigureAwait(false);
                await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
                stream.Flush(flushToDisk: true);
            }
            File.Move(temporary, destination, overwrite: true);
        }
        finally
        {
            try { if (File.Exists(temporary)) File.Delete(temporary); }
            catch (IOException) { }
        }
    }

    private static void Validate(IReadOnlyList<StudioTraceSnapshot> records)
    {
        ArgumentNullException.ThrowIfNull(records);
        if (records.Count > MaximumRecords) throw new InvalidDataException("Trace export exceeds the 20,000 record limit.");
        long estimatedMaximumBytes = 512;
        foreach (StudioTraceSnapshot record in records)
        {
            if (record is null || record.PayloadLength < 0) throw new InvalidDataException("Trace export contains an invalid record.");
            foreach (string? field in new[] { record.SimulatorId, record.Kind, record.CorrelationId, record.DiagnosticCode })
            {
                if (field is null) continue;
                if (field.Length > MaximumFieldCharacters) throw new InvalidDataException("Trace export contains a metadata field longer than 4,096 characters.");
                estimatedMaximumBytes = checked(estimatedMaximumBytes + (field.Length * 8L) + 128);
                if (estimatedMaximumBytes > MaximumOutputBytes) throw new InvalidDataException("Trace export may exceed the 10 MiB output limit.");
            }
        }
    }

    private static string Csv(string value) => value.IndexOfAny([',', '"', '\r', '\n']) < 0
        ? value
        : $"\"{value.Replace("\"", "\"\"", StringComparison.Ordinal)}\"";
}
