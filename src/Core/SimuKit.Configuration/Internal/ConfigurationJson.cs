// -----------------------------------------------------------------------
//  <copyright file="ConfigurationJson.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Text.Json;
using System.Text.Json.Nodes;
using SimuKit.Abstractions.Diagnostics;

namespace SimuKit.Configuration.Internal;

internal static class ConfigurationJson
{
    private static readonly JsonDocumentOptions DocumentOptions = new()
    {
        AllowTrailingCommas = false,
        CommentHandling = JsonCommentHandling.Disallow,
        MaxDepth = 64
    };

    public static async ValueTask<(JsonElement? Document, IReadOnlyList<Diagnostic> Diagnostics)> ReadFileAsync(
        string path,
        int maximumBytes,
        CancellationToken cancellationToken)
    {
        try
        {
            using FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, FileOptions.Asynchronous | FileOptions.SequentialScan);
            using MemoryStream buffer = new MemoryStream(Math.Min(maximumBytes, stream.CanSeek ? checked((int)Math.Min(stream.Length, maximumBytes)) : 4096));
            byte[] chunk = new byte[81920];
            while (true)
            {
                int read = await stream.ReadAsync(chunk, cancellationToken).ConfigureAwait(false);
                if (read == 0)
                {
                    break;
                }

                if (buffer.Length + read > maximumBytes)
                {
                    return (null, [Error("CFG_FILE_LIMIT", $"Configuration file exceeds the {maximumBytes}-byte limit.", path)]);
                }

                await buffer.WriteAsync(chunk.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
            }

            using JsonDocument parsed = JsonDocument.Parse(buffer.ToArray(), DocumentOptions);
            IReadOnlyList<Diagnostic> duplicateDiagnostics = FindDuplicateProperties(parsed.RootElement, path);
            return duplicateDiagnostics.Count == 0
                ? (parsed.RootElement.Clone(), [])
                : (null, duplicateDiagnostics);
        }
        catch (JsonException exception)
        {
            return (null, [Error("CFG_JSON_INVALID", "Configuration is not valid JSON or exceeds the supported nesting depth.", path, exception.Path)]);
        }
        catch (FileNotFoundException)
        {
            return (null, [Error("CFG_FILE_NOT_FOUND", "Configuration file was not found.", path)]);
        }
        catch (DirectoryNotFoundException)
        {
            return (null, [Error("CFG_FILE_NOT_FOUND", "Configuration file directory was not found.", path)]);
        }
        catch (UnauthorizedAccessException)
        {
            return (null, [Error("CFG_FILE_ACCESS", "Configuration file could not be read due to access restrictions.", path)]);
        }
        catch (IOException)
        {
            return (null, [Error("CFG_FILE_READ", "Configuration file could not be read.", path)]);
        }
    }

    public static IReadOnlyList<Diagnostic> FindDuplicateProperties(JsonElement root, string file)
    {
        List<Diagnostic> diagnostics = new List<Diagnostic>();
        Visit(root, string.Empty);
        return diagnostics;

        void Visit(JsonElement element, string pointer)
        {
            if (diagnostics.Count >= 100)
            {
                return;
            }

            if (element.ValueKind == JsonValueKind.Object)
            {
                HashSet<string> names = new HashSet<string>(StringComparer.Ordinal);
                foreach (JsonProperty property in element.EnumerateObject())
                {
                    string propertyPointer = AppendPointer(pointer, property.Name);
                    if (!names.Add(property.Name))
                    {
                        diagnostics.Add(Error("CFG_DUPLICATE_KEY", "JSON object contains a duplicate property name.", file, propertyPointer));
                    }

                    Visit(property.Value, propertyPointer);
                }
            }
            else if (element.ValueKind == JsonValueKind.Array)
            {
                int index = 0;
                foreach (JsonElement item in element.EnumerateArray())
                {
                    Visit(item, AppendPointer(pointer, index.ToString(System.Globalization.CultureInfo.InvariantCulture)));
                    index++;
                }
            }
        }
    }

    public static string AppendPointer(string pointer, string segment)
    {
        return pointer + "/" + segment.Replace("~", "~0", StringComparison.Ordinal).Replace("/", "~1", StringComparison.Ordinal);
    }

    public static JsonElement DeepMerge(JsonElement source, JsonElement overlay)
    {
        if (source.ValueKind != JsonValueKind.Object || overlay.ValueKind != JsonValueKind.Object)
        {
            return overlay.Clone();
        }

        JsonObject sourceNode = JsonNode.Parse(source.GetRawText()) as JsonObject ?? new JsonObject();
        JsonObject overlayNode = JsonNode.Parse(overlay.GetRawText()) as JsonObject ?? new JsonObject();
        using JsonDocument merged = JsonDocument.Parse(MergeObjects(sourceNode, overlayNode).ToJsonString());
        return merged.RootElement.Clone();
    }

    private static JsonObject MergeObjects(JsonObject source, JsonObject overlay)
    {
        foreach (KeyValuePair<string, JsonNode?> pair in overlay)
        {
            if (source.TryGetPropertyValue(pair.Key, out JsonNode? existing) && existing is JsonObject existingObject && pair.Value is JsonObject replacementObject)
            {
                source[pair.Key] = MergeObjects(existingObject, replacementObject);
            }
            else
            {
                source[pair.Key] = pair.Value?.DeepClone();
            }
        }

        return source;
    }

    private static Diagnostic Error(string code, string message, string file, string? pointer = null)
    {
        return new(code, DiagnosticSeverity.Error, message, file, pointer);
    }
}
