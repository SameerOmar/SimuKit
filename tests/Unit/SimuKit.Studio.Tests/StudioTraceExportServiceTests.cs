using SimuKit.Studio.Core;
using Xunit;

namespace SimuKit.Studio.Tests;

/// <summary>Verifies bounded and payload-free trace export formats.</summary>
public sealed class StudioTraceExportServiceTests
{
    /// <summary>Serializes trace metadata to the three supported text formats.</summary>
    [Fact]
    public void ExportsMetadataAsJsonCsvAndPlainText()
    {
        StudioTraceExportService service = new();
        StudioTraceSnapshot[] rows = [new(7, DateTimeOffset.UnixEpoch, "Simulator,\"a\"", "TransportReceived", "corr-1", 4, null)];

        string json = service.ExportJson(rows, Guid.Empty, DateTimeOffset.UnixEpoch);
        string csv = service.ExportCsv(rows, Guid.Empty);
        string text = service.ExportPlainText(rows, Guid.Empty);

        Assert.Contains("metadata-only", json, StringComparison.Ordinal);
        using (System.Text.Json.JsonDocument parsed = System.Text.Json.JsonDocument.Parse(json))
            Assert.Equal("Simulator,\"a\"", parsed.RootElement.GetProperty("records")[0].GetProperty("SimulatorId").GetString());
        Assert.Contains("\"Simulator,\"\"a\"\"\"", csv, StringComparison.Ordinal);
        Assert.Contains("Receive", csv, StringComparison.Ordinal);
        Assert.Contains("bytes=4", text, StringComparison.Ordinal);
        Assert.DoesNotContain("hex", text, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Writes a complete export atomically and validates an empty path.</summary>
    [Fact]
    public async Task WritesAtomicallyAndRejectsInvalidDestination()
    {
        StudioTraceExportService service = new();
        string directory = Path.Combine(Path.GetTempPath(), "simukit-trace-" + Guid.NewGuid().ToString("N"));
        string path = Path.Combine(directory, "trace.json");
        try
        {
            await service.WriteAtomicAsync(path, "safe");
            Assert.Equal("safe", await File.ReadAllTextAsync(path));
            await Assert.ThrowsAsync<ArgumentException>(() => service.WriteAtomicAsync(" ", "x"));
        }
        finally
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
        }
    }
}
