// -----------------------------------------------------------------------
//  <copyright file="CliRuntime.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Collections.Immutable;
using System.Text.Json;
using SimuKit.Abstractions.Plugins;
using SimuKit.Configuration;
using SimuKit.Defaults;
using SimuKit.VirtualPort.Providers;

namespace SimuKit.Cli;

internal static class CliRuntime
{
    public static DefaultPluginSet CreatePluginSet()
    {
        return DefaultPluginSet.Create(null, [new SerialLoomVirtualPortPlugin(), new SocatVirtualPortPlugin()]);
    }

    public static ConfigurationLoadOptions CreateConfigurationOptions(IExtensionResolver resolver)
    {
        ImmutableDictionary<Uri, JsonElement>.Builder schemas = ImmutableDictionary.CreateBuilder<Uri, JsonElement>();
        string schemaDirectory = Path.Combine(AppContext.BaseDirectory, "schemas");
        if (!Directory.Exists(schemaDirectory))
        {
            throw new DirectoryNotFoundException("The CLI schema directory is missing from its application output.");
        }

        foreach (string path in Directory.EnumerateFiles(schemaDirectory, "*.schema.json", SearchOption.TopDirectoryOnly))
        {
            using JsonDocument schema = JsonDocument.Parse(File.ReadAllBytes(path));
            if (schema.RootElement.TryGetProperty("$id", out JsonElement id) && Uri.TryCreate(id.GetString(), UriKind.Absolute, out Uri? uri))
            {
                schemas[uri] = schema.RootElement.Clone();
            }
        }

        return new ConfigurationLoadOptions(extensionResolver: resolver, pluginSettingsSchemas: schemas.ToImmutable());
    }
}
