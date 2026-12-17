#pragma warning disable CA2007 // Standalone benchmark smoke has no synchronization context.

using System.Collections.Immutable;
using System.Diagnostics;
using System.Net.Http.Json;
using System.Text.Json;
using SimuKit.Abstractions.Models;
using SimuKit.Defaults;
using SimuKit.Engine;
using SimuKit.Transport.InMemory;

const int warmupCount = 50;
const int measuredCount = 1000;
string cashPath = Path.Combine(AppContext.BaseDirectory, "profiles", "cash-acceptor.json");
string paymentPath = Path.Combine(AppContext.BaseDirectory, "profiles", "payment-terminal.json");
using JsonDocument cashProfile = JsonDocument.Parse(await File.ReadAllTextAsync(cashPath).ConfigureAwait(false));
using JsonDocument paymentProfile = JsonDocument.Parse(await File.ReadAllTextAsync(paymentPath).ConfigureAwait(false));
using DefaultPluginSet plugins = DefaultPluginSet.Create();
SimulationSession memorySession = await StartProfileAsync(cashProfile.RootElement, "transport.memory", plugins).ConfigureAwait(false);
await using (memorySession.ConfigureAwait(false))
{
    await using InMemoryTransportClient client = plugins.InMemory.Connect(memorySession.GetSimulator("cash-acceptor").Endpoint);
    using CancellationTokenSource deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
    await using IAsyncEnumerator<TransportEnvelope> reader = client.ReceiveAsync(deadline.Token).GetAsyncEnumerator(deadline.Token);
    async ValueTask ExchangeAsync()
    {
        await client.SendAsync(new byte[] { 0x02, 0x03, 0x03 }, "benchmark", "status", deadline.Token).ConfigureAwait(false);
        if (!await reader.MoveNextAsync().ConfigureAwait(false))
        {
            throw new InvalidOperationException("Memory endpoint closed during the benchmark smoke.");
        }
    }

    Console.WriteLine(await MeasureAsync("transport.memory", ExchangeAsync, warmupCount, measuredCount).ConfigureAwait(false));
}

SimulationSession httpSession = await StartProfileAsync(paymentProfile.RootElement, "transport.http", plugins).ConfigureAwait(false);
await using (httpSession.ConfigureAwait(false))
{
    using HttpClient client = new HttpClient { BaseAddress = new Uri(httpSession.GetSimulator("payment-terminal").Endpoint.Address), Timeout = TimeSpan.FromSeconds(10) };
    async ValueTask ExchangeAsync()
    {
        using HttpResponseMessage response = await client.PostAsJsonAsync("api/payments", new { amount = 1.25m }).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
    }

    Console.WriteLine(await MeasureAsync("transport.http.loopback", ExchangeAsync, warmupCount, measuredCount).ConfigureAwait(false));
}

static async ValueTask<SimulationSession> StartProfileAsync(JsonElement profile, string transportId, DefaultPluginSet plugins)
{
    using JsonDocument empty = JsonDocument.Parse("{}");
    JsonElement transportSettings = transportId == "transport.memory" ? empty.RootElement : profile.GetProperty("transport").GetProperty("settings");
    JsonElement protocol = profile.GetProperty("protocol");
    JsonElement behavior = profile.GetProperty("behavior");
    JsonElement? framing = profile.TryGetProperty("framing", out JsonElement frame) ? frame : null;
    SimulatorDefinition simulator = new SimulatorDefinition(
        profile.GetProperty("id").GetString()!,
        profile.GetProperty("name").GetString()!,
        new PluginSelection(transportId, transportSettings),
        new PluginSelection(protocol.GetProperty("plugin").GetString()!, protocol.TryGetProperty("settings", out JsonElement protocolSettings) ? protocolSettings : empty.RootElement),
        new PluginSelection(behavior.GetProperty("plugin").GetString()!, behavior.TryGetProperty("settings", out JsonElement behaviorSettings) ? behaviorSettings : empty.RootElement),
        framing is JsonElement frameValue ? new PluginSelection(frameValue.GetProperty("plugin").GetString()!, frameValue.GetProperty("settings")) : null);
    SimulationDefinition definition = new SimulationDefinition("1.0", "release-benchmark", ImmutableArray.Create(simulator));
    return await new SimulationBuilder(definition, plugins.Catalog).WithSimulatorProfile(simulator.Id, profile).StartAsync().ConfigureAwait(false);
}

static async ValueTask<string> MeasureAsync(string name, Func<ValueTask> exchange, int warmup, int count)
{
    for (int index = 0; index < warmup; index++)
    {
        await exchange().ConfigureAwait(false);
    }

    long allocatedBefore = GC.GetTotalAllocatedBytes(true);
    long totalStart = Stopwatch.GetTimestamp();
    double[] milliseconds = new double[count];
    for (int index = 0; index < count; index++)
    {
        long start = Stopwatch.GetTimestamp();
        await exchange().ConfigureAwait(false);
        milliseconds[index] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
    }

    double elapsedSeconds = Stopwatch.GetElapsedTime(totalStart).TotalSeconds;
    long allocatedBytes = GC.GetTotalAllocatedBytes(false) - allocatedBefore;
    Array.Sort(milliseconds);
    return JsonSerializer.Serialize(new
    {
        transport = name,
        warmupRequests = warmup,
        requests = count,
        elapsedSeconds = Math.Round(elapsedSeconds, 3),
        requestsPerSecond = Math.Round(count / elapsedSeconds, 1),
        p50Milliseconds = Math.Round(Percentile(milliseconds, 0.50), 3),
        p95Milliseconds = Math.Round(Percentile(milliseconds, 0.95), 3),
        p99Milliseconds = Math.Round(Percentile(milliseconds, 0.99), 3),
        allocatedBytes = allocatedBytes
    });
}

static double Percentile(double[] sortedValues, double percentile)
{
    int index = Math.Clamp((int)Math.Ceiling(percentile * sortedValues.Length) - 1, 0, sortedValues.Length - 1);
    return sortedValues[index];
}
