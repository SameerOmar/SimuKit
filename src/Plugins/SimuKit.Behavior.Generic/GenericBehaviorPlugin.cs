// -----------------------------------------------------------------------
//  <copyright file="GenericBehaviorPlugin.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using SimuKit.Abstractions.Diagnostics;
using SimuKit.Abstractions.Models;
using SimuKit.Abstractions.Plugins;

namespace SimuKit.Behavior.Generic;

/// <summary>Registers the configuration-first generic behavior adapter.</summary>
public sealed class GenericBehaviorPlugin : ISimulatorPlugin
{
    /// <inheritdoc />
    public PluginDescriptor Descriptor { get; } = new("simukit.behavior.generic", new Version(1, 0), new Version(2, 0));
    /// <inheritdoc />
    public void Register(IPluginRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);
        registry.Register<ISimulatorBehaviorAdapter>("behavior.generic", new Factory(), new ExtensionDescriptor(typeof(ISimulatorBehaviorAdapter), "behavior.generic", "Generic Behavior", new Version(1, 0)));
    }
    private sealed class Factory : ISimulatorBehaviorAdapterFactory
    {
        public ISimulatorBehaviorAdapter Create(ExtensionContext context, JsonElement settings)
        {
            return new GenericBehaviorAdapter(context.TimeProvider, context.ReportDiagnostic);
        }
    }
}

/// <summary>Executes validated declarative rules without loading code or external resources.</summary>
public sealed class GenericBehaviorAdapter : ISimulatorBehaviorAdapter, ISimulatorProfileValidator
{
    private readonly TimeProvider _clock;
    private readonly Action<Diagnostic> _report;
    private Profile? _profile;
    private string _simulatorId = "simulator";
    private ulong _random;
    private long _sequence;

    /// <summary>Creates the adapter using host-controlled time and diagnostic reporting.</summary>
    public GenericBehaviorAdapter(TimeProvider clock, Action<Diagnostic>? reportDiagnostic = null)
    {
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _report = reportDiagnostic ?? (_ => { });
    }

    /// <inheritdoc />
    public IReadOnlyList<Diagnostic> ValidateProfile(JsonElement profile)
    {
        List<Diagnostic> diagnostics = new List<Diagnostic>();
        try
        {
            _profile = Profile.Parse(profile, diagnostics);
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or ArgumentException or FormatException)
        {
            diagnostics.Add(new Diagnostic("BEHAVIOR_PROFILE_INVALID", DiagnosticSeverity.Error, ex.Message, JsonPointer: "/behavior"));
        }

        return diagnostics;
    }

    /// <inheritdoc />
    public ValueTask InitializeAsync(SimulatorContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        cancellationToken.ThrowIfCancellationRequested();
        _simulatorId = context.SimulatorId;
        _profile ??= Profile.ParseFromContextRequired(context, _profile);
        _random = _profile.Seed ^ StableHash(_simulatorId);
        if (_random == 0)
        {
            _random = 0x9E3779B97F4A7C15UL;
        }

        return ValueTask.CompletedTask;
    }

    /// <inheritdoc />
    public ValueTask<SimulatorActionPlan> HandleMessageAsync(ProtocolMessage message, SimulatorSnapshot snapshot, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        ArgumentNullException.ThrowIfNull(snapshot);
        cancellationToken.ThrowIfCancellationRequested();
        Profile profile = RequireProfile();
        ProtocolMessage? matchedMessage = null;
        Rule? rule = null;
        foreach (Rule candidate in profile.Rules)
        {
            if (!candidate.Enabled || !candidate.TryMatch(message, out ProtocolMessage? enriched) || !candidate.Conditions.All(condition => condition.Matches(snapshot)))
            {
                continue;
            }

            rule = candidate;
            matchedMessage = enriched;
            break;
        }

        if (rule is null)
        {
            _report(new Diagnostic("BEHAVIOR_RULE_UNMATCHED", DiagnosticSeverity.Information, "No behavior rule matched the message."));
            return ValueTask.FromResult(profile.DefaultResponse is null ? new SimulatorActionPlan() : ResponsePlan(profile.DefaultResponse, snapshot, message, null, cancellationToken));
        }

        Diagnostic matchDiagnostic = new Diagnostic("BEHAVIOR_RULE_MATCHED", DiagnosticSeverity.Information, $"Behavior rule matched: {rule.Id}");
        return ValueTask.FromResult(Execute(rule.Actions, rule.Response, rule.Transition, snapshot, matchedMessage!, null, cancellationToken) with
        {
            Diagnostics = [matchDiagnostic]
        });
    }

    /// <inheritdoc />
    public ValueTask<SimulatorActionPlan> HandleEventAsync(SimulatorEvent simulatorEvent, SimulatorSnapshot snapshot, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(simulatorEvent);
        ArgumentNullException.ThrowIfNull(snapshot);
        cancellationToken.ThrowIfCancellationRequested();
        Profile profile = RequireProfile();
        EventDefinition? definition = profile.Events.FirstOrDefault(item => item.Id == simulatorEvent.Name);
        if (definition is null)
        {
            throw new InvalidOperationException($"Unknown behavior event '{simulatorEvent.Name}'.");
        }

        if (definition.RequiredState is not null && !StringComparer.Ordinal.Equals(definition.RequiredState, snapshot.State))
        {
            throw new InvalidOperationException($"Event '{definition.Id}' requires state '{definition.RequiredState}'.");
        }

        definition.ValidateParameters(simulatorEvent.Parameters);
        return ValueTask.FromResult(Execute(definition.Actions, null, null, snapshot, null, simulatorEvent.Parameters, cancellationToken));
    }

    /// <inheritdoc />
    public ValueTask ResetAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _sequence = 0;
        return ValueTask.CompletedTask;
    }
    /// <inheritdoc />
    public ValueTask DisposeAsync()
    {
        return ValueTask.CompletedTask;
    }

    private Profile RequireProfile()
    {
        return _profile ?? throw new InvalidOperationException("Behavior profile must be validated before initialization.");
    }

    private SimulatorActionPlan Execute(IReadOnlyList<JsonObject> actions, JsonObject? response, string? transition, SimulatorSnapshot snapshot, ProtocolMessage? message, IReadOnlyDictionary<string, JsonElement>? parameters, CancellationToken cancellationToken)
    {
        Dictionary<string, JsonNode?> variables = snapshot.Variables.ToDictionary(pair => pair.Key, pair => JsonNode.Parse(pair.Value.GetRawText()), StringComparer.Ordinal);
        string? nextState = transition;
        ulong random = _random;
        long sequence = _sequence;
        ImmutableArray<TransportEnvelope>.Builder outgoing = ImmutableArray.CreateBuilder<TransportEnvelope>();
        ImmutableArray<PluginActionRequest>.Builder postCommitActions = ImmutableArray.CreateBuilder<PluginActionRequest>();
        ImmutableArray<ScheduledSimulatorEvent>.Builder scheduledEvents = ImmutableArray.CreateBuilder<ScheduledSimulatorEvent>();
        foreach (JsonObject action in actions)
        {
            string kind = RequiredString(action, "type");
            switch (kind)
            {
                case "setVariable":
                case "increment":
                    {
                        string name = RequiredString(action, "variable");
                        if (!variables.ContainsKey(name))
                        {
                            throw new InvalidOperationException($"Variable '{name}' is not declared.");
                        }

                        JsonNode? value = EvaluateNode(action["value"], snapshot, variables, message, parameters, ref random, ref sequence);
                        if (kind == "increment")
                        {
                            double oldValue = variables[name]?.GetValue<double>() ?? throw new InvalidOperationException($"Variable '{name}' is not numeric.");
                            double increment = value?.GetValue<double>() ?? throw new InvalidOperationException("Increment value must be numeric.");
                            value = JsonValue.Create(oldValue + increment);
                        }

                        if (!SameType(RequireProfile().Variables[name], value))
                        {
                            throw new InvalidOperationException($"Assigned value has a different JSON type than variable '{name}'.");
                        }

                        variables[name] = value;
                        break;
                    }
                case "setState":
                    nextState = EvaluateString(action["value"], snapshot, variables, message, parameters, ref random, ref sequence);
                    if (!RequireProfile().States.Contains(nextState))
                    {
                        throw new InvalidOperationException($"State '{nextState}' is not declared.");
                    }

                    break;
                case "send":
                    outgoing.Add(CreateResponse(action, new SimulatorSnapshot(snapshot.SimulatorId, nextState ?? snapshot.State, variables.ToImmutableDictionary(pair => pair.Key, pair => JsonSerializer.SerializeToElement(pair.Value), StringComparer.Ordinal), snapshot.Revision), variables, message, parameters, ref random, ref sequence));
                    break;
                case "callback":
                    {
                        string target = RequiredString(action, "target");
                        JsonNode? payload = RenderNode(action["body"], snapshot, variables, message, parameters, ref random, ref sequence);
                        ImmutableDictionary<string, string> callbackMetadata = ImmutableDictionary<string, string>.Empty
                            .Add("simukit.callback.target", target)
                            .Add("simukit.callback.method", action["method"]?.GetValue<string>() ?? "POST")
                            .Add("simukit.callback.contentType", action["contentType"]?.GetValue<string>() ?? "application/json");
                        outgoing.Add(new TransportEnvelope("simukit.callback", JsonSerializer.SerializeToUtf8Bytes(payload), correlationId: message?.CorrelationId, metadata: callbackMetadata));
                        break;
                    }
                case "scheduleEvent":
                    {
                        string eventName = RequiredString(action, "event");
                        JsonNode? renderedParameters = RenderNode(action["parameters"] ?? new JsonObject(), snapshot, variables, message, parameters, ref random, ref sequence);
                        if (renderedParameters is not JsonObject parameterObject) throw new InvalidOperationException("Scheduled event parameters must render to an object.");
                        ImmutableDictionary<string, JsonElement> eventParameters = parameterObject.ToImmutableDictionary(
                            pair => pair.Key,
                            pair => JsonSerializer.SerializeToElement(pair.Value),
                            StringComparer.Ordinal);
                        int delayMs = action["delayMs"]?.GetValue<int>() ?? throw new InvalidOperationException("Scheduled event requires delayMs.");
                        scheduledEvents.Add(new ScheduledSimulatorEvent(new SimulatorEvent(eventName, eventParameters, source: "behavior"), TimeSpan.FromMilliseconds(delayMs)));
                        break;
                    }
                case "plugin":
                    {
                        string pluginId = RequiredString(action, "plugin");
                        JsonElement settings = action["settings"] is JsonNode settingsNode
                            ? JsonSerializer.SerializeToElement(settingsNode)
                            : JsonSerializer.SerializeToElement(new Dictionary<string, object?>());
                        postCommitActions.Add(new PluginActionRequest(pluginId, settings));
                        break;
                    }
                case "script":
                    {
                        Profile profile = RequireProfile();
                        BoundedScriptOptions scriptOptions = profile.Scripting ?? throw new InvalidOperationException("Scripting is not enabled for this profile.");
                        string variableName = RequiredString(action, "variable");
                        JsonObject context = new()
                        {
                            ["simulatorId"] = snapshot.SimulatorId,
                            ["state"] = nextState ?? snapshot.State,
                            ["variables"] = JsonSerializer.SerializeToNode(variables),
                            ["request"] = message is null ? null : JsonNode.Parse(message.Payload.GetRawText()),
                            ["parameters"] = parameters is null ? new JsonObject() : JsonNode.Parse(JsonSerializer.Serialize(parameters))
                        };
                        JsonNode? value = BoundedScriptEvaluator.Evaluate(RequiredString(action, "expression"), context, scriptOptions, cancellationToken);
                        if (!SameType(profile.Variables[variableName], value)) throw new InvalidOperationException($"Script result has a different JSON type than variable '{variableName}'.");
                        variables[variableName] = value;
                        break;
                    }
                default:
                    throw new InvalidOperationException($"Unsupported behavior action '{kind}'.");
            }
        }

        if (response is not null)
        {
            SimulatorSnapshot responseSnapshot = new SimulatorSnapshot(snapshot.SimulatorId, nextState ?? snapshot.State,
                variables.ToImmutableDictionary(pair => pair.Key, pair => JsonSerializer.SerializeToElement(pair.Value), StringComparer.Ordinal), snapshot.Revision);
            outgoing.Add(CreateResponse(response, responseSnapshot, variables, message, parameters, ref random, ref sequence));
        }

        ImmutableDictionary<string, JsonElement> updated = variables.ToImmutableDictionary(pair => pair.Key, pair => JsonSerializer.SerializeToElement(pair.Value), StringComparer.Ordinal);
        _random = random;
        _sequence = sequence;
        return new SimulatorActionPlan(nextState, updated, outgoing.ToImmutable(), PostCommitActions: postCommitActions.ToImmutable(), ScheduledEvents: scheduledEvents.ToImmutable());
    }

    private SimulatorActionPlan ResponsePlan(JsonObject response, SimulatorSnapshot snapshot, ProtocolMessage message, IReadOnlyDictionary<string, JsonElement>? parameters, CancellationToken cancellationToken)
    {
        return Execute([], response, null, snapshot, message, parameters, cancellationToken);
    }

    private TransportEnvelope CreateResponse(JsonObject spec, SimulatorSnapshot snapshot, Dictionary<string, JsonNode?> variables, ProtocolMessage? message, IReadOnlyDictionary<string, JsonElement>? parameters, ref ulong random, ref long sequence)
    {
        ImmutableDictionary<string, string>.Builder metadata = ImmutableDictionary.CreateBuilder<string, string>(StringComparer.OrdinalIgnoreCase);
        byte[] body;
        if (spec["body"] is JsonNode jsonBody)
        {
            JsonNode? rendered = RenderNode(jsonBody, snapshot, variables, message, parameters, ref random, ref sequence);
            body = JsonSerializer.SerializeToUtf8Bytes(rendered);
            metadata["simukit.response.statusCode"] = (spec["statusCode"]?.GetValue<int>() ?? 200).ToString(CultureInfo.InvariantCulture);
            if (spec["contentType"] is JsonValue ct)
            {
                metadata["simukit.response.contentType"] = ct.GetValue<string>();
            }

            if (spec["headers"] is JsonObject headers)
            {
                foreach (KeyValuePair<string, JsonNode?> header in headers)
                {
                    metadata[$"simukit.response.header.{header.Key}"] = header.Value?.ToString() ?? string.Empty;
                }
            }
        }
        else
        {
            string encoding = spec["encoding"]?.GetValue<string>() ?? "utf8";
            string rendered = Interpolate(spec["value"]?.ToString() ?? string.Empty, snapshot, variables, message, parameters, ref random, ref sequence);
            body = encoding.ToLowerInvariant() switch
            {
                "hex" => Convert.FromHexString(string.Concat(rendered.Where(c => !char.IsWhiteSpace(c)))),
                "base64" => Convert.FromBase64String(rendered),
                "ascii" => Encoding.GetEncoding(20127, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback).GetBytes(rendered),
                "utf8" => Encoding.UTF8.GetBytes(rendered),
                _ => throw new InvalidOperationException($"Unsupported response encoding '{encoding}'.")
            };
            metadata["simukit.applyFraming"] = (spec["applyFraming"]?.GetValue<bool>() ?? true).ToString().ToLowerInvariant();
        }

        if (spec["delayMs"] is JsonValue delay && delay.TryGetValue<int>(out int delayMs))
        {
            metadata["simukit.send.delayMs"] = delayMs.ToString(CultureInfo.InvariantCulture);
        }

        return new TransportEnvelope("simukit.behavior", body, correlationId: message?.CorrelationId, metadata: metadata.ToImmutable());
    }

    private JsonNode? RenderNode(JsonNode? node, SimulatorSnapshot snapshot, Dictionary<string, JsonNode?> variables, ProtocolMessage? message, IReadOnlyDictionary<string, JsonElement>? parameters, ref ulong random, ref long sequence)
    {
        if (node is JsonObject obj)
        {
            JsonObject result = new JsonObject();
            foreach (KeyValuePair<string, JsonNode?> pair in obj)
            {
                result[pair.Key] = RenderNode(pair.Value, snapshot, variables, message, parameters, ref random, ref sequence);
            }

            return result;
        }

        if (node is JsonArray array)
        {
            JsonArray result = new JsonArray();
            foreach (JsonNode? item in array)
            {
                result.Add(RenderNode(item, snapshot, variables, message, parameters, ref random, ref sequence));
            }

            return result;
        }

        if (node is JsonValue value && value.TryGetValue<string>(out string? text))
        {
            if (text.StartsWith("${", StringComparison.Ordinal) && text.EndsWith('}') && text.IndexOf("${", 2, StringComparison.Ordinal) < 0)
            {
                return Evaluate(text[2..^1], snapshot, variables, message, parameters, ref random, ref sequence);
            }

            return JsonValue.Create(Interpolate(text, snapshot, variables, message, parameters, ref random, ref sequence));
        }

        return node?.DeepClone();
    }

    private JsonNode? EvaluateNode(JsonNode? node, SimulatorSnapshot snapshot, Dictionary<string, JsonNode?> variables, ProtocolMessage? message, IReadOnlyDictionary<string, JsonElement>? parameters, ref ulong random, ref long sequence)
    {
        if (node is JsonValue value && value.TryGetValue<string>(out string? text) && text.Contains("${", StringComparison.Ordinal))
        {
            if (text.StartsWith("${", StringComparison.Ordinal) && text.EndsWith('}') && text.IndexOf("${", 2, StringComparison.Ordinal) < 0)
            {
                return Evaluate(text[2..^1], snapshot, variables, message, parameters, ref random, ref sequence);
            }

            return JsonValue.Create(Interpolate(text, snapshot, variables, message, parameters, ref random, ref sequence));
        }

        return node?.DeepClone();
    }
    private string EvaluateString(JsonNode? node, SimulatorSnapshot snapshot, Dictionary<string, JsonNode?> variables, ProtocolMessage? message, IReadOnlyDictionary<string, JsonElement>? parameters, ref ulong random, ref long sequence)
    {
        return EvaluateNode(node, snapshot, variables, message, parameters, ref random, ref sequence)?.GetValue<string>() ?? string.Empty;
    }

    private string Interpolate(string input, SimulatorSnapshot snapshot, Dictionary<string, JsonNode?> variables, ProtocolMessage? message, IReadOnlyDictionary<string, JsonElement>? parameters, ref ulong random, ref long sequence)
    {
        if (input.Length > 16384)
        {
            throw new InvalidOperationException("Template exceeds 16384 characters.");
        }

        StringBuilder output = new StringBuilder();
        int index = 0;
        int count = 0;
        while (index < input.Length)
        {
            if (input.AsSpan(index).StartsWith("$${", StringComparison.Ordinal))
            {
                output.Append("${");
                index += 3;
                continue;
            }

            if (input.AsSpan(index).StartsWith("${", StringComparison.Ordinal))
            {
                int end = input.IndexOf('}', index + 2);
                if (end < 0)
                {
                    throw new InvalidOperationException("Unclosed template expression.");
                }

                if (++count > 64)
                {
                    throw new InvalidOperationException("Template exceeds 64 expressions.");
                }

                JsonNode? result = Evaluate(input[(index + 2)..end], snapshot, variables, message, parameters, ref random, ref sequence);
                output.Append(result is JsonValue jv && jv.TryGetValue<string>(out string? str) ? str : result?.ToJsonString() ?? "null");
                index = end + 1;
            }
            else
            {
                output.Append(input[index++]);
            }
        }

        return output.ToString();
    }
    private JsonNode? Evaluate(string expression, SimulatorSnapshot snapshot, Dictionary<string, JsonNode?> variables, ProtocolMessage? message, IReadOnlyDictionary<string, JsonElement>? parameters, ref ulong random, ref long sequence)
    {
        if (expression.Length > 1024)
        {
            throw new InvalidOperationException("Expression exceeds 1024 characters.");
        }

        string value = expression.Trim();
        if (value.StartsWith("hex8(", StringComparison.Ordinal) && value.EndsWith(')'))
        {
            double n = Resolve(value[5..^1], snapshot, variables, message, parameters, ref random, ref sequence)?.GetValue<double>() ?? throw new InvalidOperationException("hex8 requires a number.");
            if (n is < 0 or > 255 || n != Math.Truncate(n))
            {
                throw new InvalidOperationException("hex8 requires an integer from 0 through 255.");
            }

            return JsonValue.Create(((int)n).ToString("X2", CultureInfo.InvariantCulture));
        }

        if (value == "uuid()")
        {
            sequence++;
            Span<byte> bytes = stackalloc byte[16];
            BitConverter.TryWriteBytes(bytes, random);
            BitConverter.TryWriteBytes(bytes[8..], sequence);
            random = Next(ref random);
            return JsonValue.Create(new Guid(bytes).ToString("D"));
        }

        if (value == "utcNow()")
        {
            return JsonValue.Create(_clock.GetUtcNow().ToString("O", CultureInfo.InvariantCulture));
        }

        if (value == "sequence()")
        {
            return JsonValue.Create(++sequence);
        }

        if (value == "random()")
        {
            return JsonValue.Create((Next(ref random) >> 11) * (1.0 / (1UL << 53)));
        }

        if (value.StartsWith("variables.", StringComparison.Ordinal))
        {
            return variables.TryGetValue(value[10..], out JsonNode? variable) ? variable?.DeepClone() : throw new InvalidOperationException($"Unknown variable '{value[10..]}'.");
        }

        if (value == "state")
        {
            return JsonValue.Create(snapshot.State);
        }

        if (value == "simulator.id")
        {
            return JsonValue.Create(_simulatorId);
        }

        if (value.StartsWith("parameters.", StringComparison.Ordinal))
        {
            return parameters is not null && parameters.TryGetValue(value[11..], out JsonElement parameter) ? JsonNode.Parse(parameter.GetRawText()) : throw new InvalidOperationException("Unknown event parameter.");
        }

        if (value.StartsWith("request.body.", StringComparison.Ordinal))
        {
            return ResolvePath(message?.Payload, value[13..]);
        }

        if (value.StartsWith("request.route.", StringComparison.Ordinal))
        {
            return ResolveMetadataJson(message, "simukit.http.route.", value[14..]);
        }

        if (value.StartsWith("request.query.", StringComparison.Ordinal))
        {
            return ResolveMetadataJson(message, "simukit.http.query.", value[14..]);
        }

        if (value.StartsWith("request.header.", StringComparison.Ordinal))
        {
            return ResolveMetadataJson(message, "simukit.http.header.", value[15..]);
        }

        if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double number))
        {
            return JsonValue.Create(number);
        }

        if (bool.TryParse(value, out bool boolean))
        {
            return JsonValue.Create(boolean);
        }

        if (value == "null")
        {
            return null;
        }

        if (value.Length >= 2 && value[0] == '\'' && value[^1] == '\'')
        {
            return JsonValue.Create(value[1..^1]);
        }

        throw new InvalidOperationException($"Unsupported expression '{value}'.");
    }
    private JsonNode? Resolve(string expression, SimulatorSnapshot snapshot, Dictionary<string, JsonNode?> variables, ProtocolMessage? message, IReadOnlyDictionary<string, JsonElement>? parameters, ref ulong random, ref long sequence)
    {
        return Evaluate(expression, snapshot, variables, message, parameters, ref random, ref sequence);
    }

    private static JsonNode? ResolvePath(JsonElement? root, string path)
    {
        if (root is null)
        {
            throw new InvalidOperationException("Request body is not JSON.");
        }

        JsonNode? current = JsonNode.Parse(root.Value.GetRawText());
        foreach (string segment in path.Split('.', StringSplitOptions.RemoveEmptyEntries))
        {
            current = current is JsonObject o ? o[segment] : null;
        }

        return current?.DeepClone() ?? throw new InvalidOperationException($"Unknown request body path '{path}'.");
    }
    private static JsonNode? ResolveMetadataJson(ProtocolMessage? message, string prefix, string name)
    {
        if (message is null || !message.Metadata.TryGetValue(prefix + name, out string? json))
        {
            throw new InvalidOperationException($"Unknown request metadata '{name}'.");
        }

        JsonNode? value = JsonNode.Parse(json);
        return value is JsonArray values ? values.FirstOrDefault()?.DeepClone() : value?.DeepClone();
    }
    private static ulong Next(ref ulong state)
    {
        state ^= state << 13;
        state ^= state >> 7;
        state ^= state << 17;
        return state;
    }
    private static bool SameType(JsonNode? declared, JsonNode? value)
    {
        using JsonDocument left = JsonDocument.Parse(declared?.ToJsonString() ?? "null");
        using JsonDocument right = JsonDocument.Parse(value?.ToJsonString() ?? "null");
        JsonValueKind declaredKind = left.RootElement.ValueKind;
        JsonValueKind assignedKind = right.RootElement.ValueKind;
        return declaredKind == JsonValueKind.Null || declaredKind == assignedKind ||
            ((declaredKind is JsonValueKind.True or JsonValueKind.False) && (assignedKind is JsonValueKind.True or JsonValueKind.False));
    }
    private static ulong StableHash(string value)
    {
        ulong hash = 14695981039346656037UL;
        foreach (byte b in Encoding.UTF8.GetBytes(value))
        {
            hash = (hash ^ b) * 1099511628211UL;
        }

        return hash;
    }
    private static string RequiredString(JsonObject obj, string name)
    {
        return obj[name]?.GetValue<string>() ?? throw new InvalidOperationException($"Action requires '{name}'.");
    }

    private sealed class Profile
    {
        public required List<Rule> Rules
        {
            get; init;
        }
        public required List<EventDefinition> Events
        {
            get; init;
        }
        public required JsonObject Variables
        {
            get; init;
        }
        public required HashSet<string> States
        {
            get; init;
        }
        public required ulong Seed
        {
            get; init;
        }
        public JsonObject? DefaultResponse
        {
            get; init;
        }
        public BoundedScriptOptions? Scripting { get; private init; }
        public static Profile ParseFromContextRequired(SimulatorContext context, Profile? existing)
        {
            return existing ?? throw new InvalidOperationException("Call ValidateProfile with the full simulator document before InitializeAsync.");
        }

        public static Profile Parse(JsonElement document, List<Diagnostic> diagnostics)
        {
            if (document.ValueKind != JsonValueKind.Object)
            {
                throw new JsonException("Simulator profile must be a JSON object.");
            }

            JsonObject root = JsonNode.Parse(document.GetRawText())!.AsObject();
            JsonObject behavior = root["behavior"]?.AsObject() ?? throw new JsonException("Profile behavior object is required.");
            HashSet<string> states = (behavior["states"]?.AsArray() ?? new JsonArray()).Select(node => node?.GetValue<string>() ?? string.Empty).ToHashSet(StringComparer.Ordinal);
            string initial = behavior["initialState"]?.GetValue<string>() ?? string.Empty;
            if (states.Count == 0 || !states.Contains(initial))
            {
                diagnostics.Add(Error("BEHAVIOR_STATE_INVALID", "initialState must name a declared state.", "/behavior/initialState"));
            }

            JsonArray? stateNodes = behavior["states"] as JsonArray;
            if (stateNodes is not null && stateNodes.Count != states.Count)
            {
                diagnostics.Add(Error("BEHAVIOR_STATE_DUPLICATE", "State names must be unique.", "/behavior/states"));
            }

            JsonObject vars = behavior["variables"]?.AsObject() ?? new JsonObject();
            BoundedScriptOptions? scripting = BoundedScriptOptions.Parse(behavior["scripting"] as JsonObject, diagnostics);
            List<Rule> rules = new List<Rule>();
            int index = 0;
            foreach (JsonNode? node in root["rules"]?.AsArray() ?? new JsonArray())
            {
                if (node is not JsonObject rule)
                {
                    diagnostics.Add(Error("BEHAVIOR_RULE_INVALID", "Rule must be an object.", "/rules"));
                    continue;
                }

                JsonObject match = rule["match"]?.AsObject() ?? new JsonObject();
                List<Condition> conditions = ReadObjects(rule["conditions"]).Select(Condition.Parse).ToList();
                List<JsonObject> actions = ReadObjects(rule["actions"]);
                ValidateActions(actions, vars, states, diagnostics, $"/rules/{index}/actions", scripting is not null);
                string? transition = rule["transitionTo"]?.GetValue<string>();
                if (transition is not null && !states.Contains(transition))
                {
                    diagnostics.Add(Error("BEHAVIOR_TRANSITION_INVALID", $"Undeclared transition state '{transition}'.", $"/rules/{index}/transitionTo"));
                }

                rules.Add(new Rule(rule["id"]?.GetValue<string>() ?? $"rule-{index}", rule["priority"]?.GetValue<int>() ?? 0,
                    !rule.TryGetPropertyValue("enabled", out JsonNode? enabled) || enabled?.GetValue<bool>() != false,
                    index++, match, conditions, actions, rule["response"]?.AsObject()?.DeepClone().AsObject(), transition));
            }

            List<EventDefinition> events = new List<EventDefinition>();
            foreach (JsonNode? node in root["events"]?.AsArray() ?? new JsonArray())
            {
                if (node is JsonObject ev)
                {
                    List<JsonObject> actions = ReadObjects(ev["actions"]);
                    ValidateActions(actions, vars, states, diagnostics, "/events/actions", scripting is not null);
                    events.Add(new EventDefinition(ev["id"]?.GetValue<string>() ?? "", ev["requiredState"]?.GetValue<string>(), ev["parameters"]?.AsObject() ?? new JsonObject(), actions));
                }
            }

            foreach (EventDefinition ev in events)
            {
                if (ev.RequiredState is not null && !states.Contains(ev.RequiredState))
                {
                    diagnostics.Add(Error("BEHAVIOR_EVENT_STATE_INVALID", $"Event '{ev.Id}' requires undeclared state '{ev.RequiredState}'.", "/events"));
                }
            }

            HashSet<string> eventIds = events.Select(ev => ev.Id).ToHashSet(StringComparer.Ordinal);
            IEnumerable<(List<JsonObject> Actions, string Pointer)> allActions = rules.SelectMany(rule => new[] { (rule.Actions, $"/rules/{rule.Index}/actions") })
                .Concat(events.Select((ev, eventIndex) => (ev.Actions, $"/events/{eventIndex}/actions")));
            foreach ((List<JsonObject> actions, string pointer) in allActions)
            {
                for (int actionIndex = 0; actionIndex < actions.Count; actionIndex++)
                {
                    JsonObject action = actions[actionIndex];
                    if (action["type"]?.GetValue<string>() == "scheduleEvent" && action["event"] is JsonValue eventValue && eventValue.TryGetValue<string>(out string? scheduledId) && !eventIds.Contains(scheduledId))
                    {
                        diagnostics.Add(Error("BEHAVIOR_EVENT_UNKNOWN", $"Scheduled action references undeclared event '{scheduledId}'.", $"{pointer}/{actionIndex}/event"));
                    }
                }
            }

            foreach (string? name in events.Select(e => e.Id).Distinct(StringComparer.Ordinal).Where(name => events.Count(e => e.Id == name) > 1))
            {
                diagnostics.Add(Error("BEHAVIOR_EVENT_DUPLICATE", $"Duplicate event '{name}'.", "/events"));
            }

            ulong seed = behavior["randomSeed"]?.GetValue<ulong>() ?? 0xD1B54A32D192ED03UL;
            return new Profile { Rules = rules.OrderByDescending(rule => rule.Priority).ThenBy(rule => rule.Index).ToList(), Events = events, Variables = vars, States = states, Seed = seed, DefaultResponse = root["defaultResponse"]?.AsObject()?.DeepClone().AsObject(), Scripting = scripting };
        }
        private static List<JsonObject> ReadObjects(JsonNode? value)
        {
            return (value as JsonArray ?? new JsonArray()).OfType<JsonObject>().Select(o => (JsonObject)o.DeepClone()).ToList();
        }

        private static void ValidateActions(List<JsonObject> actions, JsonObject variables, HashSet<string> states, List<Diagnostic> diagnostics, string pointer, bool scriptingEnabled)
        {
            for (int index = 0; index < actions.Count; index++)
            {
                JsonObject action = actions[index];
                string? type = action["type"]?.GetValue<string>();
                if (type is not ("setVariable" or "increment" or "setState" or "send" or "callback" or "script" or "plugin" or "scheduleEvent"))
                {
                    diagnostics.Add(Error("BEHAVIOR_ACTION_UNSUPPORTED", $"Unsupported or missing action type '{type}'.", $"{pointer}/{index}/type"));
                }

                if (type is "setVariable" or "increment" &&
                    (action["variable"] is not JsonValue variable || !variable.TryGetValue<string>(out string? variableName) || !variables.ContainsKey(variableName)))
                {
                    diagnostics.Add(Error("BEHAVIOR_VARIABLE_UNKNOWN", "Action references an undeclared variable.", $"{pointer}/{index}/variable"));
                }

                if (type == "script" &&
                    (action["variable"] is not JsonValue scriptVariable || !scriptVariable.TryGetValue<string>(out string? scriptVariableName) || !variables.ContainsKey(scriptVariableName) || action["expression"] is not JsonValue expression || !expression.TryGetValue<string>(out string? scriptExpression) || string.IsNullOrWhiteSpace(scriptExpression) || scriptExpression.Length > 4096))
                {
                    diagnostics.Add(Error("BEHAVIOR_SCRIPT_INVALID", "Script action requires a declared target variable and an expression of 1 to 4096 characters.", $"{pointer}/{index}"));
                }

                if (type == "script" && !scriptingEnabled)
                {
                    diagnostics.Add(Error("BEHAVIOR_SCRIPT_OPT_IN", "Script action requires explicit behavior.scripting opt-in.", $"{pointer}/{index}"));
                }

                if (type == "callback" &&
                    (action["target"] is not JsonValue target || !target.TryGetValue<string>(out string? targetId) || string.IsNullOrWhiteSpace(targetId) || action["body"] is null))
                {
                    diagnostics.Add(Error("BEHAVIOR_CALLBACK_INVALID", "Callback action requires a target ID and body; the transport must separately allowlist the target.", $"{pointer}/{index}"));
                }

                if (type == "plugin" &&
                    (action["plugin"] is not JsonValue plugin || !plugin.TryGetValue<string>(out string? pluginId) || string.IsNullOrWhiteSpace(pluginId) ||
                     action["settings"] is not JsonObject))
                {
                    diagnostics.Add(Error("BEHAVIOR_PLUGIN_ACTION_INVALID", "Plugin action requires a registered plugin ID and an object-valued settings property.", $"{pointer}/{index}"));
                }

                if (type == "scheduleEvent" &&
                    (action["event"] is not JsonValue eventNameValue || !eventNameValue.TryGetValue<string>(out string? eventName) || string.IsNullOrWhiteSpace(eventName) ||
                     action["delayMs"] is not JsonValue delayValue || !delayValue.TryGetValue<int>(out int delayMs) || delayMs < 0 || delayMs > (int)ScheduledSimulatorEvent.MaximumDelay.TotalMilliseconds ||
                     action["parameters"] is not JsonObject))
                {
                    diagnostics.Add(Error("BEHAVIOR_SCHEDULED_EVENT_INVALID", "Scheduled event action requires an event ID, an object-valued parameters property, and delayMs between 0 and 86400000.", $"{pointer}/{index}"));
                }

                if (type == "setState" && action["value"] is JsonValue stateValue && stateValue.TryGetValue<string>(out string? state) && !state.Contains("$" + "{", StringComparison.Ordinal) && !states.Contains(state))
                {
                    diagnostics.Add(Error("BEHAVIOR_STATE_INVALID", $"Undeclared state '{state}'.", $"{pointer}/{index}/value"));
                }
            }
        }
        private static Diagnostic Error(string code, string message, string pointer)
        {
            return new(code, DiagnosticSeverity.Error, message, JsonPointer: pointer);
        }
    }

    private sealed record Rule(string Id, int Priority, bool Enabled, int Index, JsonObject Match, List<Condition> Conditions, List<JsonObject> Actions, JsonObject? Response, string? Transition)
    {
        public bool TryMatch(ProtocolMessage message, out ProtocolMessage matched)
        {
            matched = message;
            ImmutableDictionary<string, string>.Builder captures = ImmutableDictionary.CreateBuilder<string, string>(StringComparer.Ordinal);
            if (Match["type"]?.GetValue<string>() == "hex")
            {
                try
                {
                    return Convert.ToHexString(message.RawFrame.AsSpan()) == Convert.ToHexString(Convert.FromHexString(string.Concat((Match["value"]?.GetValue<string>() ?? "").Where(c => !char.IsWhiteSpace(c)))));
                }
                catch (FormatException) { return false; }
            }

            if (Match["type"]?.GetValue<string>() == "ascii")
            {
                return Encoding.ASCII.GetString(message.RawFrame.AsSpan()) == Match["value"]?.GetValue<string>();
            }

            if (Match["method"] is JsonValue method && !StringComparer.OrdinalIgnoreCase.Equals(message.Metadata.GetValueOrDefault("method"), method.GetValue<string>()))
            {
                return false;
            }

            if (Match["path"] is JsonValue path && !TryMatchPath(path.GetValue<string>(), message.Metadata.GetValueOrDefault("path") ?? string.Empty, captures))
            {
                return false;
            }

            if (Match["contentType"] is JsonValue contentType &&
                !StringComparer.OrdinalIgnoreCase.Equals(NormalizeMediaType(message.Metadata.GetValueOrDefault("simukit.http.contentType")), NormalizeMediaType(contentType.GetValue<string>())))
            {
                return false;
            }

            if (Match["query"] is JsonObject query && !MatchMultiValues(message.Metadata.GetValueOrDefault("simukit.http.query"), query))
            {
                return false;
            }

            if (Match["headers"] is JsonObject headers && !MatchMultiValues(message.Metadata.GetValueOrDefault("simukit.http.headers"), headers, StringComparer.OrdinalIgnoreCase))
            {
                return false;
            }

            if (Match["body"] is JsonArray tests)
            {
                foreach (JsonObject test in tests.OfType<JsonObject>())
                {
                    string pathText = test["jsonPath"]?.GetValue<string>() ?? "";
                    if (!pathText.StartsWith("$.", StringComparison.Ordinal))
                    {
                        return false;
                    }

                    JsonNode? node;
                    try
                    {
                        node = ResolvePath(message.Payload, pathText[2..]);
                    }
                    catch (InvalidOperationException) { return false; }

                    JsonNode? expected = test["value"];
                    string comparison = test["operator"]?.GetValue<string>() ?? "equals";
                    try
                    {
                        bool matches = comparison switch
                        {
                            "greaterThan" => node?.GetValue<double>() > expected?.GetValue<double>(),
                            "lessThan" => node?.GetValue<double>() < expected?.GetValue<double>(),
                            "notEquals" => node?.ToJsonString() != expected?.ToJsonString(),
                            _ => node?.ToJsonString() == expected?.ToJsonString()
                        };
                        if (!matches)
                        {
                            return false;
                        }
                    }
                    catch (InvalidOperationException) { return false; }
                }
            }

            if (Match["type"] is null && Match["method"] is null && Match["path"] is null && Match["query"] is null && Match["headers"] is null)
            {
                return false;
            }

            if (captures.Count > 0)
            {
                matched = new ProtocolMessage(message.ProtocolId, message.Command, message.RawFrame, message.Payload,
                message.Metadata.SetItems(captures), message.CorrelationId);
            }

            return true;
        }

        private static bool MatchMultiValues(string? metadata, JsonObject expected, StringComparer? comparer = null)
        {
            if (metadata is null)
            {
                return false;
            }

            try
            {
                using JsonDocument document = JsonDocument.Parse(metadata);
                foreach (KeyValuePair<string, JsonNode?> pair in expected)
                {
                    if (!document.RootElement.TryGetProperty(pair.Key, out JsonElement values) || values.ValueKind != JsonValueKind.Array)
                    {
                        return false;
                    }

                    IEnumerable<string> candidates = values.EnumerateArray().Select(value => value.GetString() ?? string.Empty);
                    string wanted = pair.Value?.GetValue<string>() ?? string.Empty;
                    if (!candidates.Any(value => (comparer ?? StringComparer.Ordinal).Equals(value, wanted)))
                    {
                        return false;
                    }
                }

                return true;
            }
            catch (JsonException) { return false; }
        }

        private static string NormalizeMediaType(string? value)
        {
            return value?.Split(';', 2)[0].Trim() ?? string.Empty;
        }

        private static bool TryMatchPath(string pattern, string actual, ImmutableDictionary<string, string>.Builder captures)
        {
            string[] expectedSegments = pattern.Split('/', StringSplitOptions.RemoveEmptyEntries);
            string[] actualSegments = actual.Split('/', StringSplitOptions.RemoveEmptyEntries);
            if (expectedSegments.Length != actualSegments.Length)
            {
                return false;
            }

            for (int index = 0; index < expectedSegments.Length; index++)
            {
                string expected = expectedSegments[index];
                if (expected.Length > 2 && expected[0] == '{' && expected[^1] == '}')
                {
                    string name = expected[1..^1];
                    if (!name.All(character => char.IsAsciiLetterOrDigit(character) || character is '_' or '-'))
                    {
                        return false;
                    }

                    captures["simukit.http.route." + name] = JsonSerializer.Serialize(actualSegments[index]);
                }
                else if (!StringComparer.Ordinal.Equals(expected, actualSegments[index]))
                {
                    return false;
                }
            }

            return pattern.StartsWith('/') == actual.StartsWith('/');
        }
    }
    private sealed record Condition(string? State, string? Variable, string? Operator, JsonNode? Value)
    {
        public static Condition Parse(JsonObject obj)
        {
            return new(obj["state"]?.GetValue<string>(), obj["variable"]?.GetValue<string>(), obj["operator"]?.GetValue<string>(), obj["value"]?.DeepClone());
        }

        public bool Matches(SimulatorSnapshot snapshot)
        {
            if (State is not null)
            {
                return StringComparer.Ordinal.Equals(State, snapshot.State);
            }

            if (Variable is null || !snapshot.Variables.TryGetValue(Variable, out JsonElement value))
            {
                return false;
            }

            JsonNode? actual = JsonNode.Parse(value.GetRawText());
            JsonNode? expected = Value;
            bool equal = actual?.ToJsonString() == expected?.ToJsonString();
            return Operator switch
            {
                null or "equals" => equal,
                "notEquals" => !equal,
                "greaterThan" => actual?.GetValue<double>() > expected?.GetValue<double>(),
                "lessThan" => actual?.GetValue<double>() < expected?.GetValue<double>(),
                _ => false
            };
        }
    }
    private sealed record EventDefinition(string Id, string? RequiredState, JsonObject Parameters, List<JsonObject> Actions)
    {
        public void ValidateParameters(ImmutableDictionary<string, JsonElement> supplied)
        {
            foreach (KeyValuePair<string, JsonElement> pair in supplied)
            {
                if (!Parameters.ContainsKey(pair.Key))
                {
                    throw new InvalidOperationException($"Unknown parameter '{pair.Key}' for event '{Id}'.");
                }
            }

            foreach (KeyValuePair<string, JsonNode?> pair in Parameters)
            {
                if (!supplied.TryGetValue(pair.Key, out JsonElement value))
                {
                    throw new InvalidOperationException($"Missing event parameter '{pair.Key}'.");
                }

                string? type = pair.Value?["type"]?.GetValue<string>();
                bool valid = type switch
                {
                    "integer" => value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out _),
                    "number" => value.ValueKind == JsonValueKind.Number,
                    "boolean" => value.ValueKind is JsonValueKind.True or JsonValueKind.False,
                    "string" => value.ValueKind == JsonValueKind.String,
                    _ => false
                };
                if (!valid)
                {
                    throw new InvalidOperationException($"Event parameter '{pair.Key}' must have type '{type}'.");
                }

                if (pair.Value?["allowedValues"] is JsonArray allowed && !allowed.Any(item => item?.ToJsonString() == JsonNode.Parse(value.GetRawText())?.ToJsonString()))
                {
                    throw new InvalidOperationException($"Event parameter '{pair.Key}' has a disallowed value.");
                }
            }
        }
    }
}
