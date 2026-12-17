// -----------------------------------------------------------------------
//  <copyright file="StudioReportService.cs" company="Excerya">
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Xml;
using System.Xml.Linq;
using SimuKit.Scenarios;

namespace SimuKit.Studio.Core;

/// <summary>Imports and exports bounded, sanitized Studio reports in JSON, HTML, and JUnit XML.</summary>
public sealed class StudioReportService
{
    private const long MaximumReportBytes = 10 * 1024 * 1024;
    private const int MaximumCases = 20_000;
    private const int MaximumSimulators = 1_024;
    private const int MaximumTextLength = 4_096;
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        MaxDepth = 32,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true
    };

    /// <summary>Creates a report from the actual bounded runtime snapshot; no assertions are inferred.</summary>
    public StudioTestReport CreateRuntimeReport(StudioSessionSnapshot session, IEnumerable<StudioReportSimulator> simulators, DateTimeOffset createdAt)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(simulators);
        ImmutableDictionary<string, int> counts = session.Trace.GroupBy(record => record.Kind, StringComparer.Ordinal)
            .ToImmutableDictionary(group => group.Key, group => group.Count(), StringComparer.Ordinal);
        ImmutableArray<string> participation = session.Simulators.Select(simulator => simulator.Id).ToImmutableArray();
        ImmutableArray<StudioReportSimulator> participants = simulators.Where(simulator => participation.Contains(simulator.Id, StringComparer.Ordinal))
            .Take(MaximumSimulators).ToImmutableArray();
        return new StudioTestReport("1.0", Guid.NewGuid().ToString("N"), "studio-runtime", createdAt,
            $"Runtime snapshot: {session.Lifecycle}", null, session.SessionId.ToString("D"), participants, [], counts,
            Math.Max(0, session.DroppedTraceRecords), session.Trace.IsDefaultOrEmpty ? null : session.Trace[0].Sequence,
            session.Trace.IsDefaultOrEmpty ? null : session.Trace[^1].Sequence, null);
    }

    /// <summary>Converts a local ScenarioRunner result into a report without copying scenario variable values.</summary>
    public StudioTestReport CreateScenarioReport(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        using JsonDocument document = ParseBoundedJson(Encoding.UTF8.GetBytes(json));
        ScenarioRunReport source = JsonSerializer.Deserialize<ScenarioRunReport>(document.RootElement.GetRawText(), JsonOptions)
            ?? throw new InvalidDataException("Scenario report is empty.");
        return FromScenario(source, "studio-scenario");
    }

    /// <summary>Imports a SimuKit JSON or JUnit XML report as data.</summary>
    public async Task<StudioTestReport> ImportFileAsync(string path, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        FileInfo file = new(path);
        if (!file.Exists) throw new FileNotFoundException("Test report was not found.", path);
        if (file.Length > MaximumReportBytes) throw new InvalidDataException("Test report exceeds the 10 MiB import limit.");
        byte[] bytes = await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false);
        return Path.GetExtension(path).Equals(".xml", StringComparison.OrdinalIgnoreCase)
            ? ImportJUnit(bytes)
            : ImportJson(bytes);
    }

    /// <summary>Imports bounded report bytes as JSON or JUnit XML based on their root content.</summary>
    public StudioTestReport Import(ReadOnlySpan<byte> content, string format)
    {
        ArgumentNullException.ThrowIfNull(format);
        if (content.Length > MaximumReportBytes) throw new InvalidDataException("Test report exceeds the 10 MiB import limit.");
        return format.Equals("xml", StringComparison.OrdinalIgnoreCase) || format.Equals("junit", StringComparison.OrdinalIgnoreCase)
            ? ImportJUnit(content.ToArray())
            : ImportJson(content.ToArray());
    }

    /// <summary>Serializes a report in the versioned SimuKit JSON envelope.</summary>
    public string ExportJson(StudioTestReport report)
    {
        Validate(report);
        return JsonSerializer.Serialize(report, JsonOptions);
    }

    /// <summary>Produces a standalone HTML summary with all imported strings HTML-escaped.</summary>
    public string ExportHtml(StudioTestReport report)
    {
        Validate(report);
        StringBuilder html = new("<!doctype html><html lang=\"en\"><meta charset=\"utf-8\"><title>SimuKit test report</title><body>");
        html.Append("<h1>SimuKit test report</h1><dl><dt>Source</dt><dd>").Append(E(report.Source))
            .Append("</dd><dt>Outcome</dt><dd>").Append(E(report.Outcome)).Append("</dd><dt>Created</dt><dd>")
            .Append(E(report.CreatedAt.ToString("O", CultureInfo.InvariantCulture))).Append("</dd><dt>Session</dt><dd>")
            .Append(E(report.SessionId ?? "—")).Append("</dd><dt>Simulators</dt><dd>").Append(report.Simulators.Length)
            .Append("</dd><dt>Dropped trace records</dt><dd>").Append(report.DroppedTraceRecords).Append("</dd></dl>");
        html.Append("<h2>Simulator participation</h2><ul>");
        foreach (StudioReportSimulator simulator in report.Simulators) html.Append("<li>").Append(E(simulator.Name)).Append(" (").Append(E(simulator.Id)).Append(" — ").Append(E(simulator.Transport)).Append("</li>");
        html.Append("</ul><h2>Test cases</h2><table><thead><tr><th>Name</th><th>Status</th><th>Duration (ms)</th><th>Failure</th></tr></thead><tbody>");
        foreach (StudioReportCase testCase in report.Cases)
            html.Append("<tr><td>").Append(E(testCase.Name)).Append("</td><td>").Append(E(testCase.Status)).Append("</td><td>")
                .Append(testCase.DurationMilliseconds?.ToString("0.###", CultureInfo.InvariantCulture) ?? "—").Append("</td><td>")
                .Append(E(testCase.FailureMessage ?? testCase.FailureCode ?? "—")).Append("</td></tr>");
        html.Append("</tbody></table><h2>Trace counts</h2><ul>");
        foreach (KeyValuePair<string, int> item in report.TraceCounts.OrderBy(pair => pair.Key, StringComparer.Ordinal))
            html.Append("<li>").Append(E(item.Key)).Append(": ").Append(item.Value).Append("</li>");
        html.Append("</ul></body></html>");
        return html.ToString();
    }

    /// <summary>Exports report cases to JUnit XML. Trace-only runtime summaries produce an empty test suite.</summary>
    public string ExportJUnit(StudioTestReport report)
    {
        Validate(report);
        using StringWriter text = new(CultureInfo.InvariantCulture);
        using XmlWriter writer = XmlWriter.Create(text, new XmlWriterSettings { Indent = true, OmitXmlDeclaration = false, Encoding = new UTF8Encoding(false) });
        int failures = report.Cases.Count(testCase => testCase.Status is "Failed" or "TimedOut");
        int skipped = report.Cases.Count(testCase => testCase.Status is "Skipped" or "Cancelled");
        writer.WriteStartDocument();
        writer.WriteStartElement("testsuite");
        writer.WriteAttributeString("name", report.Source);
        writer.WriteAttributeString("tests", report.Cases.Length.ToString(CultureInfo.InvariantCulture));
        writer.WriteAttributeString("failures", failures.ToString(CultureInfo.InvariantCulture));
        writer.WriteAttributeString("skipped", skipped.ToString(CultureInfo.InvariantCulture));
        writer.WriteAttributeString("time", TotalDuration(report.Cases).ToString("0.###", CultureInfo.InvariantCulture));
        foreach (StudioReportCase testCase in report.Cases)
        {
            writer.WriteStartElement("testcase");
            writer.WriteAttributeString("classname", "SimuKit");
            writer.WriteAttributeString("name", Limit(testCase.Name, MaximumTextLength));
            writer.WriteAttributeString("time", ((testCase.DurationMilliseconds ?? 0) / 1000d).ToString("0.######", CultureInfo.InvariantCulture));
            if (testCase.Status is "Failed" or "TimedOut")
            {
                writer.WriteStartElement("failure");
                writer.WriteAttributeString("message", Limit(testCase.FailureCode ?? testCase.FailureMessage ?? "Test failed.", MaximumTextLength));
                writer.WriteString(Limit(testCase.FailureMessage ?? testCase.FailureCode ?? "Test failed.", MaximumTextLength));
                writer.WriteEndElement();
            }
            else if (testCase.Status is "Skipped" or "Cancelled")
            {
                writer.WriteStartElement("skipped");
                writer.WriteAttributeString("message", testCase.Status);
                writer.WriteEndElement();
            }
            writer.WriteEndElement();
        }
        writer.WriteEndElement();
        writer.WriteEndDocument();
        writer.Flush();
        return text.ToString();
    }

    /// <summary>Writes an exported report through a temporary sibling file and replaces the destination.</summary>
    public async Task WriteAtomicAsync(string path, string content, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(content);
        byte[] bytes = new UTF8Encoding(false, true).GetBytes(content);
        if (bytes.Length > MaximumReportBytes) throw new InvalidDataException("Exported test report exceeds the 10 MiB limit.");
        string destination = Path.GetFullPath(path);
        string directory = Path.GetDirectoryName(destination) ?? throw new InvalidDataException("Report export path has no parent directory.");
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

    private static StudioTestReport ImportJson(byte[] bytes)
    {
        using JsonDocument document = ParseBoundedJson(bytes);
        RejectDuplicateKeys(document.RootElement);
        if (document.RootElement.TryGetProperty("schemaVersion", out _) || document.RootElement.TryGetProperty("SchemaVersion", out _))
        {
            JsonObject report = JsonNode.Parse(document.RootElement.GetRawText()) as JsonObject
                ?? throw new InvalidDataException("SimuKit report must be a JSON object.");
            bool hasSimulators = report.ContainsKey("simulators");
            bool hasLegacyDevices = report.ContainsKey("devices");
            if (hasSimulators && hasLegacyDevices && !JsonNode.DeepEquals(report["simulators"], report["devices"]))
                throw new InvalidDataException("Report contains conflicting 'simulators' and legacy 'devices' fields.");
            if (hasLegacyDevices)
            {
                report["simulators"] ??= report["devices"]?.DeepClone();
                report.Remove("devices");
            }
            StudioTestReport imported = JsonSerializer.Deserialize<StudioTestReport>(report.ToJsonString(), JsonOptions)
                ?? throw new InvalidDataException("SimuKit report is empty.");
            Validate(imported);
            return imported with { Source = "imported-simukit-json", OriginalSource = imported.Source, ReportId = Guid.NewGuid().ToString("N") };
        }

        ScenarioRunReport scenario = JsonSerializer.Deserialize<ScenarioRunReport>(document.RootElement.GetRawText(), JsonOptions)
            ?? throw new InvalidDataException("JSON is not a supported SimuKit or scenario report.");
        return FromScenario(scenario, "imported-simukit-scenario-json");
    }

    private static StudioTestReport ImportJUnit(byte[] bytes)
    {
        if (bytes.Length > MaximumReportBytes) throw new InvalidDataException("JUnit report exceeds the 10 MiB import limit.");
        XmlReaderSettings settings = new() { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = MaximumReportBytes, MaxCharactersFromEntities = 0, IgnoreComments = true };
        XDocument document;
        using (MemoryStream stream = new(bytes, writable: false))
        using (XmlReader reader = XmlReader.Create(stream, settings)) document = XDocument.Load(reader, LoadOptions.None);
        XElement root = document.Root ?? throw new InvalidDataException("JUnit report has no root element.");
        if (root.Name.LocalName is not ("testsuite" or "testsuites")) throw new InvalidDataException("XML root must be testsuite or testsuites.");
        IEnumerable<XElement> cases = root.Descendants().Where(element => element.Name.LocalName == "testcase").Take(MaximumCases + 1);
        List<StudioReportCase> reportCases = [];
        foreach (XElement testCase in cases)
        {
            if (reportCases.Count >= MaximumCases) throw new InvalidDataException("JUnit report exceeds the 20,000 testcase limit.");
            string name = Limit((string?)testCase.Attribute("name") ?? "unnamed", MaximumTextLength);
            double? duration = double.TryParse((string?)testCase.Attribute("time"), NumberStyles.Float, CultureInfo.InvariantCulture, out double seconds) && double.IsFinite(seconds) && seconds is >= 0 and <= 86_400
                ? seconds * 1000 : null;
            XElement? failure = testCase.Elements().FirstOrDefault(element => element.Name.LocalName == "failure" || element.Name.LocalName == "error");
            XElement? skippedElement = testCase.Elements().FirstOrDefault(element => element.Name.LocalName == "skipped");
            string status = failure is not null ? "Failed" : skippedElement is not null ? "Skipped" : "Passed";
            reportCases.Add(new StudioReportCase(name, status, duration,
                failure is null ? null : Limit((string?)failure.Attribute("type") ?? "JUNIT_FAILURE", 256),
                failure is null ? null : Limit(((string?)failure.Attribute("message") ?? failure.Value).Trim(), MaximumTextLength), null, null));
        }

        string suiteName = Limit((string?)root.Attribute("name") ?? "JUnit report", 256);
        StudioTestReport imported = new("1.0", Guid.NewGuid().ToString("N"), "external-junit-xml", DateTimeOffset.UtcNow,
            $"Imported JUnit report: {suiteName}", null, null, [], reportCases.ToImmutableArray(),
            ImmutableDictionary<string, int>.Empty.WithComparers(StringComparer.Ordinal), 0, null, null, null);
        Validate(imported);
        return imported;
    }

    private static StudioTestReport FromScenario(ScenarioRunReport scenario, string source)
    {
        if (scenario.Steps.Length > MaximumCases) throw new InvalidDataException("Scenario report exceeds the testcase limit.");
        ImmutableArray<StudioReportCase> cases = scenario.Steps.Select(step => new StudioReportCase(
            $"{step.Path}/{step.StepId}", step.Status switch
            {
                ScenarioStepStatus.Succeeded => "Passed",
                ScenarioStepStatus.Skipped => "Skipped",
                ScenarioStepStatus.Cancelled => "Cancelled",
                ScenarioStepStatus.TimedOut => "TimedOut",
                _ => "Failed"
            }, Math.Max(0, (step.CompletedAt - step.StartedAt).TotalMilliseconds), step.FailureCode, null, null, null)).ToImmutableArray();
        ValidateText(scenario.ScenarioId, "scenario ID", 256);
        return new StudioTestReport("1.0", Guid.NewGuid().ToString("N"), source, scenario.CompletedAt, scenario.Status.ToString(), null,
            null, [], cases, ImmutableDictionary<string, int>.Empty.WithComparers(StringComparer.Ordinal),
            (int)Math.Clamp(scenario.DroppedTraceRecords, 0, int.MaxValue), scenario.TraceStartSequence, scenario.TraceEndSequence, scenario.FailureCode);
    }

    private static JsonDocument ParseBoundedJson(byte[] bytes)
    {
        if (bytes.Length > MaximumReportBytes) throw new InvalidDataException("Test report exceeds the 10 MiB import limit.");
        try { return JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 32, CommentHandling = JsonCommentHandling.Disallow, AllowTrailingCommas = false }); }
        catch (JsonException exception) { throw new InvalidDataException("Report JSON is malformed.", exception); }
    }

    private static void Validate(StudioTestReport report)
    {
        ArgumentNullException.ThrowIfNull(report);
        if (report.SchemaVersion != "1.0") throw new InvalidDataException("Unsupported SimuKit report schema version.");
        ValidateText(report.ReportId, "report ID", 128);
        ValidateText(report.Source, "report source", 128);
        ValidateText(report.Outcome, "report outcome", MaximumTextLength);
        if (report.Cases.IsDefault || report.Cases.Length > MaximumCases || report.Simulators.IsDefault || report.Simulators.Length > MaximumSimulators)
            throw new InvalidDataException("Report exceeds the supported case or simulator count.");
        if (report.TraceCounts is null || report.TraceCounts.Count > 4_096 || report.DroppedTraceRecords < 0) throw new InvalidDataException("Report trace summary exceeds supported bounds.");
        foreach (StudioReportCase testCase in report.Cases)
        {
            if (testCase is null) throw new InvalidDataException("Report contains an empty testcase.");
            ValidateText(testCase.Name, "testcase name", MaximumTextLength);
            if (testCase.Status is not ("Passed" or "Failed" or "Skipped" or "Cancelled" or "TimedOut" or "Unknown"))
                throw new InvalidDataException($"Unsupported testcase status '{testCase.Status}'.");
            if (testCase.DurationMilliseconds is { } duration && (!double.IsFinite(duration) || duration is < 0 or > 86_400_000))
                throw new InvalidDataException("Testcase duration is outside supported bounds.");
        }
        foreach (StudioReportSimulator simulator in report.Simulators)
        {
            if (simulator is null) throw new InvalidDataException("Report contains an empty simulator entry.");
            ValidateText(simulator.Id, "simulator ID", 256);
            ValidateText(simulator.Name, "simulator name", 512);
            ValidateText(simulator.Transport, "transport", 128);
        }
        foreach (KeyValuePair<string, int> pair in report.TraceCounts)
        {
            ValidateText(pair.Key, "trace kind", 256);
            if (pair.Value < 0) throw new InvalidDataException("Trace counts cannot be negative.");
        }
    }

    private static void RejectDuplicateKeys(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            HashSet<string> keys = new(StringComparer.Ordinal);
            foreach (JsonProperty property in element.EnumerateObject())
            {
                if (!keys.Add(property.Name)) throw new InvalidDataException("Report JSON contains duplicate properties.");
                RejectDuplicateKeys(property.Value);
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement child in element.EnumerateArray()) RejectDuplicateKeys(child);
        }
    }

    private static double TotalDuration(ImmutableArray<StudioReportCase> cases) => cases.Sum(testCase => testCase.DurationMilliseconds ?? 0) / 1000d;
    private static string E(string value) => HtmlEncoder.Default.Encode(value);
    private static string Limit(string value, int maximum) => value.Length <= maximum ? value : value[..maximum];
    private static void ValidateText(string? value, string field, int maximum)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > maximum) throw new InvalidDataException($"Report {field} is missing or exceeds {maximum} characters.");
    }
}
