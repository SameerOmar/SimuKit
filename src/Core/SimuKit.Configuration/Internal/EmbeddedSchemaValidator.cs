// -----------------------------------------------------------------------
//  <copyright file="EmbeddedSchemaValidator.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Globalization;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Json.Schema;
using SimuKit.Abstractions.Diagnostics;

namespace SimuKit.Configuration.Internal;

internal sealed class EmbeddedSchemaValidator
{
    private const int MaximumDiagnostics = 50;
    private static readonly Assembly Assembly = typeof(EmbeddedSchemaValidator).Assembly;
    private readonly ConcurrentDictionary<string, JsonSchema> _schemas = new(StringComparer.Ordinal);

    public IReadOnlyList<Diagnostic> ValidateBuiltIn(string schemaName, JsonElement instance, string file)
    {
        JsonSchema schema = _schemas.GetOrAdd($"builtin:{schemaName}", _ => BuildSchema(ReadEmbeddedSchema(schemaName), $"builtin-{schemaName}"));
        return Evaluate(schema, instance, file, string.Empty, "CFG_SCHEMA");
    }

    public IReadOnlyList<Diagnostic> ValidatePluginSettings(
        Uri schemaUri,
        JsonElement schemaDocument,
        JsonElement settings,
        string file,
        string settingsPointer)
    {
        string schemaText = schemaDocument.GetRawText();
        string hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(schemaText)));
        string key = $"plugin:{schemaUri.AbsoluteUri}:{hash}";
        JsonSchema schema = _schemas.GetOrAdd(key, _ => BuildSchema(schemaDocument, $"plugin-{hash.ToLowerInvariant()}"));
        return Evaluate(schema, settings, file, settingsPointer, "CFG_PLUGIN_SETTINGS");
    }

    public static bool ContainsRemoteReference(JsonElement schema)
    {
        Stack<JsonElement> pending = new Stack<JsonElement>();
        pending.Push(schema);
        while (pending.Count > 0)
        {
            JsonElement current = pending.Pop();
            if (current.ValueKind == JsonValueKind.Object)
            {
                foreach (JsonProperty property in current.EnumerateObject())
                {
                    if (property.Name is "$ref" or "$dynamicRef" or "$recursiveRef")
                    {
                        if (property.Value.ValueKind != JsonValueKind.String || property.Value.GetString() is not { } reference || !reference.StartsWith('#'))
                        {
                            return true;
                        }
                    }

                    pending.Push(property.Value);
                }
            }
            else if (current.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement item in current.EnumerateArray())
                {
                    pending.Push(item);
                }
            }
        }

        return false;
    }

    private IReadOnlyList<Diagnostic> Evaluate(JsonSchema schema, JsonElement instance, string file, string pointerPrefix, string code)
    {
        EvaluationResults evaluation = schema.Evaluate(instance, new EvaluationOptions
        {
            OutputFormat = OutputFormat.List,
            RequireFormatValidation = true,
            Culture = CultureInfo.InvariantCulture
        });
        if (evaluation.IsValid)
        {
            return [];
        }

        List<Diagnostic> diagnostics = new List<Diagnostic>();
        CollectErrors(evaluation, file, pointerPrefix, code, diagnostics);
        if (diagnostics.Count == 0)
        {
            diagnostics.Add(new Diagnostic(code, DiagnosticSeverity.Error, "Configuration does not match its JSON Schema.", file, pointerPrefix));
        }

        return diagnostics;
    }

    private static void CollectErrors(
        EvaluationResults result,
        string file,
        string pointerPrefix,
        string code,
        List<Diagnostic> diagnostics)
    {
        if (diagnostics.Count >= MaximumDiagnostics)
        {
            return;
        }

        if (result.Errors is { Count: > 0 } errors)
        {
            foreach (string keyword in errors.Keys)
            {
                diagnostics.Add(new Diagnostic(
                    code,
                    DiagnosticSeverity.Error,
                    $"JSON Schema constraint '{keyword}' failed.",
                    file,
                    JoinPointer(pointerPrefix, result.InstanceLocation.ToString())));
                if (diagnostics.Count >= MaximumDiagnostics)
                {
                    return;
                }
            }
        }

        foreach (EvaluationResults child in result.Details ?? [])
        {
            CollectErrors(child, file, pointerPrefix, code, diagnostics);
            if (diagnostics.Count >= MaximumDiagnostics)
            {
                return;
            }
        }
    }

    private static string JoinPointer(string prefix, string pointer)
    {
        if (string.IsNullOrEmpty(prefix))
        {
            return pointer;
        }

        if (string.IsNullOrEmpty(pointer))
        {
            return prefix;
        }

        return prefix + (pointer[0] == '/' ? pointer : "/" + pointer);
    }

    private static JsonSchema BuildSchema(JsonElement document, string schemaKey)
    {
        if (ContainsRemoteReference(document))
        {
            throw new InvalidDataException("Schema references must use local JSON Pointers; remote schema fetching is disabled.");
        }

        BuildOptions options = new BuildOptions
        {
            Dialect = Dialect.Draft202012,
            SchemaRegistry = new SchemaRegistry()
        };
        Uri baseUri = new Uri($"urn:simukit:configuration:{schemaKey}");
        return JsonSchema.Build(document, options, baseUri);
    }

    private static JsonElement ReadEmbeddedSchema(string schemaName)
    {
        string resourceName = $"SimuKit.Configuration.Schemas.{schemaName}.schema.json";
        using Stream stream = Assembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException($"Embedded schema '{resourceName}' was not found.");
        using JsonDocument document = JsonDocument.Parse(stream);
        return document.RootElement.Clone();
    }
}
