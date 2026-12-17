// -----------------------------------------------------------------------
//  <copyright file="SimulatorProfileOverrideBuilder.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Text.Json;
using System.Text.Json.Nodes;

namespace SimuKit.Testing;

/// <summary>Creates a configuration-only JSON patch without mutating a source profile.</summary>
public sealed class SimulatorProfileOverrideBuilder
{
    private readonly JsonObject _patch = new();

    /// <summary>Sets one declared generic-behavior variable in the test session.</summary>
    public SimulatorProfileOverrideBuilder SetVariable<T>(string name, T value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        JsonObject behavior = GetOrCreate(_patch, "behavior");
        JsonObject variables = GetOrCreate(behavior, "variables");
        variables[name] = JsonSerializer.SerializeToNode(value);
        return this;
    }

    /// <summary>Sets an opaque transport setting in this test session.</summary>
    public SimulatorProfileOverrideBuilder SetTransportSetting<T>(string name, T value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        JsonObject transport = GetOrCreate(_patch, "transport");
        JsonObject settings = GetOrCreate(transport, "settings");
        settings[name] = JsonSerializer.SerializeToNode(value);
        return this;
    }

    /// <summary>Selects an explicit virtual-port provider and its provider-specific settings.</summary>
    public SimulatorProfileOverrideBuilder SetVirtualPortProvider(string providerId, object? providerSettings = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(providerId);
        JsonObject transport = GetOrCreate(_patch, "transport");
        JsonObject virtualPort = GetOrCreate(transport, "virtualPort");
        virtualPort["plugin"] = providerId;
        if (providerSettings is not null)
        {
            JsonObject providers = GetOrCreate(virtualPort, "providerSettings");
            providers[providerId] = JsonSerializer.SerializeToNode(providerSettings);
        }

        return this;
    }

    /// <summary>Sets or replaces an arbitrary profile object overlay.</summary>
    public SimulatorProfileOverrideBuilder Apply(JsonElement patch)
    {
        if (patch.ValueKind != JsonValueKind.Object)
        {
            throw new ArgumentException("A profile patch must be a JSON object.", nameof(patch));
        }

        JsonObject source = JsonNode.Parse(patch.GetRawText()) as JsonObject ?? throw new ArgumentException("A profile patch must be a JSON object.", nameof(patch));
        foreach ((string? key, JsonNode? value) in source)
        {
            _patch[key] = value?.DeepClone();
        }

        return this;
    }

    internal JsonElement Build()
    {
        using JsonDocument document = JsonDocument.Parse(_patch.ToJsonString());
        return document.RootElement.Clone();
    }

    private static JsonObject GetOrCreate(JsonObject parent, string name)
    {
        if (parent[name] is JsonObject child)
        {
            return child;
        }

        child = new JsonObject();
        parent[name] = child;
        return child;
    }
}
