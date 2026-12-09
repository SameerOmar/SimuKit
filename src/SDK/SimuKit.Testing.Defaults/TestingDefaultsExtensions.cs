// -----------------------------------------------------------------------
//  <copyright file="TestingDefaultsExtensions.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Collections.Immutable;
using System.Reflection;
using System.Text.Json;
using SimuKit.Abstractions.Plugins;
using SimuKit.Configuration;
using SimuKit.Defaults;

namespace SimuKit.Testing.Defaults;

/// <summary>Composition-root conveniences for using the default SimuKit plugin set with the testing SDK.</summary>
public static class TestingDefaultsExtensions
{
    private static readonly Lazy<ImmutableDictionary<Uri, JsonElement>> Schemas = new(LoadSchemas, LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>
    /// Registers the default plugin composition and locally embedded settings schemas.
    /// Additional plugins are explicit trusted code and are never discovered from profile JSON.
    /// </summary>
    public static SimuKitHostBuilder AddDefaultPlugins(this SimuKitHostBuilder builder, IEnumerable<ISimulatorPlugin>? additionalTrustedPlugins = null)
    {
        ArgumentNullException.ThrowIfNull(builder);
        DefaultPluginSet pluginSet = DefaultPluginSet.Create(null, additionalTrustedPlugins ?? []);
        return builder.UseOwnedResolver(pluginSet.Catalog, pluginSet)
            .WithConfigurationOptions(new ConfigurationLoadOptions(pluginSettingsSchemas: Schemas.Value));
    }

    private static ImmutableDictionary<Uri, JsonElement> LoadSchemas()
    {
        ImmutableDictionary<Uri, JsonElement>.Builder schemas = ImmutableDictionary.CreateBuilder<Uri, JsonElement>();
        Assembly assembly = Assembly.GetExecutingAssembly();
        foreach (string? name in assembly.GetManifestResourceNames().Where(name => name.EndsWith(".schema.json", StringComparison.Ordinal)))
        {
            using Stream stream = assembly.GetManifestResourceStream(name) ?? throw new InvalidOperationException($"Embedded settings schema '{name}' is missing.");
            using JsonDocument document = JsonDocument.Parse(stream);
            if (!document.RootElement.TryGetProperty("$id", out JsonElement id) || !Uri.TryCreate(id.GetString(), UriKind.Absolute, out Uri? schemaId))
            {
                throw new InvalidOperationException($"Embedded settings schema '{name}' has no absolute $id.");
            }

            schemas.Add(schemaId, document.RootElement.Clone());
        }

        return schemas.ToImmutable();
    }
}
