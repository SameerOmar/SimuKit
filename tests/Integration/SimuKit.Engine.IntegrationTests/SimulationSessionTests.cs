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
    public async Task StartupHasReadinessBarrierAcrossDevices()
    {
        TestState state = new TestState(expectedReceivers: 2);
        await using SimulationSession session = await CreateBuilder(state, "alpha", "beta").StartAsync().ConfigureAwait(true);
        await state.AllReceiversStarted.Task.WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(true);

        Assert.Equal(SimulationLifecycle.Running, session.Lifecycle);
        Assert.Equal(2, session.Devices.Length);
        Assert.All(session.Devices, device => Assert.StartsWith("fake://", device.Endpoint.Address, StringComparison.Ordinal));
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
        Assert.Throws<SimulationEngineException>(() => session.GetDevice("alpha").ResetAsync());
    }

    /// <summary>Serializes concurrent event processing through one device actor and commits in actor order.</summary>
    [Fact]
    public async Task DeviceActorSerializesConcurrentEvents()
    {
        TestState state = new TestState();
        await using SimulationSession session = await CreateBuilder(state, "alpha").StartAsync().ConfigureAwait(true);
        SimulationDevice device = session.GetDevice("alpha");

        await Task.WhenAll(Enumerable.Range(0, 24).Select(index => device.TriggerEventAsync(new DeviceEvent($"event-{index}")).AsTask())).ConfigureAwait(true);

        Assert.Equal(24, device.Snapshot.Revision);
        Assert.Equal(24, device.Snapshot.Variables["counter"].GetInt32());
        Assert.Equal(1, state.MaximumConcurrentBehaviorCalls);
    }

    /// <summary>Honors cancellation for a command that is still waiting in the device mailbox.</summary>
    [Fact]
    public async Task CancelsQueuedEventBeforeItChangesState()
    {
        TestState state = new TestState();
        await using SimulationSession session = await CreateBuilder(state, "alpha").StartAsync().ConfigureAwait(true);
        SimulationDevice device = session.GetDevice("alpha");
        Task holding = device.TriggerEventAsync(new DeviceEvent("hold")).AsTask();
        await state.HoldEntered.Task.WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(true);
        using CancellationTokenSource cancellation = new CancellationTokenSource();
        Task queued = device.TriggerEventAsync(new DeviceEvent("cancel-me"), cancellation.Token).AsTask();
        cancellation.Cancel();
        state.ReleaseHold.TrySetResult();

        await holding.ConfigureAwait(true);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => queued).ConfigureAwait(true);
        Assert.Equal(1, device.Snapshot.Revision);
    }

    /// <summary>Uses each device's independent behavior and snapshot state.</summary>
    [Fact]
    public async Task DevicesKeepIndependentState()
    {
        TestState state = new TestState();
        await using SimulationSession session = await CreateBuilder(state, "alpha", "beta").StartAsync().ConfigureAwait(true);
        SimulationDevice alpha = session.GetDevice("alpha");
        SimulationDevice beta = session.GetDevice("beta");

        await alpha.TriggerEventAsync(new DeviceEvent("increment")).ConfigureAwait(true);
        Assert.Equal(1, alpha.Snapshot.Variables["counter"].GetInt32());
        Assert.Equal(0, beta.Snapshot.Variables["counter"].GetInt32());

        await beta.TriggerEventAsync(new DeviceEvent("increment")).ConfigureAwait(true);
        Assert.Equal(1, beta.Snapshot.Variables["counter"].GetInt32());
        Assert.NotSame(state.Behaviors["alpha"], state.Behaviors["beta"]);
    }

    /// <summary>Stops and restarts one device without affecting its peers in the same session.</summary>
    [Fact]
    public async Task DeviceCanStopAndRestartIndependently()
    {
        TestState state = new TestState(expectedReceivers: 2);
        await using SimulationSession session = await CreateBuilder(state, "alpha", "beta").StartAsync().ConfigureAwait(true);
        SimulationDevice alpha = session.GetDevice("alpha");
        SimulationDevice beta = session.GetDevice("beta");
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
        Assert.Equal(2, session.Devices.Count(device => device.IsRunning));
    }

    /// <summary>Allows a caller to create a validated session with only one device initially active.</summary>
    [Fact]
    public async Task SessionCanStartWithSelectedDeviceOnly()
    {
        TestState state = new TestState(expectedReceivers: 1);
        await using SimulationSession session = await CreateBuilder(state, "alpha", "beta").StartAsync(["alpha"]).ConfigureAwait(true);

        Assert.True(session.GetDevice("alpha").IsRunning);
        Assert.False(session.GetDevice("beta").IsRunning);
        Assert.Equal("Stopped", session.GetDevice("beta").Snapshot.State);
        state.FailStartDevice = "beta";
        Assert.NotNull(await Record.ExceptionAsync(async () => await session.GetDevice("beta").StartAsync().ConfigureAwait(true)).ConfigureAwait(true));
        Assert.True(session.GetDevice("alpha").IsRunning);
        Assert.False(session.GetDevice("beta").IsRunning);
        state.FailStartDevice = null;
        await session.GetDevice("beta").StartAsync().ConfigureAwait(true);
        Assert.True(session.GetDevice("alpha").IsRunning);
        Assert.True(session.GetDevice("beta").IsRunning);
    }

    /// <summary>Keeps state and adapter instances isolated across simultaneously running sessions.</summary>
    [Fact]
    public async Task ParallelSessionsKeepIndependentState()
    {
        TestState firstState = new TestState();
        TestState secondState = new TestState();
        await using SimulationSession first = await CreateBuilder(firstState, "alpha").StartAsync().ConfigureAwait(true);
        await using SimulationSession second = await CreateBuilder(secondState, "alpha").StartAsync().ConfigureAwait(true);

        await first.GetDevice("alpha").TriggerEventAsync(new DeviceEvent("one")).ConfigureAwait(true);

        Assert.Equal(1, first.GetDevice("alpha").Snapshot.Variables["counter"].GetInt32());
        Assert.Equal(0, second.GetDevice("alpha").Snapshot.Variables["counter"].GetInt32());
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
            await session.GetDevice("alpha").TriggerEventAsync(new DeviceEvent($"event-{index}")).ConfigureAwait(true);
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
        await session.GetDevice("alpha").TriggerEventAsync(new DeviceEvent("send")).ConfigureAwait(true);
        long lastSequence = session.GetTraceSnapshot().LatestSequence;

        session.ClearTraceHistory();

        EngineTraceSnapshot cleared = session.GetTraceSnapshot();
        Assert.Empty(cleared.Records);
        Assert.Equal(0, cleared.DroppedRecordCount);
        Assert.Equal(lastSequence, cleared.LatestSequence);
        Assert.Equal(lastSequence + 1, cleared.FirstAvailableSequence);

        await session.GetDevice("alpha").TriggerEventAsync(new DeviceEvent("send")).ConfigureAwait(true);
        Assert.All(session.Trace, record => Assert.True(record.Sequence > lastSequence));
    }

    /// <summary>Commits a behavior snapshot before the outbound transport send completes.</summary>
    [Fact]
    public async Task SnapshotCommitPrecedesOutboundDelivery()
    {
        TestState state = new TestState();
        await using SimulationSession session = await CreateBuilder(state, "alpha").StartAsync().ConfigureAwait(true);
        await session.GetDevice("alpha").TriggerEventAsync(new DeviceEvent("send")).ConfigureAwait(true);
        await state.Sends.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(true);

        ImmutableArray<EngineTraceRecord> trace = session.Trace;
        EngineTraceRecord committed = Assert.Single(trace.Where(entry => entry.Kind == "StateCommitted" && entry.DeviceId == "alpha"));
        EngineTraceRecord sent = Assert.Single(trace.Where(entry => entry.Kind == "SendCompleted" && entry.DeviceId == "alpha"));
        Assert.True(committed.Sequence < sent.Sequence);
        Assert.Equal("send", session.GetDevice("alpha").Snapshot.State);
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

    /// <summary>Resets a device generation and suppresses delayed work queued by the previous generation.</summary>
    [Fact]
    public async Task ResetSuppressesPendingDelayedSend()
    {
        ManualTimeProvider clock = new ManualTimeProvider();
        TestState state = new TestState();
        await using SimulationSession session = await CreateBuilder(state, ["alpha"], false, clock).StartAsync().ConfigureAwait(true);
        SimulationDevice device = session.GetDevice("alpha");
        await device.ScheduleSendAsync(new TransportEnvelope("fake", [0x55], correlationId: "delayed"), TimeSpan.FromSeconds(10)).ConfigureAwait(true);

        await device.ResetAsync().ConfigureAwait(true);
        clock.Advance(TimeSpan.FromSeconds(11));
        await Assert.ThrowsAsync<TimeoutException>(async () =>
            await state.Sends.Reader.WaitToReadAsync().AsTask().WaitAsync(TimeSpan.FromMilliseconds(150)).ConfigureAwait(true)).ConfigureAwait(true);
        Assert.Contains(session.Trace, entry => entry.Kind == "SendSuppressedAfterReset");
        Assert.Equal(0, device.Snapshot.Variables["counter"].GetInt32());
    }

    /// <summary>Rolls back every created adapter after a later device fails to bind.</summary>
    [Fact]
    public async Task StartupFailureRollsBackInReverseResourceOrder()
    {
        TestState state = new TestState { FailStartDevice = "beta" };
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
        TestState state = new TestState { BlockStartDevice = "beta" };
        using CancellationTokenSource cancellation = new CancellationTokenSource();
        Task<SimulationSession> start = CreateBuilder(state, "alpha", "beta").StartAsync(cancellation.Token).AsTask();
        await state.BlockedStart.Task.WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(true);
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => start).ConfigureAwait(true);
        Assert.Contains("transport-stop:alpha", state.Log);
        Assert.Contains("transport-dispose:beta", state.Log);
        Assert.Contains("behavior-dispose:alpha", state.Log);
    }

    /// <summary>Stops and disposes adapter instances deterministically in reverse device acquisition order.</summary>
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

    private static SimulationBuilder CreateBuilder(TestState state, params string[] deviceIds)
    {
        return CreateBuilder(state, deviceIds, false, null, 2048);
    }

    private static SimulationBuilder CreateBuilder(TestState state, string deviceId, bool framing, TimeProvider? timeProvider = null)
    {
        return CreateBuilder(state, [deviceId], framing, timeProvider, 2048);
    }

    private static SimulationBuilder CreateBuilder(TestState state, string[] deviceIds, bool framing, TimeProvider? timeProvider, int traceCapacity = 2048)
    {
        ImmutableArray<DeviceDefinition> devices = deviceIds.Select(id => new DeviceDefinition(
            id,
            id,
            Selection("transport.fake"),
            Selection("protocol.fake"),
            Selection("behavior.fake", $"{{\"deviceId\":\"{id}\"}}"),
            framing ? Selection("framing.fake") : null)).ToImmutableArray();
        SimulationDefinition definition = new SimulationDefinition("1.0", "engine integration", devices);
        SimulationEngineOptions options = new SimulationEngineOptions(timeProvider: timeProvider, traceCapacity: traceCapacity);
        SimulationBuilder builder = new SimulationBuilder(definition, new TestResolver(state), options);
        foreach (string id in deviceIds)
        {
            builder.WithDeviceProfile(id, Profile());
        }

        state.ExpectedReceivers = deviceIds.Length;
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
                typeof(TContract) == typeof(IFramingAdapter) ? new PairFraming() :
                typeof(TContract) == typeof(IProtocolAdapter) ? new FakeProtocol() :
                typeof(TContract) == typeof(IDeviceBehaviorAdapter) ? new FakeBehavior(state, settings.GetProperty("deviceId").GetString()!) :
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
        private string _deviceId = string.Empty;
        public TransportCapabilities Capabilities => TransportCapabilities.None;

        public async ValueTask<SimulationEndpoint> StartAsync(TransportStartContext context, CancellationToken cancellationToken)
        {
            _deviceId = context.DeviceId;
            state.Transports[_deviceId] = this;
            state.Log.Enqueue($"transport-start:{_deviceId}");
            if (state.FailStartDevice == _deviceId)
            {
                throw new IOException("synthetic bind failure");
            }

            if (state.BlockStartDevice == _deviceId)
            {
                state.BlockedStart.TrySetResult();
                await state.AllowStart.Task.WaitAsync(cancellationToken).ConfigureAwait(true);
            }

            return new SimulationEndpoint("test", $"fake://{_deviceId}");
        }

        public async IAsyncEnumerable<TransportEnvelope> ReceiveAsync([System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
        {
            state.Log.Enqueue($"receive-start:{_deviceId}");
            state.ReceiverStarted();
            await foreach (TransportEnvelope? envelope in _incoming.Reader.ReadAllAsync(cancellationToken).ConfigureAwait(true))
            {
                yield return envelope;
            }
        }

        public ValueTask SendAsync(TransportEnvelope envelope, CancellationToken cancellationToken)
        {
            state.Log.Enqueue($"send:{_deviceId}:{envelope.CorrelationId}");
            return state.Sends.Writer.WriteAsync(envelope, cancellationToken);
        }

        public ValueTask StopAsync(CancellationToken cancellationToken)
        {
            state.Log.Enqueue($"transport-stop:{_deviceId}");
            _incoming.Writer.TryComplete();
            return ValueTask.CompletedTask;
        }

        public ValueTask DisposeAsync()
        {
            state.Log.Enqueue($"transport-dispose:{_deviceId}");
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

    private sealed class FakeProtocol : IProtocolAdapter
    {
        public ProtocolDecodeResult Decode(TransportEnvelope completeFrame, ProtocolContext context)
        {
            using JsonDocument payload = JsonDocument.Parse("{}");
            string command = Convert.ToHexString(completeFrame.Payload.AsSpan());
            return new ProtocolDecodeResult(ProtocolDecodeStatus.Valid,
                new ProtocolMessage("protocol.fake", command, completeFrame.Payload, payload.RootElement.Clone(), ImmutableDictionary<string, string>.Empty, completeFrame.CorrelationId));
        }

        public TransportEnvelope Encode(ProtocolMessage message, ProtocolContext context)
        {
            return new("fake", message.RawFrame.AsSpan(), correlationId: message.CorrelationId);
        }
    }

    private sealed class PairFraming : IFramingAdapter
    {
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

    private sealed class FakeBehavior(TestState state, string deviceId) : IDeviceBehaviorAdapter
    {
        private int _count;

        public ValueTask InitializeAsync(DeviceContext context, CancellationToken cancellationToken)
        {
            state.Behaviors[deviceId] = this;
            state.Log.Enqueue($"behavior-ready:{deviceId}");
            return ValueTask.CompletedTask;
        }

        public ValueTask<DeviceActionPlan> HandleMessageAsync(ProtocolMessage message, DeviceSnapshot snapshot, CancellationToken cancellationToken)
        {
            state.Messages.Writer.TryWrite(message.Command);
            return ValueTask.FromResult(new DeviceActionPlan());
        }

        public async ValueTask<DeviceActionPlan> HandleEventAsync(DeviceEvent deviceEvent, DeviceSnapshot snapshot, CancellationToken cancellationToken)
        {
            int active = state.EnterBehavior();
            try
            {
                if (deviceEvent.Name == "hold")
                {
                    state.HoldEntered.TrySetResult();
                    await state.ReleaseHold.Task.WaitAsync(cancellationToken).ConfigureAwait(true);
                }

                await Task.Yield();
                int count = ++_count;
                state.Log.Enqueue($"event:{deviceId}:{deviceEvent.Name}:{count}");
                using JsonDocument value = JsonDocument.Parse(count.ToString(System.Globalization.CultureInfo.InvariantCulture));
                ImmutableArray<TransportEnvelope> outgoing = deviceEvent.Name == "send"
                    ? ImmutableArray.Create(new TransportEnvelope("fake", [0x55], correlationId: "event-correlation"))
                    : ImmutableArray<TransportEnvelope>.Empty;
                return new DeviceActionPlan(deviceEvent.Name, ImmutableDictionary<string, JsonElement>.Empty.Add("counter", value.RootElement.Clone()), outgoing);
            }
            finally { state.ExitBehavior(active); }
        }

        public ValueTask ResetAsync(CancellationToken cancellationToken)
        {
            _count = 0;
            state.Log.Enqueue($"behavior-reset:{deviceId}");
            return ValueTask.CompletedTask;
        }

        public ValueTask DisposeAsync()
        {
            state.Log.Enqueue($"behavior-dispose:{deviceId}");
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
        public string? FailStartDevice
        {
            get; set;
        }
        public string? BlockStartDevice
        {
            get; init;
        }
        public int ExpectedReceivers { get; set; } = expectedReceivers;
        public int MaximumConcurrentBehaviorCalls => Volatile.Read(ref _maximumConcurrentBehaviorCalls);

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
