#pragma warning disable CA2007 // Console quickstarts have no synchronization context.

using System.Collections.Immutable;
using System.Text.Json;
using SimuKit.Abstractions.Models;
using SimuKit.Defaults;
using SimuKit.Engine;
using SimuKit.Transport.InMemory;

string profilePath = Path.Combine(AppContext.BaseDirectory, "profiles", "cash-acceptor.json");
using JsonDocument profile = JsonDocument.Parse(await File.ReadAllTextAsync(profilePath).ConfigureAwait(false));
JsonElement root = profile.RootElement;
using JsonDocument empty = JsonDocument.Parse("{}");
JsonElement protocol = root.GetProperty("protocol");
JsonElement behavior = root.GetProperty("behavior");
JsonElement framing = root.GetProperty("framing");
SimulatorDefinition simulator = new SimulatorDefinition(
    root.GetProperty("id").GetString()!,
    root.GetProperty("name").GetString()!,
    new PluginSelection("transport.memory", empty.RootElement),
    new PluginSelection(protocol.GetProperty("plugin").GetString()!, protocol.TryGetProperty("settings", out JsonElement protocolSettings) ? protocolSettings : empty.RootElement),
    new PluginSelection(behavior.GetProperty("plugin").GetString()!, behavior.TryGetProperty("settings", out JsonElement behaviorSettings) ? behaviorSettings : empty.RootElement),
    new PluginSelection(framing.GetProperty("plugin").GetString()!, framing.GetProperty("settings")));
SimulationDefinition definition = new SimulationDefinition("1.0", "cash-memory-quickstart", ImmutableArray.Create(simulator));
using DefaultPluginSet plugins = DefaultPluginSet.Create();
await using SimulationSession session = await new SimulationBuilder(definition, plugins.Catalog)
    .WithSimulatorProfile(simulator.Id, root)
    .StartAsync().ConfigureAwait(false);
await using InMemoryTransportClient client = plugins.InMemory.Connect(session.GetSimulator(simulator.Id).Endpoint);
using CancellationTokenSource timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
await client.SendAsync(new byte[] { 0x02, 0x01, 0x03 }, "quickstart", "initialize", timeout.Token).ConfigureAwait(false);
await foreach (TransportEnvelope reply in client.ReceiveAsync(timeout.Token).ConfigureAwait(false))
{
    Console.WriteLine(Convert.ToHexString(reply.Payload.AsSpan()));
    break;
}
