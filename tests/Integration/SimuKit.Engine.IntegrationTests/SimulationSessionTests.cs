#pragma warning disable CA2007 // xUnit requires test continuations to preserve its synchronization context.

using System.Buffers;
using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Diagnostics;
using System.Text.Json;
using System.Threading.Channels;
using SimuKit.Abstractions.Models;
using SimuKit.Abstractions.Plugins;
using Xunit;

namespace SimuKit.Engine.IntegrationTests;

/// <summary>Exercises session composition and cleanup through fake plugin adapters.</summary>
public sealed class SimulationSessionTests
{
    /// <summary>Publishes endpoints only after every enabled behavior is initialized.</summary>
    [Fact]
    public async Task StartupHasReadinessBarrierAcrossSimulators()
    {
        TestState state = new TestState(expectedReceivers: 2);
        await using SimulationSession session = await CreateBuilder(state, "alpha", "beta").StartAsync().ConfigureAwait(true);
        await state.AllReceiversStarted.Task.WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(true);

        Assert.Equal(SimulationLifecycle.Running, session.Lifecycle);
        Assert.Equal(2, session.Simulators.Length);
        Assert.All(session.Simulators, Simulator => Assert.StartsWith("fake://", Simulator.Endpoint.Address, StringComparison.Ordinal));
        string[] log = state.Log.ToArray();
        int lastInitialization = Array.FindLastIndex(log, entry => entry.StartsWith("behavior-ready:", StringComparison.Ordinal));
        int firstReceive = Array.FindIndex(log, entry => entry.StartsWith("receive-start:", StringComparison.Ordinal));
        Assert.True(lastInitialization >= 0 && firstReceive > lastInitialization, string.Join(" | ", log));
    }

    /// <summary>Moves the session to a faulted state after an unexpected transport receive completion.</summary>
    [Fact]
    public async Task UnexpectedTransportCompletionFaultsSession()
    {
        TestState state = new TestState();
        await using SimulationSession session = await CreateBuilder(state, "alpha").StartAsync().ConfigureAwait(true);
        state.Transports["alpha"].CompleteIncoming();
        Stopwatch timeout = Stopwatch.StartNew();
        while (session.Lifecycle != SimulationLifecycle.Faulted && timeout.Elapsed < TimeSpan.FromSeconds(2))
        {
            await Task.Yield();
        }

        Assert.Equal(SimulationLifecycle.Faulted, session.Lifecycle);
        Assert.Contains(session.Diagnostics, diagnostic => diagnostic.Code == "TRANSPORT_RECEIVE_CLOSED");
        Assert.Throws<SimulationEngineException>(() => session.GetSimulator("alpha").ResetAsync());
    }

    /// <summary>Serializes concurrent event processing through one Simulator actor and commits in actor order.</summary>
    [Fact]
    public async Task SimulatorActorSerializesConcurrentEvents()
    {
        TestState state = new TestState();
        await using SimulationSession session = await CreateBuilder(state, "alpha").StartAsync().ConfigureAwait(true);
        SimulatorInstance Simulator = session.GetSimulator("alpha");

        await Task.WhenAll(Enumerable.Range(0, 24).Select(index => Simulator.TriggerEventAsync(new SimulatorEvent($"event-{index}")).AsTask())).ConfigureAwait(true);

        Assert.Equal(24, Simulator.Snapshot.Revision);
        Assert.Equal(24, Simulator.Snapshot.Variables["counter"].GetInt32());
        Assert.Equal(1, state.MaximumConcurrentBehaviorCalls);
    }

    /// <summary>Honors cancellation for a command that is still waiting in the Simulator mailbox.</summary>
    [Fact]
    public async Task CancelsQueuedEventBeforeItChangesState()
    {
        TestState state = new TestState();
        await using SimulationSession session = await CreateBuilder(state, "alpha").StartAsync().ConfigureAwait(true);
        SimulatorInstance Simulator = session.GetSimulator("alpha");
        Task holding = Simulator.TriggerEventAsync(new SimulatorEvent("hold")).AsTask();
        await state.HoldEntered.Task.WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(true);
        using CancellationTokenSource cancellation = new CancellationTokenSource();
        Task queued = Simulator.TriggerEventAsync(new SimulatorEvent("cancel-me"), cancellation.Token).AsTask();
        cancellation.Cancel();
        state.ReleaseHold.TrySetResult();

        await holding.ConfigureAwait(true);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => queued).ConfigureAwait(true);
        Assert.Equal(1, Simulator.Snapshot.Revision);
    }

    /// <summary>Uses each Simulator's independent behavior and snapshot state.</summary>
    [Fact]
    public async Task SimulatorsKeepIndependentState()
    {
        TestState state = new TestState();
        await using SimulationSession session = await CreateBuilder(state, "alpha", "beta").StartAsync().ConfigureAwait(true);
        SimulatorInstance alpha = session.GetSimulator("alpha");
        SimulatorInstance beta = session.GetSimulator("beta");

        await alpha.TriggerEventAsync(new SimulatorEvent("increment")).ConfigureAwait(true);
        Assert.Equal(1, alpha.Snapshot.Variables["counter"].GetInt32());
        Assert.Equal(0, beta.Snapshot.Variables["counter"].GetInt32());

        await beta.TriggerEventAsync(new SimulatorEvent("increment")).ConfigureAwait(true);
        Assert.Equal(1, beta.Snapshot.Variables["counter"].GetInt32());
        Assert.NotSame(state.Behaviors["alpha"], state.Behaviors["beta"]);
    }

    /// <summary>Stops and restarts one Simulator without affecting its peers in the same session.</summary>
    [Fact]
    public async Task SimulatorCanStopAndRestartIndependently()
    {
        TestState state = new TestState(expectedReceivers: 2);
        await using SimulationSession session = await CreateBuilder(state, "alpha", "beta").StartAsync().ConfigureAwait(true);
        SimulatorInstance alpha = session.GetSimulator("alpha");
        SimulatorInstance beta = session.GetSimulator("beta");
        string betaEndpoint = beta.Endpoint.Address;

        await alpha.StopAsync().ConfigureAwait(true);

        Assert.False(alpha.IsRunning);
        Assert.Equal("Stopped", alpha.Snapshot.State);
        Assert.True(beta.IsRunning);
        Assert.Equal(betaEndpoint, beta.Endpoint.Address);
        await Assert.ThrowsAsync<InvalidOperationException>(async () => await alpha.ResetAsync().ConfigureAwait(true)).ConfigureAwait(true);

        await alpha.StartAsync().ConfigureAwait(true);

        Assert.True(alpha.IsRunning);
        Assert.StartsWith("fake://alpha", alpha.Endpoint.Address, StringComparison.Ordinal);
        Assert.True(beta.IsRunning);
        Assert.Equal(betaEndpoint, beta.Endpoint.Address);
        Assert.Equal(2, session.Simulators.Count(Simulator => Simulator.IsRunning));
    }

    /// <summary>Allows a caller to create a validated session with only one Simulator initially active.</summary>
    [Fact]
    public async Task SessionCanStartWithSelectedSimulatorOnly()
    {
        TestState state = new TestState(expectedReceivers: 1);
        await using SimulationSession session = await CreateBuilder(state, "alpha", "beta").StartAsync(["alpha"]).ConfigureAwait(true);

        Assert.True(session.GetSimulator("alpha").IsRunning);
        Assert.False(session.GetSimulator("beta").IsRunning);
        Assert.Equal("Stopped", session.GetSimulator("beta").Snapshot.State);
        state.FailStartSimulator = "beta";
        Assert.NotNull(await Record.ExceptionAsync(async () => await session.GetSimulator("beta").StartAsync().ConfigureAwait(true)).ConfigureAwait(true));
        Assert.True(session.GetSimulator("alpha").IsRunning);
        Assert.False(session.GetSimulator("beta").IsRunning);
        state.FailStartSimulator = null;
        await session.GetSimulator("beta").StartAsync().ConfigureAwait(true);
        Assert.True(session.GetSimulator("alpha").IsRunning);
        Assert.True(session.GetSimulator("beta").IsRunning);
    }

    /// <summary>Keeps state and adapter instances isolated across simultaneously running sessions.</summary>
    [Fact]
    public async Task ParallelSessionsKeepIndependentState()
    {
        TestState firstState = new TestState();
        TestState secondState = new TestState();
        await using SimulationSession first = await CreateBuilder(firstState, "alpha").StartAsync().ConfigureAwait(true);
        await using SimulationSession second = await CreateBuilder(secondState, "alpha").StartAsync().ConfigureAwait(true);

        await first.GetSimulator("alpha").TriggerEventAsync(new SimulatorEvent("one")).ConfigureAwait(true);

        Assert.Equal(1, first.GetSimulator("alpha").Snapshot.Variables["counter"].GetInt32());
        Assert.Equal(0, second.GetSimulator("alpha").Snapshot.Variables["counter"].GetInt32());
        Assert.NotSame(firstState.Behaviors["alpha"], secondState.Behaviors["alpha"]);
    }

    /// <summary>Caps session history while preserving monotonic sequence numbers.</summary>
    [Fact]
    public async Task TraceHistoryRemainsBounded()
    {
        TestState state = new TestState();
        await using SimulationSession session = await CreateBuilder(state, ["alpha"], false, null, 8).StartAsync().ConfigureAwait(true);

        for (int index = 0; index < 12; index++)
        {
            await session.GetSimulator("alpha").TriggerEventAsync(new SimulatorEvent($"event-{index}")).ConfigureAwait(true);
        }

        Assert.Equal(8, session.Trace.Length);
        Assert.True(session.Trace.Zip(session.Trace.Skip(1), (previous, next) => previous.Sequence < next.Sequence).All(isOrdered => isOrdered));
    }

    /// <summary>Clears retained trace history while keeping sequence numbers monotonic for future records.</summary>
    [Fact]
    public async Task ClearTraceHistoryRetainsMonotonicSequence()
    {
        TestState state = new TestState();
        await using SimulationSession session = await CreateBuilder(state, "alpha").StartAsync().ConfigureAwait(true);
        await session.GetSimulator("alpha").TriggerEventAsync(new SimulatorEvent("send")).ConfigureAwait(true);
        long lastSequence = session.GetTraceSnapshot().LatestSequence;

        session.ClearTraceHistory();

        EngineTraceSnapshot cleared = session.GetTraceSnapshot();
        Assert.Empty(cleared.Records);
        Assert.Equal(0, cleared.DroppedRecordCount);
        Assert.True(cleared.LatestSequence >= lastSequence);
        Assert.Equal(cleared.LatestSequence + 1, cleared.FirstAvailableSequence);

        await session.GetSimulator("alpha").TriggerEventAsync(new SimulatorEvent("send")).ConfigureAwait(true);
        Assert.All(session.Trace, record => Assert.True(record.Sequence > cleared.LatestSequence));
    }

    /// <summary>Simulator-level ACK routing is isolated by Simulator and transport connection.</summary>
    [Fact]
    public async Task CommunicationAcknowledgmentsAreRuntimeScoped()
    {
        TestState state = new TestState(expectedReceivers: 2);
        await using SimulationSession session = await CreateBuilder(state, "alpha", "beta").StartAsync().ConfigureAwait(true);
        SimulatorInstance alpha = session.GetSimulator("alpha");
        SimulatorInstance beta = session.GetSimulator("beta");
        ValueTask<CommunicationAcknowledgmentResult> waiting = alpha.SendWithAcknowledgmentAsync(
            "port-1", "exchange-1", new byte[] { 0x10, 0x20 }, TimeSpan.FromSeconds(2), maximumRetries: 0);

        TransportEnvelope outbound = await state.Sends.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(true);
        Assert.Equal("port-1", outbound.ConnectionId);
        Assert.Equal("exchange-1", outbound.CorrelationId);
        Assert.Equal(new byte[] { 0x10, 0x20 }, outbound.Payload);
        Assert.False(beta.AcknowledgeCommunication("port-1", "exchange-1"));
        Assert.False(alpha.AcknowledgeCommunication("port-2", "exchange-1"));
        Assert.True(alpha.AcknowledgeCommunication("port-1", "exchange-1"));
        Assert.Equal(CommunicationAcknowledgmentResult.Acknowledged, await waiting.ConfigureAwait(true));

        ValueTask<CommunicationAcknowledgmentResult> negative = alpha.SendWithAcknowledgmentAsync(
            "port-1", "exchange-2", new byte[] { 0x11 }, TimeSpan.FromSeconds(2), maximumRetries: 0);
        _ = await state.Sends.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(true);
        Assert.True(alpha.RejectCommunication("port-1", "exchange-2"));
        Assert.Equal(CommunicationAcknowledgmentResult.NegativeAcknowledged, await negative.ConfigureAwait(true));
    }

    /// <summary>Simulator reset clears connection-scoped waits without changing their correlation result semantics.</summary>
    [Fact]
    public async Task SimulatorResetCompletesCommunicationWaiters()
    {
        TestState state = new TestState();
        await using SimulationSession session = await CreateBuilder(state, "alpha").StartAsync().ConfigureAwait(true);
        SimulatorInstance simulator = session.GetSimulator("alpha");
        ValueTask<CommunicationAcknowledgmentResult> waiting = simulator.SendWithAcknowledgmentAsync(
            "port-1", "exchange-1", new byte[] { 0x10 }, TimeSpan.FromSeconds(5), maximumRetries: 2);
        _ = await state.Sends.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(true);

        await simulator.ResetAsync().ConfigureAwait(true);

        Assert.Equal(CommunicationAcknowledgmentResult.Reset, await waiting.ConfigureAwait(true));
    }

    /// <summary>Configured protocol command names route decoded ACK and NAK frames to pending exchanges.</summary>
    [Fact]
    public async Task CommunicationCommandsRouteAcknowledgmentsAutomatically()
    {
        TestState state = new TestState();
        CommunicationSessionSettings settings = new(["06"], ["15"], acknowledgmentTimeoutMilliseconds: 1000, maximumRetries: 0);
        await using SimulationSession session = await CreateBuilder(state, ["alpha"], false, null, 2048, settings).StartAsync().ConfigureAwait(true);
        SimulatorInstance simulator = session.GetSimulator("alpha");

        ValueTask<CommunicationAcknowledgmentResult> waiting = simulator.SendWithAcknowledgmentAsync(
            "port-1", "exchange-1", new byte[] { 0x10 }, CancellationToken.None);
        _ = await state.Sends.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(true);
        state.Transports["alpha"].Publish(new TransportEnvelope(simulator.Endpoint.Address, new byte[] { 0x06 }, "port-1"));

        Assert.Equal(CommunicationAcknowledgmentResult.Acknowledged, await waiting.ConfigureAwait(true));

        ValueTask<CommunicationAcknowledgmentResult> rejected = simulator.SendWithAcknowledgmentAsync(
            "port-1", "exchange-2", new byte[] { 0x11 }, CancellationToken.None);
        _ = await state.Sends.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(true);
        state.Transports["alpha"].Publish(new TransportEnvelope(simulator.Endpoint.Address, new byte[] { 0x15 }, "port-1"));

        Assert.Equal(CommunicationAcknowledgmentResult.NegativeAcknowledged, await rejected.ConfigureAwait(true));
    }

    /// <summary>Configured response correlation field routes ACKs to the matching pending exchange rather than the oldest one.</summary>
    [Fact]
    public async Task CommunicationCommandsRouteByConfiguredPayloadCorrelation()
    {
        TestState state = new TestState();
        CommunicationSessionSettings settings = new(["06"], [], acknowledgmentTimeoutMilliseconds: 1000, maximumRetries: 0, correlationField: "exchange");
        await using SimulationSession session = await CreateBuilder(state, ["alpha"], false, null, 2048, settings).StartAsync().ConfigureAwait(true);
        SimulatorInstance simulator = session.GetSimulator("alpha");

        ValueTask<CommunicationAcknowledgmentResult> first = simulator.SendWithAcknowledgmentAsync("port-1", "exchange-1", new byte[] { 0x10 }, CancellationToken.None);
        ValueTask<CommunicationAcknowledgmentResult> second = simulator.SendWithAcknowledgmentAsync("port-1", "exchange-2", new byte[] { 0x11 }, CancellationToken.None);
        _ = await state.Sends.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(true);
        _ = await state.Sends.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(true);

        state.SetDecodedPayload("""{"exchange":"exchange-2"}""");
        state.Transports["alpha"].Publish(new TransportEnvelope(simulator.Endpoint.Address, new byte[] { 0x06 }, "port-1"));
        Assert.Equal(CommunicationAcknowledgmentResult.Acknowledged, await second.ConfigureAwait(true));
        Assert.False(first.IsCompleted);

        state.SetDecodedPayload("""{"exchange":"exchange-1"}""");
        state.Transports["alpha"].Publish(new TransportEnvelope(simulator.Endpoint.Address, new byte[] { 0x06 }, "port-1"));
        Assert.Equal(CommunicationAcknowledgmentResult.Acknowledged, await first.ConfigureAwait(true));
    }

    /// <summary>Rejects duplicate protocol/framing wire-byte ownership before endpoint startup.</summary>
    [Fact]
    public async Task RejectsConflictingProtocolAndFramingByteOwnership()
    {
        TestState state = new TestState
        {
            ProtocolWireByteRoles = ImmutableHashSet.Create(WireByteRole.FrameLength, WireByteRole.Checksum),
            FramingWireByteRoles = ImmutableHashSet.Create(WireByteRole.FrameLength)
        };

        SimulationEngineException exception = await Assert.ThrowsAsync<SimulationEngineException>(async () =>
            await CreateBuilder(state, "alpha", framing: true).StartAsync().ConfigureAwait(true)).ConfigureAwait(true);

        Assert.Equal("CFG_BYTE_OWNERSHIP_CONFLICT", exception.Code);
        Assert.Contains("Length", exception.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(state.Log, entry => entry.StartsWith("transport-start:", StringComparison.Ordinal));
    }

    /// <summary>Commits a behavior snapshot before the outbound transport send completes.</summary>
    [Fact]
    public async Task SnapshotCommitPrecedesOutboundDelivery()
    {
        TestState state = new TestState();
        await using SimulationSession session = await CreateBuilder(state, "alpha").StartAsync().ConfigureAwait(true);
        await session.GetSimulator("alpha").TriggerEventAsync(new SimulatorEvent("send")).ConfigureAwait(true);
        await state.Sends.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(true);

        ImmutableArray<EngineTraceRecord> trace = session.Trace;
        EngineTraceRecord committed = Assert.Single(trace.Where(entry => entry.Kind == "StateCommitted" && entry.SimulatorId == "alpha"));
        EngineTraceRecord sent = Assert.Single(trace.Where(entry => entry.Kind == "SendCompleted" && entry.SimulatorId == "alpha"));
        Assert.True(committed.Sequence < sent.Sequence);
        Assert.Equal("send", session.GetSimulator("alpha").Snapshot.State);
    }

    /// <summary>Uses stream framing across receive chunks and processes one complete decoded frame.</summary>
    [Fact]
    public async Task StreamFramerRetainsFragmentsUntilComplete()
    {
        TestState state = new TestState();
        await using SimulationSession session = await CreateBuilder(state, "alpha", true).StartAsync().ConfigureAwait(true);
        FakeTransport transport = state.Transports["alpha"];
        transport.Publish(new TransportEnvelope("fake", [0x41]));
        transport.Publish(new TransportEnvelope("fake", [0x42]));

        string command = await state.Messages.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(true);
        Assert.Equal("4142", command);
    }

    /// <summary>Resets a Simulator generation and suppresses delayed work queued by the previous generation.</summary>
    [Fact]
    public async Task ResetSuppressesPendingDelayedSend()
    {
        ManualTimeProvider clock = new ManualTimeProvider();
        TestState state = new TestState();
        await using SimulationSession session = await CreateBuilder(state, ["alpha"], false, clock).StartAsync().ConfigureAwait(true);
        SimulatorInstance Simulator = session.GetSimulator("alpha");
        await Simulator.ScheduleSendAsync(new TransportEnvelope("fake", [0x55], correlationId: "delayed"), TimeSpan.FromSeconds(10)).ConfigureAwait(true);

        await Simulator.ResetAsync().ConfigureAwait(true);
        clock.Advance(TimeSpan.FromSeconds(11));
        await Assert.ThrowsAsync<TimeoutException>(async () =>
            await state.Sends.Reader.WaitToReadAsync().AsTask().WaitAsync(TimeSpan.FromMilliseconds(150)).ConfigureAwait(true)).ConfigureAwait(true);
        Assert.Contains(session.Trace, entry => entry.Kind == "SendSuppressedAfterReset");
        Assert.Equal(0, Simulator.Snapshot.Variables["counter"].GetInt32());
    }

    /// <summary>Rolls back every created adapter after a later Simulator fails to bind.</summary>
    [Fact]
    public async Task StartupFailureRollsBackInReverseResourceOrder()
    {
        TestState state = new TestState { FailStartSimulator = "beta" };
        SimulationEngineException exception = await Assert.ThrowsAsync<SimulationEngineException>(async () => await CreateBuilder(state, "alpha", "beta").StartAsync().ConfigureAwait(true)).ConfigureAwait(true);

        Assert.Equal("TRANSPORT_START_FAILED", exception.Code);
        Assert.Contains("transport-stop:alpha", state.Log);
        Assert.Contains("behavior-dispose:alpha", state.Log);
        Assert.Contains("behavior-dispose:beta", state.Log);
        Assert.Contains("transport-dispose:alpha", state.Log);
        Assert.Contains("transport-dispose:beta", state.Log);
        Assert.True(IndexOf(state.Log, "behavior-dispose:beta") < IndexOf(state.Log, "behavior-dispose:alpha"));
    }

    /// <summary>Cancels blocked startup and still releases previously and partially acquired resources.</summary>
    [Fact]
    public async Task StartupCancellationRollsBackResources()
    {
        TestState state = new TestState { BlockStartSimulator = "beta" };
        using CancellationTokenSource cancellation = new CancellationTokenSource();
        Task<SimulationSession> start = CreateBuilder(state, "alpha", "beta").StartAsync(cancellation.Token).AsTask();
        await state.BlockedStart.Task.WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(true);
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => start).ConfigureAwait(true);
        Assert.Contains("transport-stop:alpha", state.Log);
        Assert.Contains("transport-dispose:beta", state.Log);
        Assert.Contains("behavior-dispose:alpha", state.Log);
    }

    /// <summary>Stops and disposes adapter instances deterministically in reverse Simulator acquisition order.</summary>
    [Fact]
    public async Task DisposeStopsAndReleasesAdaptersInReverseOrder()
    {
        TestState state = new TestState(expectedReceivers: 2);
        SimulationSession session = await CreateBuilder(state, "alpha", "beta").StartAsync().ConfigureAwait(true);
        await state.AllReceiversStarted.Task.WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(true);

        await session.DisposeAsync().ConfigureAwait(true);

        Assert.Equal(SimulationLifecycle.Disposed, session.Lifecycle);
        Assert.True(IndexOf(state.Log, "transport-stop:beta") < IndexOf(state.Log, "behavior-dispose:beta"));
        Assert.True(IndexOf(state.Log, "behavior-dispose:beta") < IndexOf(state.Log, "transport-dispose:beta"));
        Assert.True(IndexOf(state.Log, "transport-dispose:beta") < IndexOf(state.Log, "transport-stop:alpha"));
        Assert.True(IndexOf(state.Log, "transport-stop:alpha") < IndexOf(state.Log, "behavior-dispose:alpha"));
    }

    private static SimulationBuilder CreateBuilder(TestState state, params string[] simulatorIds)
    {
        return CreateBuilder(state, simulatorIds, false, null, 2048);
    }

    private static SimulationBuilder CreateBuilder(TestState state, string simulatorId, bool framing, TimeProvider? timeProvider = null)
    {
        return CreateBuilder(state, [simulatorId], framing, timeProvider, 2048);
    }

    private static SimulationBuilder CreateBuilder(TestState state, string[] simulatorIds, bool framing, TimeProvider? timeProvider, int traceCapacity = 2048,
        CommunicationSessionSettings? communication = null)
    {
        ImmutableArray<SimulatorDefinition> Simulators = simulatorIds.Select(id => new SimulatorDefinition(
            id,
            id,
            Selection("transport.fake"),
            Selection("protocol.fake"),
            Selection("behavior.fake", $"{{\"simulatorId\":\"{id}\"}}"),
            framing ? Selection("framing.fake") : null,
            communication: communication)).ToImmutableArray();
        SimulationDefinition definition = new SimulationDefinition("1.0", "engine integration", Simulators);
        SimulationEngineOptions options = new SimulationEngineOptions(timeProvider: timeProvider, traceCapacity: traceCapacity);
        SimulationBuilder builder = new SimulationBuilder(definition, new TestResolver(state), options);
        foreach (string id in simulatorIds)
        {
            builder.WithSimulatorProfile(id, Profile());
        }

        state.ExpectedReceivers = simulatorIds.Length;
        return builder;
    }

    private static PluginSelection Selection(string pluginId, string settings = "{}")
    {
        using JsonDocument document = JsonDocument.Parse(settings);
        return new PluginSelection(pluginId, document.RootElement);
    }

    private static JsonElement Profile()
    {
        using JsonDocument document = JsonDocument.Parse("""{"behavior":{"initialState":"idle","variables":{"counter":0}}}""");
        return document.RootElement.Clone();
    }

    private static int IndexOf(IEnumerable<string> entries, string expected)
    {
        return Array.IndexOf(entries.ToArray(), expected);
    }

    private sealed class TestResolver(TestState state) : IExtensionResolver
    {
        public TContract Create<TContract>(string id, JsonElement settings, ExtensionContext context) where TContract : class
        {
            object instance = typeof(TContract) == typeof(ITransportAdapter) ? new FakeTransport(state) :
                typeof(TContract) == typeof(IFramingAdapter) ? new PairFraming(state) :
                typeof(TContract) == typeof(IProtocolAdapter) ? new FakeProtocol(state) :
                typeof(TContract) == typeof(ISimulatorBehaviorAdapter) ? new FakeBehavior(state, settings.GetProperty("simulatorId").GetString()!) :
                throw new InvalidOperationException($"Unexpected contract {typeof(TContract)}");
            return (TContract)instance;
        }

        public IReadOnlyList<ExtensionDescriptor> Describe<TContract>() where TContract : class
        {
            return [];
        }
    }

    private sealed class FakeTransport(TestState state) : ITransportAdapter
    {
        private readonly Channel<TransportEnvelope> _incoming = Channel.CreateUnbounded<TransportEnvelope>();
        private string _simulatorId = string.Empty;
        public TransportCapabilities Capabilities => TransportCapabilities.None;

        public async ValueTask<SimulationEndpoint> StartAsync(TransportStartContext context, CancellationToken cancellationToken)
        {
            _simulatorId = context.SimulatorId;
            state.Transports[_simulatorId] = this;
            state.Log.Enqueue($"transport-start:{_simulatorId}");
            if (state.FailStartSimulator == _simulatorId)
            {
                throw new IOException("synthetic bind failure");
            }

            if (state.BlockStartSimulator == _simulatorId)
            {
                state.BlockedStart.TrySetResult();
                await state.AllowStart.Task.WaitAsync(cancellationToken).ConfigureAwait(true);
            }

            return new SimulationEndpoint("test", $"fake://{_simulatorId}");
        }

        public async IAsyncEnumerable<TransportEnvelope> ReceiveAsync([System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
        {
            state.Log.Enqueue($"receive-start:{_simulatorId}");
            state.ReceiverStarted();
            await foreach (TransportEnvelope? envelope in _incoming.Reader.ReadAllAsync(cancellationToken).ConfigureAwait(true))
            {
                yield return envelope;
            }
        }

        public ValueTask SendAsync(TransportEnvelope envelope, CancellationToken cancellationToken)
        {
            state.Log.Enqueue($"send:{_simulatorId}:{envelope.CorrelationId}");
            return state.Sends.Writer.WriteAsync(envelope, cancellationToken);
        }

        public ValueTask StopAsync(CancellationToken cancellationToken)
        {
            state.Log.Enqueue($"transport-stop:{_simulatorId}");
            _incoming.Writer.TryComplete();
            return ValueTask.CompletedTask;
        }

        public ValueTask DisposeAsync()
        {
            state.Log.Enqueue($"transport-dispose:{_simulatorId}");
            return ValueTask.CompletedTask;
        }

        public void Publish(TransportEnvelope envelope)
        {
            _incoming.Writer.TryWrite(envelope);
        }

        public void CompleteIncoming()
        {
            _incoming.Writer.TryComplete();
        }
    }

    private sealed class FakeProtocol(TestState state) : IProtocolAdapter, IWireByteOwnership
    {
        public IReadOnlySet<WireByteRole> OwnedWireByteRoles => state.ProtocolWireByteRoles;

        public ProtocolDecodeResult Decode(TransportEnvelope completeFrame, ProtocolContext context)
        {
            using JsonDocument payload = JsonDocument.Parse(state.DecodedPayload?.GetRawText() ?? "{}");
            string command = Convert.ToHexString(completeFrame.Payload.AsSpan());
            return new ProtocolDecodeResult(ProtocolDecodeStatus.Valid,
                new ProtocolMessage("protocol.fake", command, completeFrame.Payload, payload.RootElement.Clone(), ImmutableDictionary<string, string>.Empty, completeFrame.CorrelationId));
        }

        public TransportEnvelope Encode(ProtocolMessage message, ProtocolContext context)
        {
            return new("fake", message.RawFrame.AsSpan(), correlationId: message.CorrelationId);
        }
    }

    private sealed class PairFraming(TestState state) : IFramingAdapter, IWireByteOwnership
    {
        public IReadOnlySet<WireByteRole> OwnedWireByteRoles => state.FramingWireByteRoles;

        public FrameDecodeResult TryReadFrame(ReadOnlySequence<byte> buffer, FramingContext context)
        {
            if (buffer.Length < 2)
            {
                return new FrameDecodeResult(FrameDecodeStatus.Incomplete, 0, (int)buffer.Length, []);
            }

            byte[] bytes = buffer.Slice(0, 2).ToArray();
            return new FrameDecodeResult(FrameDecodeStatus.Complete, 2, 2, ImmutableArray.CreateRange(bytes));
        }

        public ImmutableArray<byte> Frame(ReadOnlyMemory<byte> payload, FramingContext context)
        {
            return ImmutableArray.CreateRange(payload.ToArray());
        }
    }

    private sealed class FakeBehavior(TestState state, string simulatorId) : ISimulatorBehaviorAdapter
    {
        private int _count;

        public ValueTask InitializeAsync(SimulatorContext context, CancellationToken cancellationToken)
        {
            state.Behaviors[simulatorId] = this;
            state.Log.Enqueue($"behavior-ready:{simulatorId}");
            return ValueTask.CompletedTask;
        }

        public ValueTask<SimulatorActionPlan> HandleMessageAsync(ProtocolMessage message, SimulatorSnapshot snapshot, CancellationToken cancellationToken)
        {
            state.Messages.Writer.TryWrite(message.Command);
            return ValueTask.FromResult(new SimulatorActionPlan());
        }

        public async ValueTask<SimulatorActionPlan> HandleEventAsync(SimulatorEvent simulatorEvent, SimulatorSnapshot snapshot, CancellationToken cancellationToken)
        {
            int active = state.EnterBehavior();
            try
            {
                if (simulatorEvent.Name == "hold")
                {
                    state.HoldEntered.TrySetResult();
                    await state.ReleaseHold.Task.WaitAsync(cancellationToken).ConfigureAwait(true);
                }

                await Task.Yield();
                int count = ++_count;
                state.Log.Enqueue($"event:{simulatorId}:{simulatorEvent.Name}:{count}");
                using JsonDocument value = JsonDocument.Parse(count.ToString(System.Globalization.CultureInfo.InvariantCulture));
                ImmutableArray<TransportEnvelope> outgoing = simulatorEvent.Name == "send"
                    ? ImmutableArray.Create(new TransportEnvelope("fake", [0x55], correlationId: "event-correlation"))
                    : ImmutableArray<TransportEnvelope>.Empty;
                return new SimulatorActionPlan(simulatorEvent.Name, ImmutableDictionary<string, JsonElement>.Empty.Add("counter", value.RootElement.Clone()), outgoing);
            }
            finally { state.ExitBehavior(active); }
        }

        public ValueTask ResetAsync(CancellationToken cancellationToken)
        {
            _count = 0;
            state.Log.Enqueue($"behavior-reset:{simulatorId}");
            return ValueTask.CompletedTask;
        }

        public ValueTask DisposeAsync()
        {
            state.Log.Enqueue($"behavior-dispose:{simulatorId}");
            return ValueTask.CompletedTask;
        }
    }

    private sealed class TestState(int expectedReceivers = 0)
    {
        private int _receiverCount;
        private int _activeBehaviorCalls;
        private int _maximumConcurrentBehaviorCalls;
        public ConcurrentQueue<string> Log { get; } = new();
        public ConcurrentDictionary<string, FakeTransport> Transports { get; } = new(StringComparer.Ordinal);
        public ConcurrentDictionary<string, FakeBehavior> Behaviors { get; } = new(StringComparer.Ordinal);
        public Channel<TransportEnvelope> Sends { get; } = Channel.CreateUnbounded<TransportEnvelope>();
        public Channel<string> Messages { get; } = Channel.CreateUnbounded<string>();
        public TaskCompletionSource AllReceiversStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource BlockedStart { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource AllowStart { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource HoldEntered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource ReleaseHold { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public string? FailStartSimulator
        {
            get; set;
        }
        public string? BlockStartSimulator
        {
            get; init;
        }
        public IReadOnlySet<WireByteRole> ProtocolWireByteRoles { get; init; } = ImmutableHashSet<WireByteRole>.Empty;
        public IReadOnlySet<WireByteRole> FramingWireByteRoles { get; init; } = ImmutableHashSet<WireByteRole>.Empty;
        public int ExpectedReceivers { get; set; } = expectedReceivers;
        public JsonElement? DecodedPayload { get; private set; }
        public int MaximumConcurrentBehaviorCalls => Volatile.Read(ref _maximumConcurrentBehaviorCalls);

        public void SetDecodedPayload(string json)
        {
            using JsonDocument document = JsonDocument.Parse(json);
            DecodedPayload = document.RootElement.Clone();
        }

        public void ReceiverStarted()
        {
            if (Interlocked.Increment(ref _receiverCount) == ExpectedReceivers)
            {
                AllReceiversStarted.TrySetResult();
            }
        }

        public int EnterBehavior()
        {
            int active = Interlocked.Increment(ref _activeBehaviorCalls);
            int observed;
            while (active > (observed = Volatile.Read(ref _maximumConcurrentBehaviorCalls)) &&
                   Interlocked.CompareExchange(ref _maximumConcurrentBehaviorCalls, active, observed) != observed)
            {
            }

            return active;
        }

        public void ExitBehavior(int active)
        {
            Interlocked.Decrement(ref _activeBehaviorCalls);
        }
    }

    private sealed class ManualTimeProvider : TimeProvider
    {
        private readonly object _gate = new();
        private readonly List<ManualTimer> _timers = [];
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
            return timer;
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
