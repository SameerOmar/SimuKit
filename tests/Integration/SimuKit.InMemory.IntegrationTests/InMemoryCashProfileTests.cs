#pragma warning disable CA2007 // xUnit requires test continuations to preserve its synchronization context.

using System.Collections.Immutable;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using SimuKit.Abstractions.Models;
using SimuKit.Abstractions.Plugins;
using SimuKit.Defaults;
using SimuKit.Engine;
using SimuKit.Transport.InMemory;
using Xunit;

namespace SimuKit.InMemory.IntegrationTests;

/// <summary>Runs the shipped cash profile over the explicit in-memory override.</summary>
public sealed class InMemoryCashProfileTests
{
    /// <summary>Applies a configured deterministic response corruption after the behavior state commit.</summary>
    [Fact]
    public async Task ConfiguredCorruptionChangesWireBytesAndRetainsCommittedState()
    {
        string profilePath = FindRepositoryFile(Path.Combine("profiles", "cash-acceptor.json"));
        JsonObject root = JsonNode.Parse(await File.ReadAllTextAsync(profilePath).ConfigureAwait(true))!.AsObject();
        root["faults"] = JsonNode.Parse("""[{"id":"corrupt-enable","enabled":true,"trigger":{"ruleId":"enable","occurrence":1},"action":{"plugin":"fault.corrupt","settings":{"offset":0,"xor":1}}}]""");
        using JsonDocument profile = JsonDocument.Parse(root.ToJsonString());
        using DefaultPluginSet plugins = DefaultPluginSet.Create();
        SimulationDefinition definition = BuildExplicitMemoryDefinition(profile.RootElement);
        await using SimulationSession session = await new SimulationBuilder(definition, plugins.Catalog).WithSimulatorProfile("cash-acceptor", profile.RootElement).StartAsync().ConfigureAwait(true);
        await using InMemoryTransportClient client = plugins.InMemory.Connect(session.GetSimulator("cash-acceptor").Endpoint);

        await client.SendAsync(new byte[] { 0x02, 0x02, 0x03 }, "cash-port", "fault-corrupt").ConfigureAwait(true);

        Assert.Equal(new byte[] { 0x07 }, (await ReadNextAsync(client).ConfigureAwait(true)).Payload.ToArray());
        Assert.Equal("Enabled", session.GetSimulator("cash-acceptor").Snapshot.State);
        Assert.Contains(session.Trace, entry => entry.Kind == "FaultCorrupted");
        Assert.Equal(1, session.GetReport().TraceCounts["FaultCorrupted"]);
    }

    /// <summary>Drops a configured reply only after its behavior transition has committed.</summary>
    [Fact]
    public async Task ConfiguredDropSuppressesResponseAfterStateCommit()
    {
        string profilePath = FindRepositoryFile(Path.Combine("profiles", "cash-acceptor.json"));
        JsonObject root = JsonNode.Parse(await File.ReadAllTextAsync(profilePath).ConfigureAwait(true))!.AsObject();
        root["faults"] = JsonNode.Parse("""[{"id":"drop-initialize","enabled":true,"trigger":{"ruleId":"initialize","occurrence":1},"action":{"plugin":"fault.drop"}}]""");
        using JsonDocument profile = JsonDocument.Parse(root.ToJsonString());
        using DefaultPluginSet plugins = DefaultPluginSet.Create();
        SimulationDefinition definition = BuildExplicitMemoryDefinition(profile.RootElement);
        await using SimulationSession session = await new SimulationBuilder(definition, plugins.Catalog).WithSimulatorProfile("cash-acceptor", profile.RootElement).StartAsync().ConfigureAwait(true);
        await using InMemoryTransportClient client = plugins.InMemory.Connect(session.GetSimulator("cash-acceptor").Endpoint);
        using CancellationTokenSource timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
        long cursor = session.GetTraceSnapshot().LatestSequence;

        await client.SendAsync(new byte[] { 0x02, 0x01, 0x03 }, "cash-port", "fault-drop", timeout.Token).ConfigureAwait(true);
        while (!session.Trace.Any(entry => entry.Kind == "FaultDropped"))
        {
            EngineTraceSnapshot snapshot = await session.WaitForTraceChangeAsync(cursor, timeout.Token).ConfigureAwait(true);
            cursor = snapshot.LatestSequence;
        }

        Assert.Equal("Disabled", session.GetSimulator("cash-acceptor").Snapshot.State);
        Assert.Contains(session.Trace, entry => entry.Kind == "FaultDropped");
    }

    /// <summary>Fragments one logical response into ordered transport writes.</summary>
    [Fact]
    public async Task ConfiguredFragmentationPreservesWireOrder()
    {
        string profilePath = FindRepositoryFile(Path.Combine("profiles", "cash-acceptor.json"));
        JsonObject root = JsonNode.Parse(await File.ReadAllTextAsync(profilePath).ConfigureAwait(true))!.AsObject();
        root.Remove("framing");
        root["faults"] = JsonNode.Parse("""[{"id":"fragment-status","enabled":true,"trigger":{"ruleId":"status","probability":1},"action":{"plugin":"fault.fragment","settings":{"fragmentBytes":2}}}]""");
        using JsonDocument profile = JsonDocument.Parse(root.ToJsonString());
        using DefaultPluginSet plugins = DefaultPluginSet.Create();
        SimulationDefinition definition = BuildExplicitMemoryDefinition(profile.RootElement);
        await using SimulationSession session = await new SimulationBuilder(definition, plugins.Catalog).WithSimulatorProfile("cash-acceptor", profile.RootElement).StartAsync().ConfigureAwait(true);
        await using InMemoryTransportClient client = plugins.InMemory.Connect(session.GetSimulator("cash-acceptor").Endpoint);

        await client.SendAsync(new byte[] { 0x02, 0x03, 0x03 }, "cash-port", "fault-fragment").ConfigureAwait(true);

        Assert.Equal(new byte[] { 0x02, 0x00 }, (await ReadNextAsync(client).ConfigureAwait(true)).Payload.ToArray());
        Assert.Equal(new byte[] { 0x03 }, (await ReadNextAsync(client).ConfigureAwait(true)).Payload.ToArray());
        Assert.Contains(session.Trace, entry => entry.Kind == "FaultFragmented");
    }

    /// <summary>Advances a fault delay with fake time and does not sleep the engine actor.</summary>
    [Fact]
    public async Task ConfiguredDelayUsesEngineTimeProvider()
    {
        string profilePath = FindRepositoryFile(Path.Combine("profiles", "cash-acceptor.json"));
        JsonObject root = JsonNode.Parse(await File.ReadAllTextAsync(profilePath).ConfigureAwait(true))!.AsObject();
        root["faults"] = JsonNode.Parse("""[{"id":"delay-initialize","enabled":true,"trigger":{"ruleId":"initialize"},"action":{"plugin":"fault.delay","settings":{"durationMs":5000}}}]""");
        using JsonDocument profile = JsonDocument.Parse(root.ToJsonString());
        using DefaultPluginSet plugins = DefaultPluginSet.Create();
        SimulationDefinition definition = BuildExplicitMemoryDefinition(profile.RootElement);
        ManualTimeProvider clock = new ManualTimeProvider();
        await using SimulationSession session = await new SimulationBuilder(definition, plugins.Catalog, new SimulationEngineOptions(timeProvider: clock)).WithSimulatorProfile("cash-acceptor", profile.RootElement).StartAsync().ConfigureAwait(true);
        await using InMemoryTransportClient client = plugins.InMemory.Connect(session.GetSimulator("cash-acceptor").Endpoint);
        using CancellationTokenSource timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
        long cursor = session.GetTraceSnapshot().LatestSequence;

        await client.SendAsync(new byte[] { 0x02, 0x01, 0x03 }, "cash-port", "fault-delay", timeout.Token).ConfigureAwait(true);
        while (!session.Trace.Any(entry => entry.Kind == "SendScheduled"))
        {
            EngineTraceSnapshot snapshot = await session.WaitForTraceChangeAsync(cursor, timeout.Token).ConfigureAwait(true);
            cursor = snapshot.LatestSequence;
        }

        await clock.WaitForTimerAsync().WaitAsync(timeout.Token).ConfigureAwait(true);
        clock.Advance(TimeSpan.FromSeconds(5));
        Assert.Equal(new byte[] { 0x06 }, (await ReadNextAsync(client).ConfigureAwait(true)).Payload.ToArray());
        Assert.Contains(session.Trace, entry => entry.Kind == "FaultDelayed");
    }

    /// <summary>Dispatches a scheduled behavior event through the actor after fake time advances.</summary>
    [Fact]
    public async Task ScheduledBehaviorEventReentersSimulatorActorAfterDelay()
    {
        string profilePath = FindRepositoryFile(Path.Combine("profiles", "cash-acceptor.json"));
        JsonObject root = JsonNode.Parse(await File.ReadAllTextAsync(profilePath).ConfigureAwait(true))!.AsObject();
        root["events"]!.AsArray().Add(JsonNode.Parse("""{"id":"ScheduleIncrement","parameters":{},"actions":[{"type":"scheduleEvent","event":"IncrementLater","delayMs":1000,"parameters":{}}]}"""));
        root["events"]!.AsArray().Add(JsonNode.Parse("""{"id":"IncrementLater","parameters":{},"actions":[{"type":"increment","variable":"totalAccepted","value":1}]}"""));
        using JsonDocument profile = JsonDocument.Parse(root.ToJsonString());
        using DefaultPluginSet plugins = DefaultPluginSet.Create();
        SimulationDefinition definition = BuildExplicitMemoryDefinition(profile.RootElement);
        ManualTimeProvider clock = new ManualTimeProvider();
        await using SimulationSession session = await new SimulationBuilder(definition, plugins.Catalog, new SimulationEngineOptions(timeProvider: clock))
            .WithSimulatorProfile("cash-acceptor", profile.RootElement).StartAsync().ConfigureAwait(true);
        SimulatorInstance Simulator = session.GetSimulator("cash-acceptor");
        using CancellationTokenSource timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
        long cursor = session.GetTraceSnapshot().LatestSequence;

        await Simulator.TriggerEventAsync(new SimulatorEvent("ScheduleIncrement"), timeout.Token).ConfigureAwait(true);
        while (!session.Trace.Any(entry => entry.Kind == "BehaviorEventScheduled"))
        {
            EngineTraceSnapshot snapshot = await session.WaitForTraceChangeAsync(cursor, timeout.Token).ConfigureAwait(true);
            cursor = snapshot.LatestSequence;
        }

        await clock.WaitForTimerAsync().WaitAsync(timeout.Token).ConfigureAwait(true);
        clock.Advance(TimeSpan.FromSeconds(1));
        while (Simulator.Snapshot.Variables["totalAccepted"].GetInt32() != 1)
        {
            EngineTraceSnapshot snapshot = await session.WaitForTraceChangeAsync(cursor, timeout.Token).ConfigureAwait(true);
            cursor = snapshot.LatestSequence;
        }

        Assert.Contains(session.Trace, entry => entry.Kind == "BehaviorEventDispatched" && entry.CorrelationId == "IncrementLater");
        Assert.Equal(1, Simulator.Snapshot.Variables["totalAccepted"].GetInt32());
    }

    /// <summary>Suppresses scheduled work created before a Simulator reset.</summary>
    [Fact]
    public async Task ResetSuppressesPreviouslyScheduledBehaviorEvent()
    {
        string profilePath = FindRepositoryFile(Path.Combine("profiles", "cash-acceptor.json"));
        JsonObject root = JsonNode.Parse(await File.ReadAllTextAsync(profilePath).ConfigureAwait(true))!.AsObject();
        root["events"]!.AsArray().Add(JsonNode.Parse("""{"id":"ScheduleIncrement","parameters":{},"actions":[{"type":"scheduleEvent","event":"IncrementLater","delayMs":1000,"parameters":{}}]}"""));
        root["events"]!.AsArray().Add(JsonNode.Parse("""{"id":"IncrementLater","parameters":{},"actions":[{"type":"increment","variable":"totalAccepted","value":1}]}"""));
        using JsonDocument profile = JsonDocument.Parse(root.ToJsonString());
        using DefaultPluginSet plugins = DefaultPluginSet.Create();
        SimulationDefinition definition = BuildExplicitMemoryDefinition(profile.RootElement);
        ManualTimeProvider clock = new ManualTimeProvider();
        await using SimulationSession session = await new SimulationBuilder(definition, plugins.Catalog, new SimulationEngineOptions(timeProvider: clock))
            .WithSimulatorProfile("cash-acceptor", profile.RootElement).StartAsync().ConfigureAwait(true);
        SimulatorInstance Simulator = session.GetSimulator("cash-acceptor");
        using CancellationTokenSource timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
        long cursor = session.GetTraceSnapshot().LatestSequence;

        await Simulator.TriggerEventAsync(new SimulatorEvent("ScheduleIncrement"), timeout.Token).ConfigureAwait(true);
        while (!session.Trace.Any(entry => entry.Kind == "BehaviorEventScheduled"))
        {
            EngineTraceSnapshot snapshot = await session.WaitForTraceChangeAsync(cursor, timeout.Token).ConfigureAwait(true);
            cursor = snapshot.LatestSequence;
        }

        await Simulator.ResetAsync(timeout.Token).ConfigureAwait(true);
        await clock.WaitForTimerAsync().WaitAsync(timeout.Token).ConfigureAwait(true);
        clock.Advance(TimeSpan.FromSeconds(1));
        while (!session.Trace.Any(entry => entry.Kind == "BehaviorEventSuppressedAfterReset"))
        {
            EngineTraceSnapshot snapshot = await session.WaitForTraceChangeAsync(cursor, timeout.Token).ConfigureAwait(true);
            cursor = snapshot.LatestSequence;
        }

        Assert.Equal(0, Simulator.Snapshot.Variables["totalAccepted"].GetInt32());
        Assert.DoesNotContain(session.Trace, entry => entry.Kind == "BehaviorEventDispatched" && entry.CorrelationId == "IncrementLater");
    }

    /// <summary>Runs configured time-gap framing through transport ingress, protocol decode, behavior, and response egress.</summary>
    [Fact]
    public async Task TimeGapFramingProcessesPriorChunksWhenObservedGapArrives()
    {
        string profilePath = FindRepositoryFile(Path.Combine("profiles", "cash-acceptor.json"));
        JsonObject root = JsonNode.Parse(await File.ReadAllTextAsync(profilePath).ConfigureAwait(true))!.AsObject();
        root["framing"] = JsonNode.Parse("""{"plugin":"framing.time-gap","settings":{"gapMilliseconds":10,"maximumFrameSize":128}}""");
        using JsonDocument profile = JsonDocument.Parse(root.ToJsonString());
        using DefaultPluginSet plugins = DefaultPluginSet.Create();
        SimulationDefinition definition = BuildExplicitMemoryDefinition(profile.RootElement);
        await using SimulationSession session = await new SimulationBuilder(definition, plugins.Catalog).WithSimulatorProfile("cash-acceptor", profile.RootElement).StartAsync().ConfigureAwait(true);
        await using InMemoryTransportClient client = plugins.InMemory.Connect(session.GetSimulator("cash-acceptor").Endpoint);
        DateTimeOffset origin = DateTimeOffset.Parse("2026-01-01T00:00:00Z");
        await client.SendAsync(new byte[] { 0x02, 0x02 }, "time-gap-client", "split", timestamp: origin).ConfigureAwait(true);
        await client.SendAsync(new byte[] { 0x03 }, "time-gap-client", "split", timestamp: origin.AddMilliseconds(1)).ConfigureAwait(true);
        Assert.Equal(new byte[] { 0x06 }, (await ReadNextAsync(client).ConfigureAwait(true)).Payload.ToArray());
        Assert.Equal("Enabled", session.GetSimulator("cash-acceptor").Snapshot.State);
    }

    /// <summary>Handles split/coalesced serial bytes, fake-time events, and concurrent isolated sessions.</summary>
    [Fact]
    public async Task CashProfileRunsOverExplicitMemoryOverrideInConcurrentSessions()
    {
        string profilePath = FindRepositoryFile(Path.Combine("profiles", "cash-acceptor.json"));
        JsonObject root = JsonNode.Parse(await File.ReadAllTextAsync(profilePath).ConfigureAwait(true))!.AsObject();
        root["events"]!.AsArray().Add(JsonNode.Parse("""{"id":"ClockProbe","actions":[{"type":"send","encoding":"utf8","value":"${utcNow()}","applyFraming":false}]}"""));
        using JsonDocument profile = JsonDocument.Parse(root.ToJsonString());
        using DefaultPluginSet plugins = DefaultPluginSet.Create();
        FixedTimeProvider clock = new FixedTimeProvider(new DateTimeOffset(2035, 3, 4, 5, 6, 7, TimeSpan.Zero));
        SimulationDefinition definition = BuildExplicitMemoryDefinition(profile.RootElement);
        SimulationEngineOptions options = new SimulationEngineOptions(timeProvider: clock);
        await using SimulationSession first = await new SimulationBuilder(definition, plugins.Catalog, options).WithSimulatorProfile("cash-acceptor", profile.RootElement).StartAsync().ConfigureAwait(true);
        await using SimulationSession second = await new SimulationBuilder(definition, plugins.Catalog, options).WithSimulatorProfile("cash-acceptor", profile.RootElement).StartAsync().ConfigureAwait(true);
        Assert.NotEqual(first.GetSimulator("cash-acceptor").Endpoint.Address, second.GetSimulator("cash-acceptor").Endpoint.Address);
        await using InMemoryTransportClient clientA = plugins.InMemory.Connect(first.GetSimulator("cash-acceptor").Endpoint);
        await using InMemoryTransportClient clientB = plugins.InMemory.Connect(second.GetSimulator("cash-acceptor").Endpoint);

        // First command is split across two writes; the second write coalesces its tail with the enable frame.
        await clientA.SendAsync(new byte[] { 0x02 }, "cash-port", "split-init").ConfigureAwait(true);
        await clientA.SendAsync(new byte[] { 0x01, 0x03, 0x02, 0x02, 0x03 }, "cash-port", "coalesced-enable").ConfigureAwait(true);
        Assert.Equal(new byte[] { 0x06 }, (await ReadNextAsync(clientA).ConfigureAwait(true)).Payload.ToArray());
        Assert.Equal(new byte[] { 0x06 }, (await ReadNextAsync(clientA).ConfigureAwait(true)).Payload.ToArray());
        Assert.Equal("Enabled", first.GetSimulator("cash-acceptor").Snapshot.State);
        Assert.Equal("Disabled", second.GetSimulator("cash-acceptor").Snapshot.State);

        await first.GetSimulator("cash-acceptor").TriggerEventAsync(new SimulatorEvent("InsertBanknote", Parameters(("denomination", "50")), clock.GetUtcNow())).ConfigureAwait(true);
        Assert.Equal(new byte[] { 0x02, 0x10, 0x32, 0x03 }, (await ReadNextAsync(clientA).ConfigureAwait(true)).Payload.ToArray());
        Assert.Equal(1, first.GetSimulator("cash-acceptor").Snapshot.Variables["banknoteCount"].GetInt32());
        Assert.Equal(50, first.GetSimulator("cash-acceptor").Snapshot.Variables["totalAccepted"].GetInt32());
        Assert.Equal(0, second.GetSimulator("cash-acceptor").Snapshot.Variables["banknoteCount"].GetInt32());

        await first.GetSimulator("cash-acceptor").TriggerEventAsync(new SimulatorEvent("ClockProbe", timestamp: clock.GetUtcNow())).ConfigureAwait(true);
        Assert.Equal("2035-03-04T05:06:07.0000000+00:00", Encoding.UTF8.GetString((await ReadNextAsync(clientA).ConfigureAwait(true)).Payload.AsSpan()));

        await clientB.SendAsync(new byte[] { 0x02, 0x01, 0x03, 0x02, 0x02, 0x03 }, "cash-port").ConfigureAwait(true);
        Assert.Equal(new byte[] { 0x06 }, (await ReadNextAsync(clientB).ConfigureAwait(true)).Payload.ToArray());
        Assert.Equal(new byte[] { 0x06 }, (await ReadNextAsync(clientB).ConfigureAwait(true)).Payload.ToArray());
        Assert.Equal("Enabled", second.GetSimulator("cash-acceptor").Snapshot.State);
        await second.GetSimulator("cash-acceptor").TriggerEventAsync(new SimulatorEvent("InsertBanknote", Parameters(("denomination", "100")), clock.GetUtcNow())).ConfigureAwait(true);
        Assert.Equal(new byte[] { 0x02, 0x10, 0x64, 0x03 }, (await ReadNextAsync(clientB).ConfigureAwait(true)).Payload.ToArray());
        Assert.Equal(1, second.GetSimulator("cash-acceptor").Snapshot.Variables["banknoteCount"].GetInt32());
        Assert.Equal(100, second.GetSimulator("cash-acceptor").Snapshot.Variables["totalAccepted"].GetInt32());
        Assert.Equal(50, first.GetSimulator("cash-acceptor").Snapshot.Variables["totalAccepted"].GetInt32());
    }

    private static SimulationDefinition BuildExplicitMemoryDefinition(JsonElement profile)
    {
        using JsonDocument empty = JsonDocument.Parse("{}");
        JsonElement root = profile;
        SimulatorDefinition Simulator = new SimulatorDefinition(
            root.GetProperty("id").GetString()!, root.GetProperty("name").GetString()!,
            new PluginSelection("transport.memory", empty.RootElement),
            new PluginSelection(root.GetProperty("protocol").GetProperty("plugin").GetString()!, root.GetProperty("protocol").TryGetProperty("settings", out JsonElement protocolSettings) ? protocolSettings : empty.RootElement),
            new PluginSelection(root.GetProperty("behavior").GetProperty("plugin").GetString()!, root.GetProperty("behavior").TryGetProperty("settings", out JsonElement behaviorSettings) ? behaviorSettings : empty.RootElement),
            root.TryGetProperty("framing", out JsonElement framing) ? new PluginSelection(framing.GetProperty("plugin").GetString()!, framing.GetProperty("settings")) : null);
        return new SimulationDefinition("1.0", "cash-memory-override", ImmutableArray.Create(Simulator));
    }

    private static ImmutableDictionary<string, JsonElement> Parameters(params (string Name, string Json)[] items)
    {
        return items.ToImmutableDictionary(item => item.Name, item => JsonDocument.Parse(item.Json).RootElement.Clone(), StringComparer.Ordinal);
    }

    private static async Task<TransportEnvelope> ReadNextAsync(SimuKit.Transport.InMemory.InMemoryTransportClient client)
    {
        using CancellationTokenSource timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
        await foreach (TransportEnvelope? envelope in client.ReceiveAsync(timeout.Token).ConfigureAwait(true))
        {
            return envelope;
        }

        throw new InvalidOperationException("In-memory endpoint closed before the expected response.");
    }

    private static string FindRepositoryFile(string relativePath)
    {
        DirectoryInfo? directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            string candidate = Path.Combine(directory.FullName, relativePath);
            if (File.Exists(candidate))
            {
                return candidate;
            }

            directory = directory.Parent;
        }

        throw new FileNotFoundException($"Could not locate repository fixture '{relativePath}'.");
    }

    private sealed class FixedTimeProvider(DateTimeOffset current) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow()
        {
            return current;
        }
    }

    private sealed class ManualTimeProvider : TimeProvider
    {
        private readonly object _gate = new();
        private readonly List<ManualTimer> _timers = [];
        private readonly TaskCompletionSource _timerCreated = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private DateTimeOffset _utcNow = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow()
        {
            lock (_gate)
            {
                return _utcNow;
            }
        }
        public override long GetTimestamp()
        {
            lock (_gate)
            {
                return _utcNow.UtcTicks;
            }
        }
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            ManualTimer timer = new ManualTimer(this, callback, state);
            timer.Change(dueTime, period);
            _timerCreated.TrySetResult();
            return timer;
        }

        public Task WaitForTimerAsync()
        {
            return _timerCreated.Task;
        }

        public void Advance(TimeSpan amount)
        {
            List<ManualTimer> due;
            lock (_gate)
            {
                _utcNow += amount;
                due = _timers.Where(timer => timer.IsDue(_utcNow)).ToList();
                foreach (ManualTimer timer in due)
                {
                    timer.MarkFired(_utcNow);
                }
            }

            foreach (ManualTimer timer in due)
            {
                timer.Fire();
            }
        }

        private void Change(ManualTimer timer, TimeSpan dueTime, TimeSpan period)
        {
            lock (_gate)
            {
                if (!_timers.Contains(timer))
                {
                    _timers.Add(timer);
                }

                timer.SetSchedule(dueTime == Timeout.InfiniteTimeSpan ? null : _utcNow + dueTime, period);
            }
        }

        private void Remove(ManualTimer timer)
        {
            lock (_gate)
            {
                _timers.Remove(timer);
            }
        }

        private sealed class ManualTimer(ManualTimeProvider owner, TimerCallback callback, object? state) : ITimer
        {
            private DateTimeOffset? _due;
            private TimeSpan _period;
            private bool _disposed;
            public bool IsDue(DateTimeOffset now)
            {
                return !_disposed && _due is { } due && due <= now;
            }

            public void SetSchedule(DateTimeOffset? due, TimeSpan period)
            {
                _due = due;
                _period = period;
            }
            public void MarkFired(DateTimeOffset now)
            {
                _due = _period == Timeout.InfiniteTimeSpan ? null : now + _period;
            }

            public void Fire()
            {
                if (!_disposed)
                {
                    callback(state);
                }
            }
            public bool Change(TimeSpan dueTime, TimeSpan period)
            {
                if (_disposed)
                {
                    return false;
                }

                owner.Change(this, dueTime, period);
                return true;
            }
            public void Dispose()
            {
                _disposed = true;
                owner.Remove(this);
            }
            public ValueTask DisposeAsync()
            {
                Dispose();
                return ValueTask.CompletedTask;
            }
        }
    }
}
