// -----------------------------------------------------------------------
//  <copyright file="ScenarioDocumentLoader.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Collections.Immutable;
using System.Globalization;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using Json.Schema;
using SimuKit.Abstractions.Diagnostics;

namespace SimuKit.Scenarios;

/// <summary>Loads, bounds, schema-validates, and freezes versioned scenario JSON.</summary>
public sealed class ScenarioDocumentLoader
{
    private const int MaximumDocumentBytes = 1_048_576;
    private const int MaximumDiagnostics = 50;
    private static readonly Lazy<JsonSchema> Schema = new(BuildSchema, LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>Parses a JSON document without accessing the filesystem.</summary>
    public ScenarioLoadResult LoadJson(ReadOnlyMemory<byte> utf8Json, string source = "scenario.json")
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(source);
        if (utf8Json.Length > MaximumDocumentBytes)
        {
            return Invalid(new Diagnostic("SCENARIO_DOCUMENT_LIMIT", DiagnosticSeverity.Error, "Scenario document exceeds the one MiB limit.", source));
        }

        try
        {
            using JsonDocument document = JsonDocument.Parse(utf8Json, new JsonDocumentOptions { MaxDepth = 64 });
            List<Diagnostic> duplicateDiagnostics = FindDuplicateProperties(document.RootElement, source);
            if (duplicateDiagnostics.Count > 0)
            {
                return new ScenarioLoadResult(null, duplicateDiagnostics.ToImmutableArray());
            }

            JsonObject normalized = JsonNode.Parse(document.RootElement.GetRawText()) as JsonObject
                ?? throw new JsonException("Scenario must be an object.");
            if (NormalizeScenarioSteps(normalized["steps"] as JsonArray) is { } conflict)
            {
                return Invalid(new Diagnostic("SCENARIO_SIMULATOR_ALIAS_CONFLICT", DiagnosticSeverity.Error,
                    "A scenario step contains conflicting 'simulatorId' and legacy 'deviceId'. Keep 'simulatorId' and merge the values.", source, conflict));
            }

            using JsonDocument canonicalDocument = JsonDocument.Parse(normalized.ToJsonString());
            EvaluationResults evaluation = Schema.Value.Evaluate(canonicalDocument.RootElement, new EvaluationOptions
            {
                OutputFormat = OutputFormat.List,
                RequireFormatValidation = true,
                Culture = CultureInfo.InvariantCulture
            });
            if (!evaluation.IsValid)
            {
                return new ScenarioLoadResult(null, CollectSchemaDiagnostics(evaluation, source).ToImmutableArray());
            }

            JsonElement root = canonicalDocument.RootElement;
            ImmutableDictionary<string, JsonElement> variables = root.TryGetProperty("variables", out JsonElement values)
                ? values.EnumerateObject().ToImmutableDictionary(property => property.Name, property => property.Value.Clone(), StringComparer.Ordinal)
                : ImmutableDictionary<string, JsonElement>.Empty.WithComparers(StringComparer.Ordinal);
            ScenarioDefinition definition = new ScenarioDefinition(
                root.GetProperty("id").GetString()!,
                TimeSpan.FromMilliseconds(root.GetProperty("timeoutMs").GetInt32()),
                root.GetProperty("stepBudget").GetInt32(),
                ScenarioStepParser.ParseArray(root.GetProperty("steps")),
                variables);
            return new ScenarioLoadResult(definition, []);
        }
        catch (JsonException)
        {
            return Invalid(new Diagnostic("SCENARIO_JSON_INVALID", DiagnosticSeverity.Error, "Scenario document is not valid JSON.", source));
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or KeyNotFoundException or FormatException or OverflowException)
        {
            return Invalid(new Diagnostic("SCENARIO_DOCUMENT_INVALID", DiagnosticSeverity.Error, "Scenario document contains invalid structural values.", source));
        }
    }

    private static string? NormalizeScenarioSteps(JsonArray? steps)
    {
        if (steps is null) return null;
        for (int index = 0; index < steps.Count; index++)
        {
            if (steps[index] is not JsonObject step) continue;
            string pointer = $"/steps/{index}";
            if (step["condition"] is JsonObject condition && NormalizeSimulatorId(condition, pointer + "/condition") is { } conditionConflict)
                return conditionConflict;

            string? action = step["action"]?.GetValue<string>();
            JsonObject? settings = step["settings"] as JsonObject;
            if (action is not null && ScenarioActionIds.All.Contains(action, StringComparer.Ordinal) && settings is not null &&
                NormalizeSimulatorId(settings, pointer + "/settings") is { } settingsConflict)
                return settingsConflict;

            if (action == ScenarioActionIds.Loop && settings?["steps"] is JsonArray nested && NormalizeScenarioSteps(nested) is { } nestedConflict)
                return nestedConflict;
            if (action == ScenarioActionIds.Parallel && settings?["branches"] is JsonArray branches)
            {
                for (int branchIndex = 0; branchIndex < branches.Count; branchIndex++)
                    if (branches[branchIndex] is JsonArray branch && NormalizeScenarioSteps(branch) is { } branchConflict)
                        return $"{pointer}/settings/branches/{branchIndex}{branchConflict.TrimStart('/')}";
            }
        }

        return null;
    }

    private static string? NormalizeSimulatorId(JsonObject value, string pointer)
    {
        bool hasCanonical = value.ContainsKey("simulatorId");
        bool hasLegacy = value.ContainsKey("deviceId");
        if (hasCanonical && hasLegacy && !JsonNode.DeepEquals(value["simulatorId"], value["deviceId"])) return pointer + "/deviceId";
        if (!hasLegacy) return null;
        value["simulatorId"] ??= value["deviceId"]?.DeepClone();
        value.Remove("deviceId");
        return null;
    }

    /// <summary>Loads a scenario file only from the explicit workspace root.</summary>
    public async ValueTask<ScenarioLoadResult> LoadFileAsync(string filePath, string workspaceRoot, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        ArgumentException.ThrowIfNullOrWhiteSpace(workspaceRoot);
        string source = Path.GetFullPath(filePath);
        string root = Path.GetFullPath(workspaceRoot);
        if (!IsContainedPath(root, source) || HasReparsePoint(root, source))
        {
            return Invalid(new Diagnostic("SCENARIO_PATH_DENIED", DiagnosticSeverity.Error, "Scenario file must remain inside the workspace and must not traverse a symbolic link.", source));
        }

        try
        {
            FileInfo info = new FileInfo(source);
            if (!info.Exists)
            {
                return Invalid(new Diagnostic("SCENARIO_FILE_MISSING", DiagnosticSeverity.Error, "Scenario file does not exist.", source));
            }

            if (info.Length > MaximumDocumentBytes)
            {
                return Invalid(new Diagnostic("SCENARIO_DOCUMENT_LIMIT", DiagnosticSeverity.Error, "Scenario document exceeds the one MiB limit.", source));
            }

            using FileStream stream = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, FileOptions.Asynchronous | FileOptions.SequentialScan);
            if (stream.Length > MaximumDocumentBytes)
            {
                return Invalid(new Diagnostic("SCENARIO_DOCUMENT_LIMIT", DiagnosticSeverity.Error, "Scenario document exceeds the one MiB limit.", source));
            }

            byte[] contents = new byte[MaximumDocumentBytes + 1];
            int length = 0;
            while (length < contents.Length)
            {
                int read = await stream.ReadAsync(contents.AsMemory(length), cancellationToken).ConfigureAwait(false);
                if (read == 0)
                {
                    break;
                }

                length += read;
            }

            if (length > MaximumDocumentBytes)
            {
                return Invalid(new Diagnostic("SCENARIO_DOCUMENT_LIMIT", DiagnosticSeverity.Error, "Scenario document exceeds the one MiB limit.", source));
            }

            return LoadJson(contents.AsMemory(0, length), source);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (IOException)
        {
            return Invalid(new Diagnostic("SCENARIO_FILE_READ_FAILED", DiagnosticSeverity.Error, "Scenario file could not be read.", source));
        }
        catch (UnauthorizedAccessException)
        {
            return Invalid(new Diagnostic("SCENARIO_FILE_READ_FAILED", DiagnosticSeverity.Error, "Scenario file could not be read.", source));
        }
    }

    private static JsonSchema BuildSchema()
    {
        Assembly assembly = typeof(ScenarioDocumentLoader).Assembly;
        using Stream stream = assembly.GetManifestResourceStream("SimuKit.Scenarios.Schemas.scenario.schema.json")
            ?? throw new InvalidOperationException("Embedded scenario schema was not found.");
        using JsonDocument document = JsonDocument.Parse(stream);
        JsonElement schema = document.RootElement.Clone();
        if (ContainsRemoteReference(schema))
        {
            throw new InvalidDataException("Scenario schema references must be local JSON Pointers.");
        }

        return JsonSchema.Build(schema, new BuildOptions
        {
            Dialect = Dialect.Draft202012,
            SchemaRegistry = new SchemaRegistry()
        }, new Uri("urn:simukit:scenario:v1"));
    }

    private static bool ContainsRemoteReference(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (JsonProperty property in element.EnumerateObject())
            {
                if (property.Name is "$ref" or "$dynamicRef" or "$recursiveRef" &&
                    (property.Value.ValueKind != JsonValueKind.String || !property.Value.GetString()!.StartsWith('#')))
                {
                    return true;
                }

                if (ContainsRemoteReference(property.Value))
                {
                    return true;
                }
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            return element.EnumerateArray().Any(ContainsRemoteReference);
        }

        return false;
    }

    private static List<Diagnostic> FindDuplicateProperties(JsonElement root, string source)
    {
        List<Diagnostic> diagnostics = [];
        Stack<(JsonElement Element, string Pointer)> pending = new Stack<(JsonElement, string)>();
        pending.Push((root, string.Empty));
        while (pending.Count > 0 && diagnostics.Count < MaximumDiagnostics)
        {
            (JsonElement element, string pointer) = pending.Pop();
            if (element.ValueKind == JsonValueKind.Object)
            {
                HashSet<string> names = new HashSet<string>(StringComparer.Ordinal);
                foreach (JsonProperty property in element.EnumerateObject())
                {
                    string childPointer = pointer + "/" + EscapePointer(property.Name);
                    if (!names.Add(property.Name))
                    {
                        diagnostics.Add(new Diagnostic("SCENARIO_DUPLICATE_KEY", DiagnosticSeverity.Error, "Scenario object contains a duplicate property.", source, childPointer));
                    }
                    else
                    {
                        pending.Push((property.Value, childPointer));
                    }
                }
            }
            else if (element.ValueKind == JsonValueKind.Array)
            {
                int index = 0;
                foreach (JsonElement child in element.EnumerateArray())
                {
                    pending.Push((child, pointer + "/" + index.ToString(CultureInfo.InvariantCulture)));
                    index++;
                }
            }
        }

        return diagnostics;
    }

    private static List<Diagnostic> CollectSchemaDiagnostics(EvaluationResults evaluation, string source)
    {
        List<Diagnostic> diagnostics = [];
        Stack<EvaluationResults> pending = new Stack<EvaluationResults>();
        pending.Push(evaluation);
        while (pending.Count > 0 && diagnostics.Count < MaximumDiagnostics)
        {
            EvaluationResults result = pending.Pop();
            if (result.Errors is { Count: > 0 } errors)
            {
                foreach (string keyword in errors.Keys)
                {
                    diagnostics.Add(new Diagnostic("SCENARIO_SCHEMA_INVALID", DiagnosticSeverity.Error,
                        $"Scenario schema constraint '{keyword}' failed.", source, result.InstanceLocation.ToString()));
                    if (diagnostics.Count == MaximumDiagnostics)
                    {
                        break;
                    }
                }
            }

            foreach (EvaluationResults child in result.Details ?? [])
            {
                pending.Push(child);
            }
        }

        if (diagnostics.Count == 0)
        {
            diagnostics.Add(new Diagnostic("SCENARIO_SCHEMA_INVALID", DiagnosticSeverity.Error, "Scenario does not match its JSON Schema.", source));
        }

        return diagnostics;
    }

    private static bool IsContainedPath(string root, string candidate)
    {
        string relative = Path.GetRelativePath(root, candidate);
        return !Path.IsPathRooted(relative) && relative != ".." && !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal);
    }

    private static bool HasReparsePoint(string root, string candidate)
    {
        FileAttributes rootAttributes = File.GetAttributes(root);
        if ((rootAttributes & FileAttributes.ReparsePoint) != 0)
        {
            return true;
        }

        string relative = Path.GetRelativePath(root, candidate);
        string current = root;
        foreach (string segment in relative.Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries))
        {
            current = Path.Combine(current, segment);
            if (File.Exists(current) || Directory.Exists(current))
            {
                if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static string EscapePointer(string segment)
    {
        return segment.Replace("~", "~0", StringComparison.Ordinal).Replace("/", "~1", StringComparison.Ordinal);
    }

    private static ScenarioLoadResult Invalid(Diagnostic diagnostic)
    {
        return new ScenarioLoadResult(null, [diagnostic]);
    }
}
