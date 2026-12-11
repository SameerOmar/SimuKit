using System.Collections.Immutable;
using System.Text;
using SimuKit.Studio.Core;
using SimuKit.Studio.ViewModels;
using SimuKit.Scenarios;
using Xunit;

namespace SimuKit.Studio.Tests;

/// <summary>Validates bounded report import/export behavior and safe data handling.</summary>
public sealed class StudioReportServiceTests
{
    private readonly StudioReportService _service = new();

    /// <summary>Round-trips cases and labels imported reports as inert data.</summary>
    [Fact]
    public void JsonRoundTripPreservesCasesAndImportIsMarkedAsData()
    {
        StudioTestReport source = Report([new("assert response", "Failed", 12.5, "ASSERT_MISMATCH", "No match", "200", "404")]);

        StudioTestReport imported = _service.Import(Encoding.UTF8.GetBytes(_service.ExportJson(source)), "json");

        Assert.Equal("imported-simukit-json", imported.Source);
        Assert.Equal("studio-scenario", imported.OriginalSource);
        Assert.Equal("assert response", Assert.Single(imported.Cases).Name);
        Assert.Equal("No match", imported.Cases[0].FailureMessage);
    }

    /// <summary>Escapes report-provided text in standalone HTML output.</summary>
    [Fact]
    public void HtmlExportEscapesImportedContent()
    {
        StudioTestReport report = Report([new("<script>alert(1)</script>", "Failed", null, null, "<img src=x>", null, null)]);

        string html = _service.ExportHtml(report);

        Assert.DoesNotContain("<script>", html, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("&lt;script&gt;", html, StringComparison.Ordinal);
        Assert.Contains("&lt;img", html, StringComparison.Ordinal);
    }

    /// <summary>Maps JUnit result elements and rejects document type declarations.</summary>
    [Fact]
    public void JunitImportMapsFailureAndSkippedCasesAndRejectsDtd()
    {
        const string xml = """
            <testsuite name="external"><testcase name="ok" time="0.2"/><testcase name="broken"><failure type="AssertionError" message="bad &amp; wrong">detail</failure></testcase><testcase name="later"><skipped/></testcase></testsuite>
            """;

        StudioTestReport report = _service.Import(Encoding.UTF8.GetBytes(xml), "xml");

        Assert.Equal(["Passed", "Failed", "Skipped"], report.Cases.Select(testCase => testCase.Status));
        Assert.Equal(200, report.Cases[0].DurationMilliseconds);
        Assert.Contains("bad & wrong", report.Cases[1].FailureMessage);
        Assert.ThrowsAny<System.Xml.XmlException>(() => _service.Import(Encoding.UTF8.GetBytes("<!DOCTYPE x [<!ENTITY secret SYSTEM 'file:///not-allowed'>]><testsuite>&secret;</testsuite>"), "xml"));
    }

    /// <summary>Emits accurate JUnit failure and skipped counts.</summary>
    [Fact]
    public void JunitExportReportsFailureAndSkippedCounts()
    {
        StudioTestReport report = Report([
            new("fails", "Failed", 1000, "E", "details", null, null),
            new("skips", "Skipped", 500, null, null, null, null)]);

        string xml = _service.ExportJUnit(report);

        Assert.Contains("failures=\"1\"", xml, StringComparison.Ordinal);
        Assert.Contains("skipped=\"1\"", xml, StringComparison.Ordinal);
        Assert.Contains("<failure", xml, StringComparison.Ordinal);
        Assert.Contains("<skipped", xml, StringComparison.Ordinal);
    }

    /// <summary>Converts local scenario step outcomes without exporting runtime variable values.</summary>
    [Fact]
    public void ScenarioReportContainsStepOutcomesAndOmitsVariableValues()
    {
        using System.Text.Json.JsonDocument variable = System.Text.Json.JsonDocument.Parse("\"sensitive-value\"");
        DateTimeOffset start = DateTimeOffset.UnixEpoch;
        ScenarioRunReport scenario = new("scenario-a", ScenarioRunStatus.Failed, start, start.AddSeconds(1),
            [new(1, "root", "step-a", "assert.response", ScenarioStepStatus.TimedOut, start, start.AddMilliseconds(250), "ASSERT_TIMEOUT")],
            ImmutableDictionary<string, System.Text.Json.JsonElement>.Empty.Add("secret", variable.RootElement.Clone()),
            3, 8, 1, "ASSERT_TIMEOUT");
        string json = System.Text.Json.JsonSerializer.Serialize(scenario, new System.Text.Json.JsonSerializerOptions { PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase });

        StudioTestReport report = _service.CreateScenarioReport(json);

        StudioReportCase testCase = Assert.Single(report.Cases);
        Assert.Equal("TimedOut", testCase.Status);
        Assert.Equal(250, testCase.DurationMilliseconds);
        Assert.DoesNotContain("sensitive-value", _service.ExportJson(report), StringComparison.Ordinal);
    }

    /// <summary>Rejects duplicate JSON keys and reports beyond the import size limit.</summary>
    [Fact]
    public void ImportRejectsDuplicatePropertiesAndOversizedContent()
    {
        Assert.Throws<InvalidDataException>(() => _service.Import(Encoding.UTF8.GetBytes("""{"schemaVersion":"1.0","schemaVersion":"1.0"}"""), "json"));
        Assert.Throws<InvalidDataException>(() => _service.Import(new byte[10 * 1024 * 1024 + 1], "json"));
    }

    /// <summary>Replaces an existing export through the atomic UTF-8 write path.</summary>
    [Fact]
    public async Task AtomicExportWritesUtf8AndReplacesExistingFile()
    {
        string directory = Path.Combine(Path.GetTempPath(), $"simukit-reports-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, "report.json");
        try
        {
            await File.WriteAllTextAsync(path, "old");
            await _service.WriteAtomicAsync(path, "{\"label\":\"café\"}");
            Assert.Equal("{\"label\":\"café\"}", await File.ReadAllTextAsync(path));
            Assert.Single(Directory.GetFiles(directory));
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    /// <summary>Exercises report import and export through the production workspace commands.</summary>
    [Fact]
    public async Task WorkspaceCommandsImportAndExportReportData()
    {
        string directory = Path.Combine(Path.GetTempPath(), $"simukit-report-commands-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        string importPath = Path.Combine(directory, "source.json");
        string exportPath = Path.Combine(directory, "export.json");
        await File.WriteAllTextAsync(importPath, _service.ExportJson(Report([new("case-a", "Passed", 8, null, null, null, null)])));
        DialogsStub dialogs = new() { ImportPath = importPath, ExportPath = exportPath };
        WorkspaceViewModel viewModel = new(null!, null!, null!, dialogs, null!);
        try
        {
            await viewModel.ImportTestReportCommand.ExecuteAsync(null);
            Assert.Equal("imported-simukit-json", Assert.Single(viewModel.TestReports).Source);
            Assert.Single(viewModel.VisibleReportCases);

            await viewModel.ExportTestReportCommand.ExecuteAsync(null);

            StudioTestReport exported = _service.Import(Encoding.UTF8.GetBytes(await File.ReadAllTextAsync(exportPath)), "json");
            Assert.Equal("case-a", Assert.Single(exported.Cases).Name);
            Assert.Contains("Exported", viewModel.Status, StringComparison.OrdinalIgnoreCase);

            dialogs.ExportPath = Path.Combine(directory, "export.html");
            viewModel.ReportExportFormat = "HTML";
            await viewModel.ExportTestReportCommand.ExecuteAsync(null);
            Assert.Contains("<!doctype html>", await File.ReadAllTextAsync(dialogs.ExportPath), StringComparison.OrdinalIgnoreCase);

            dialogs.ExportPath = Path.Combine(directory, "export.xml");
            viewModel.ReportExportFormat = "JUnit XML";
            await viewModel.ExportTestReportCommand.ExecuteAsync(null);
            string junit = await File.ReadAllTextAsync(dialogs.ExportPath);
            Assert.Contains("<testcase", junit, StringComparison.Ordinal);
            Assert.Contains("case-a", junit, StringComparison.Ordinal);
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    private static StudioTestReport Report(ImmutableArray<StudioReportCase> cases) => new(
        "1.0", Guid.NewGuid().ToString("N"), "studio-scenario", DateTimeOffset.UnixEpoch, "Failed", null, null,
        [], cases, ImmutableDictionary<string, int>.Empty, 0, null, null, "ASSERT_MISMATCH");

    private sealed class DialogsStub : IStudioDialogs
    {
        public string? ImportPath { get; init; }
        public string? ExportPath { get; set; }
        public string? OpenWorkspace(string? initialDirectory) => null;
        public string? SaveWorkspace(string? initialDirectory) => null;
        public string? SelectDirectory(string? initialDirectory) => null;
        public string? OpenSchema(string workspaceRoot) => null;
        public string? SelectPluginDirectory(string? initialDirectory) => null;
        public bool ConfirmPluginTrust(string directory, IReadOnlyList<string> pluginIds) => false;
        public bool ConfirmSerialEndpointAccess(string portName) => false;
        public bool ConfirmDeleteOwnedVirtualPair(string clientPort, string simulatorPort) => false;
        public string? OpenScenario(string workspaceRoot) => null;
        public string? OpenTestReport(string? initialDirectory) => ImportPath;
        public string? SaveTestReport(string? initialDirectory, string format) => ExportPath;
    }
}
