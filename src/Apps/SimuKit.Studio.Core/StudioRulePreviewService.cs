using System.Collections.Immutable;
using System.Text;
using System.Text.Json;
using SimuKit.Abstractions.Diagnostics;
using SimuKit.Abstractions.Models;
using SimuKit.Abstractions.Plugins;

namespace SimuKit.Studio.Core;

/// <summary>Evaluates a sample request with the profile's registered behavior adapter in an isolated instance.</summary>
public sealed class StudioRulePreviewService(IExtensionResolver resolver, TimeProvider timeProvider)
{
    /// <summary>Runs one bounded, transport-free rule evaluation using the registered behavior plugin.</summary>
    public async ValueTask<StudioRulePreview> EvaluateAsync(string profileJson, string method, string path,
        string payloadJson, string rawFrameHex, string state, string headersJson, string queryJson,
        string contentType, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(profileJson);
        ArgumentNullException.ThrowIfNull(method);
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(payloadJson);
        ArgumentNullException.ThrowIfNull(rawFrameHex);
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(headersJson);
        ArgumentNullException.ThrowIfNull(queryJson);
        ArgumentNullException.ThrowIfNull(contentType);
        if (profileJson.Length > 2_097_152) throw new InvalidDataException("Profile exceeds the 2 MiB preview limit.");
        if (payloadJson.Length > 1_048_576) throw new InvalidDataException("Sample payload exceeds the 1 MiB preview limit.");
        if (rawFrameHex.Length > 2_097_152) throw new InvalidDataException("Raw frame exceeds the 1 MiB preview limit.");
        if (headersJson.Length > 16_384 || queryJson.Length > 16_384) throw new InvalidDataException("Preview headers or query values exceed the 16 KiB limit.");
        if (contentType.Length > 256) throw new InvalidDataException("Preview content type exceeds the supported length.");
        if (method.Length > 32 || path.Length > 2048) throw new InvalidDataException("Request method or path exceeds the supported preview length.");

        using JsonDocument profile = JsonDocument.Parse(profileJson, new JsonDocumentOptions { MaxDepth = 64 });
        JsonElement root = profile.RootElement;
        JsonElement behavior = GetObject(root, "behavior");
        string pluginId = GetRequiredString(behavior, "plugin");
        JsonElement settings = GetOptionalObject(behavior, "settings");
        JsonElement protocol = GetOptionalObject(root, "protocol");
        string protocolId = protocol.ValueKind == JsonValueKind.Object && protocol.TryGetProperty("plugin", out JsonElement protocolPlugin) && protocolPlugin.ValueKind == JsonValueKind.String
            ? protocolPlugin.GetString()! : "studio.rule-preview";
        JsonElement variablesElement = behavior.TryGetProperty("variables", out JsonElement values) && values.ValueKind == JsonValueKind.Object
            ? values : EmptyObject;
        string initialState = behavior.TryGetProperty("initialState", out JsonElement initial) && initial.ValueKind == JsonValueKind.String
            ? initial.GetString()! : string.Empty;
        if (string.IsNullOrWhiteSpace(state)) state = initialState;
        if (state.Length > 256) throw new InvalidDataException("Preview state exceeds the supported length.");
        if (behavior.TryGetProperty("states", out JsonElement states) && states.ValueKind == JsonValueKind.Array &&
            !states.EnumerateArray().Any(value => value.ValueKind == JsonValueKind.String && StringComparer.Ordinal.Equals(value.GetString(), state)))
            throw new InvalidDataException($"Preview state '{state}' is not declared by the profile.");

        ImmutableDictionary<string, JsonElement>.Builder variables = ImmutableDictionary.CreateBuilder<string, JsonElement>(StringComparer.Ordinal);
        foreach (JsonProperty property in variablesElement.EnumerateObject()) variables[property.Name] = property.Value.Clone();
        ImmutableArray<byte> rawFrame = ParseHex(rawFrameHex);
        using JsonDocument payload = JsonDocument.Parse(payloadJson, new JsonDocumentOptions { MaxDepth = 64 });
        ImmutableDictionary<string, string> metadata = ImmutableDictionary<string, string>.Empty
            .Add("method", method.ToUpperInvariant())
            .Add("path", path)
            .Add("simukit.http.contentType", contentType)
            .Add("simukit.http.headers", NormalizeMultiValueJson(headersJson, "headers"))
            .Add("simukit.http.query", NormalizeMultiValueJson(queryJson, "query"));
        ProtocolMessage message = new(protocolId, $"{method.ToUpperInvariant()} {path}", rawFrame,
            payload.RootElement.Clone(), metadata);

        List<Diagnostic> reported = [];
        ExtensionContext context = new(resolver, timeProvider, reported.Add);
        ISimulatorBehaviorAdapter adapter = resolver.Create<ISimulatorBehaviorAdapter>(pluginId, settings, context);
        try
        {
            if (adapter is ISimulatorProfileValidator validator)
            {
                IReadOnlyList<Diagnostic> diagnostics = validator.ValidateProfile(root);
                Diagnostic? error = diagnostics.FirstOrDefault(item => item.Severity == DiagnosticSeverity.Error);
                if (error is not null) return new(false,
                    $"Profile validation failed: {error.Message}{(error.JsonPointer is null ? string.Empty : $" ({error.JsonPointer})")}", "", "", null);
            }

            cancellationToken.ThrowIfCancellationRequested();
            await adapter.InitializeAsync(new SimulatorContext("studio-rule-preview", settings, timeProvider), cancellationToken).ConfigureAwait(false);
            SimulatorActionPlan plan = await adapter.HandleMessageAsync(message,
                new SimulatorSnapshot("studio-rule-preview", state, variables.ToImmutable()), cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            bool matched = (!plan.Diagnostics.IsDefault && plan.Diagnostics.Any(item => item.Code == "BEHAVIOR_RULE_MATCHED")) ||
                           reported.Any(item => item.Code == "BEHAVIOR_RULE_MATCHED");
            bool unmatched = reported.Any(item => item.Code == "BEHAVIOR_RULE_UNMATCHED");
            string responseHex = string.Join(" | ", (plan.Outgoing.IsDefault ? [] : plan.Outgoing)
                .Select(envelope => Convert.ToHexString(envelope.Payload.AsSpan())));
            string responseText = string.Join("\n", (plan.Outgoing.IsDefault ? [] : plan.Outgoing)
                .Select(envelope => ToAscii(envelope.Payload.AsSpan())));
            string status = matched ? "Rule matched. Preview was evaluated without sending transport traffic."
                : unmatched ? "No rule matched. Preview was evaluated without sending transport traffic."
                : plan.Outgoing.IsEmpty ? "Evaluation produced no response. Preview did not send transport traffic."
                : "Evaluation returned a response. Preview did not send transport traffic.";
            return new(matched, status, responseHex, responseText, plan.TransitionTo);
        }
        finally
        {
            await adapter.DisposeAsync().ConfigureAwait(false);
        }
    }

    private static JsonElement GetObject(JsonElement element, string name) =>
        element.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.Object
            ? value : throw new InvalidDataException($"Profile is missing the '{name}' object.");

    private static JsonElement GetOptionalObject(JsonElement element, string name)
    {
        if (element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.Object)
            return value;
        return EmptyObject;
    }

    private static JsonElement GetOptionalObject(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object) return element;
        return EmptyObject;
    }

    private static string GetRequiredString(JsonElement element, string name) =>
        element.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(value.GetString())
            ? value.GetString()! : throw new InvalidDataException($"Profile behavior is missing '{name}'.");

    private static ImmutableArray<byte> ParseHex(string text)
    {
        StringBuilder compact = new(text.Length);
        foreach (char value in text)
        {
            if (char.IsWhiteSpace(value) || value is '-' or ':') continue;
            if (!Uri.IsHexDigit(value)) throw new InvalidDataException("Raw frame contains an invalid HEX character.");
            compact.Append(value);
        }
        if (compact.Length % 2 != 0) throw new InvalidDataException("Raw frame must contain an even number of HEX digits.");
        try { return Convert.FromHexString(compact.ToString()).ToImmutableArray(); }
        catch (FormatException exception) { throw new InvalidDataException("Raw frame is invalid HEX.", exception); }
    }

    private static string NormalizeMultiValueJson(string json, string label)
    {
        using JsonDocument document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 8 });
        if (document.RootElement.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException($"Preview {label} must be a JSON object of string values or string arrays.");
        Dictionary<string, string[]> normalized = new(StringComparer.Ordinal);
        foreach (JsonProperty property in document.RootElement.EnumerateObject())
        {
            if (property.Name.Length > 256 || normalized.ContainsKey(property.Name))
                throw new InvalidDataException($"Preview {label} contains an invalid or duplicate name.");
            if (property.Value.ValueKind == JsonValueKind.String)
                normalized.Add(property.Name, [property.Value.GetString() ?? string.Empty]);
            else if (property.Value.ValueKind == JsonValueKind.Array && property.Value.GetArrayLength() <= 64 &&
                     property.Value.EnumerateArray().All(value => value.ValueKind == JsonValueKind.String))
                normalized.Add(property.Name, property.Value.EnumerateArray().Select(value => value.GetString() ?? string.Empty).ToArray());
            else
                throw new InvalidDataException($"Each preview {label} value must be a string or an array of at most 64 strings.");
        }
        return JsonSerializer.Serialize(normalized);
    }

    private static string ToAscii(ReadOnlySpan<byte> bytes)
    {
        StringBuilder text = new(bytes.Length);
        foreach (byte value in bytes) text.Append(value is >= 0x20 and <= 0x7E ? (char)value : '.');
        return text.ToString();
    }

    private static readonly JsonElement EmptyObject = JsonSerializer.SerializeToElement(new { });
}

/// <summary>Outcome of an isolated behavior rule preview.</summary>
public sealed record StudioRulePreview(bool Matched, string Status, string ResponseHex, string ResponseText, string? TransitionTo);
