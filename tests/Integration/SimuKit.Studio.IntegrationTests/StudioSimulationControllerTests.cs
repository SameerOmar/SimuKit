// -----------------------------------------------------------------------
//  <copyright file="StudioSimulationControllerTests.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using SimuKit.Defaults;
using SimuKit.Studio.Core;
using System.Text.Json;
using Xunit;

namespace SimuKit.Studio.IntegrationTests;

/// <summary>Exercises Studio's controller against the real engine and static plugin composition.</summary>
public sealed class StudioSimulationControllerTests
{
    /// <summary>Starts a real workspace and releases the runtime endpoint on stop.</summary>
    [Fact]
    public async Task StartAndStopRunsRealEngineSession()
    {
        using DefaultPluginSet plugins = DefaultPluginSet.Create();
        StudioSimulationController controller = new(plugins.Catalog, LoadSchemas());
        string workspace = Path.Combine(AppContext.BaseDirectory, "profiles", "server-demo.json");
        try
        {
            StudioSessionSnapshot snapshot = await controller.StartAsync(workspace).ConfigureAwait(true);
            Assert.Equal("Running", snapshot.Lifecycle, ignoreCase: true);
            Assert.Contains(snapshot.Devices, device => device.Id == "payment-terminal");

            await controller.StopAsync().ConfigureAwait(true);
            Assert.Null(controller.GetSnapshot());
        }
        finally { await controller.DisposeAsync().ConfigureAwait(true); }
    }

    private static IReadOnlyDictionary<Uri, JsonElement> LoadSchemas()
    {
        Dictionary<Uri, JsonElement> schemas = [];
        foreach (string path in Directory.EnumerateFiles(Path.Combine(AppContext.BaseDirectory, "schemas"), "*-settings.schema.json"))
        {
            using JsonDocument schema = JsonDocument.Parse(File.ReadAllText(path));
            if (schema.RootElement.TryGetProperty("$id", out JsonElement id) && Uri.TryCreate(id.GetString(), UriKind.Absolute, out Uri? uri))
                schemas[uri] = schema.RootElement.Clone();
        }
        return schemas;
    }
}
