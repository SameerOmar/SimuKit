// -----------------------------------------------------------------------
//  <copyright file="StudioSimulationControllerTests.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using SimuKit.Defaults;
using SimuKit.Studio.Core;
using System.Text.Json;
using System.Text.Json.Nodes;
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

    /// <summary>Starts one device initially and independently starts and stops peers in the same live session.</summary>
    [Fact]
    public async Task IndividualDeviceLifecycleRetainsOtherSessionDevices()
    {
        using DefaultPluginSet plugins = DefaultPluginSet.Create();
        StudioSimulationController controller = new(plugins.Catalog, LoadSchemas());
        string root = Path.Combine(Path.GetTempPath(), "simukit-studio-device-lifecycle", Guid.NewGuid().ToString("N"));
        string profileSource = Path.Combine(AppContext.BaseDirectory, "profiles", "payment-terminal.json");
        Directory.CreateDirectory(root);
        try
        {
            JsonObject profile = JsonNode.Parse(await File.ReadAllTextAsync(profileSource).ConfigureAwait(true))!.AsObject();
            profile["id"] = "terminal-one";
            profile["name"] = "Terminal One";
            await File.WriteAllTextAsync(Path.Combine(root, "one.json"), profile.ToJsonString()).ConfigureAwait(true);
            profile["id"] = "terminal-two";
            profile["name"] = "Terminal Two";
            await File.WriteAllTextAsync(Path.Combine(root, "two.json"), profile.ToJsonString()).ConfigureAwait(true);
            string workspace = Path.Combine(root, "workspace.json");
            await File.WriteAllTextAsync(workspace, """{"schemaVersion":"1.0","name":"Two terminals","devices":[{"profile":"one.json","enabled":true},{"profile":"two.json","enabled":true}]}""").ConfigureAwait(true);

            StudioSessionSnapshot snapshot = await controller.StartDeviceSessionAsync(workspace, "terminal-one").ConfigureAwait(true);
            Assert.True(snapshot.Devices.Single(device => device.Id == "terminal-one").IsRunning);
            Assert.False(snapshot.Devices.Single(device => device.Id == "terminal-two").IsRunning);
            Assert.Empty(snapshot.Devices.Single(device => device.Id == "terminal-two").Endpoint);

            await controller.StartDeviceAsync("terminal-two").ConfigureAwait(true);
            snapshot = Assert.IsType<StudioSessionSnapshot>(controller.GetSnapshot());
            Assert.Equal(2, snapshot.Devices.Count(device => device.IsRunning));
            await controller.StopDeviceAsync("terminal-one").ConfigureAwait(true);
            snapshot = Assert.IsType<StudioSessionSnapshot>(controller.GetSnapshot());
            Assert.False(snapshot.Devices.Single(device => device.Id == "terminal-one").IsRunning);
            Assert.True(snapshot.Devices.Single(device => device.Id == "terminal-two").IsRunning);
        }
        finally
        {
            await controller.DisposeAsync().ConfigureAwait(true);
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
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
