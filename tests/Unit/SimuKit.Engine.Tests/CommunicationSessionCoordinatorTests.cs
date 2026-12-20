// -----------------------------------------------------------------------
//  <copyright file="CommunicationSessionCoordinatorTests.cs" company="Excerya">
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Text.Json;
using SimuKit.Abstractions.Models;
using SimuKit.Abstractions.Plugins;
using SimuKit.Engine;
using Xunit;

namespace SimuKit.Engine.Tests;

/// <summary>Verifies connection-scoped acknowledgment and response replay behavior.</summary>
public sealed class CommunicationSessionCoordinatorTests
{
    /// <summary>An acknowledgment completes only the matching connection exchange.</summary>
    [Fact]
    public async Task AcknowledgesMatchingConnectionAndCorrelation()
    {
        CommunicationSessionCoordinator coordinator = new(TimeProvider.System);
        TaskCompletionSource sent = new(TaskCreationOptions.RunContinuationsAsynchronously);

        ValueTask<CommunicationAcknowledgmentResult> operation = coordinator.SendUntilAcknowledgedAsync(
            "connection-a", "request-1", new byte[] { 1, 2 }, (_, _) =>
            {
                sent.TrySetResult();
                return ValueTask.CompletedTask;
            }, TimeSpan.FromSeconds(2), maximumRetries: 0);

        await sent.Task.WaitAsync(TimeSpan.FromSeconds(1)).ConfigureAwait(true);
        Assert.False(coordinator.Acknowledge("connection-b", "request-1"));
        Assert.False(coordinator.Acknowledge("connection-a", "other-request"));
        Assert.True(coordinator.Acknowledge("connection-a", "request-1"));
        Assert.Equal(CommunicationAcknowledgmentResult.Acknowledged, await operation.ConfigureAwait(true));
    }

    /// <summary>Connection reset releases pending exchanges without changing Simulator state.</summary>
    [Fact]
    public async Task ResetCompletesPendingExchange()
    {
        CommunicationSessionCoordinator coordinator = new(TimeProvider.System);
        TaskCompletionSource sent = new(TaskCreationOptions.RunContinuationsAsynchronously);
        ValueTask<CommunicationAcknowledgmentResult> operation = coordinator.SendUntilAcknowledgedAsync(
            "connection-a", "request-1", new byte[] { 1 }, (_, _) =>
            {
                sent.TrySetResult();
                return ValueTask.CompletedTask;
            }, TimeSpan.FromSeconds(5), maximumRetries: 2);

        await sent.Task.WaitAsync(TimeSpan.FromSeconds(1)).ConfigureAwait(true);
        coordinator.ResetConnection("connection-a");
        Assert.Equal(CommunicationAcknowledgmentResult.Reset, await operation.ConfigureAwait(true));
    }

    /// <summary>Cached responses replay only for the matching connection and request ID.</summary>
    [Fact]
    public async Task ReplaysCachedResponseAndRespectsConnectionIsolation()
    {
        CommunicationSessionCoordinator coordinator = new(TimeProvider.System, maximumCachedResponses: 2);
        TransportEnvelope response = new("endpoint", new byte[] { 0x06 }, "connection-a");
        coordinator.CacheResponse("connection-a", "request-1", response);
        TransportEnvelope? replay = null;

        Assert.False(await coordinator.TryReplayCachedResponseAsync("connection-b", "request-1", (value, _) =>
        {
            replay = value;
            return ValueTask.CompletedTask;
        }));
        Assert.True(await coordinator.TryReplayCachedResponseAsync("connection-a", "request-1", (value, _) =>
        {
            replay = value;
            return ValueTask.CompletedTask;
        }));
        Assert.Same(response, replay);

        coordinator.ResetConnection("connection-a");
        Assert.False(await coordinator.TryReplayCachedResponseAsync("connection-a", "request-1", (_, _) => ValueTask.CompletedTask));
    }

    /// <summary>Timeout causes a bounded retransmission count.</summary>
    [Fact]
    public async Task RetransmitsUntilRetryLimitThenTimesOut()
    {
        CommunicationSessionCoordinator coordinator = new(TimeProvider.System);
        int transmissions = 0;

        CommunicationAcknowledgmentResult result = await coordinator.SendUntilAcknowledgedAsync(
            "connection-a", "request-1", new byte[] { 1 }, (_, _) =>
            {
                Interlocked.Increment(ref transmissions);
                return ValueTask.CompletedTask;
            }, TimeSpan.FromMilliseconds(5), maximumRetries: 2);

        Assert.Equal(CommunicationAcknowledgmentResult.TimedOut, result);
        Assert.Equal(3, transmissions);
    }

    /// <summary>Runtime supplies logical handles, enforces bounded history and closes scoped connections.</summary>
    [Fact]
    public async Task SdkRuntimeManagesConnectionAndInvocationHistory()
    {
        FakeSdkAdapter adapter = new();
        SdkInvocationRuntime runtime = new(adapter, TimeProvider.System, historyCapacity: 1);
        try
        {
            await runtime.OpenAsync("connection-a").ConfigureAwait(true);
            await runtime.OpenAsync("connection-b").ConfigureAwait(true);
            SdkFunctionInvocation call = new("reader.status", "corr-2", [], TimeSpan.FromSeconds(1));

            SdkInvocationResult result = await runtime.InvokeAsync("connection-a", call).ConfigureAwait(true);

            Assert.Equal("logical:connection-a", adapter.LastInvocation!.LogicalHandle);
            Assert.Null(result.ErrorCode);
            Assert.Single(runtime.History);
            Assert.Equal("corr-2", runtime.History[0].CorrelationId);
            await runtime.CloseAsync("connection-a").ConfigureAwait(true);
            Assert.Contains("logical:connection-a", adapter.ClosedHandles);
        }
        finally
        {
            await runtime.DisposeAsync().ConfigureAwait(true);
        }
    }

    /// <summary>Invocation timeout uses the injected clock and records a bounded timeout outcome.</summary>
    [Fact]
    public async Task SdkRuntimeTimeoutUsesTimeProvider()
    {
        ManualTimeProvider clock = new();
        FakeSdkAdapter adapter = new() { BlockInvocation = true };
        SdkInvocationRuntime runtime = new(adapter, clock);
        try
        {
            await runtime.OpenAsync("connection-a").ConfigureAwait(true);
            SdkFunctionInvocation invocation = new("reader.read", "corr-timeout", [], TimeSpan.FromSeconds(2));
            Task<SdkInvocationResult> operation = runtime.InvokeAsync("connection-a", invocation).AsTask();
            await adapter.InvocationStarted.Task.WaitAsync(TimeSpan.FromSeconds(1)).ConfigureAwait(true);
            clock.Advance(TimeSpan.FromSeconds(2));

            SdkInvocationResult result = await operation.WaitAsync(TimeSpan.FromSeconds(1)).ConfigureAwait(true);

            Assert.Equal("SDK_TIMEOUT", result.ErrorCode);
            Assert.Equal("SDK_TIMEOUT", Assert.Single(runtime.History).ErrorCode);
        }
        finally
        {
            await runtime.DisposeAsync().ConfigureAwait(true);
        }
    }

    /// <summary>Caller cancellation propagates through SDK invocation and is retained in metadata history.</summary>
    [Fact]
    public async Task SdkRuntimeCancellationPropagates()
    {
        FakeSdkAdapter adapter = new() { BlockInvocation = true };
        SdkInvocationRuntime runtime = new(adapter, TimeProvider.System);
        using CancellationTokenSource cancellation = new();
        try
        {
            await runtime.OpenAsync("connection-a").ConfigureAwait(true);
            Task<SdkInvocationResult> operation = runtime.InvokeAsync("connection-a",
                new SdkFunctionInvocation("reader.read", "corr-cancel", [], TimeSpan.FromSeconds(30)), cancellation.Token).AsTask();
            await adapter.InvocationStarted.Task.WaitAsync(TimeSpan.FromSeconds(1)).ConfigureAwait(true);
            cancellation.Cancel();

            await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await operation.ConfigureAwait(true)).ConfigureAwait(true);
            Assert.Equal("SDK_CANCELED", Assert.Single(runtime.History).ErrorCode);
        }
        finally
        {
            await runtime.DisposeAsync().ConfigureAwait(true);
        }
    }

    /// <summary>Configured SDK fault strategy returns a synthetic error without invoking the adapter.</summary>
    [Fact]
    public async Task SdkRuntimeAppliesFaultStrategyBeforeAdapterCall()
    {
        FakeSdkAdapter adapter = new();
        SdkInvocationRuntime runtime = new(adapter, TimeProvider.System, faultStrategies: [new FixedSdkFault(SdkInvocationFaultDecision.Fail("SYNTHETIC_ERROR"))]);
        try
        {
            await runtime.OpenAsync("connection-a").ConfigureAwait(true);
            SdkInvocationResult result = await runtime.InvokeAsync("connection-a",
                new SdkFunctionInvocation("reader.read", "corr-fault", [], TimeSpan.FromSeconds(1))).ConfigureAwait(true);

            Assert.Equal("SYNTHETIC_ERROR", result.ErrorCode);
            Assert.Null(adapter.LastInvocation);
            Assert.Equal("SYNTHETIC_ERROR", Assert.Single(runtime.History).ErrorCode);
        }
        finally
        {
            await runtime.DisposeAsync().ConfigureAwait(true);
        }
    }

    /// <summary>Declarative SDK fault profiles select rules by function ID and leave unmatched calls operational.</summary>
    [Fact]
    public async Task SdkRuntimeAppliesProfileSelectedFaultRules()
    {
        using JsonDocument profile = JsonDocument.Parse("""{"faults":[{"functionId":"reader.read","action":"fail","errorCode":"SIMULATED_DISCONNECT"},{"functionId":"reader.reset","action":"continue"}]}""");
        FakeSdkAdapter adapter = new();
        SdkInvocationRuntime runtime = new(adapter, TimeProvider.System, profile.RootElement);
        try
        {
            await runtime.OpenAsync("connection-a").ConfigureAwait(true);
            SdkInvocationResult matched = await runtime.InvokeAsync("connection-a",
                new SdkFunctionInvocation("reader.read", "corr-profile-fail", [], TimeSpan.FromSeconds(1))).ConfigureAwait(true);
            Assert.Equal("SIMULATED_DISCONNECT", matched.ErrorCode);
            Assert.Null(adapter.LastInvocation);

            SdkInvocationResult continued = await runtime.InvokeAsync("connection-a",
                new SdkFunctionInvocation("reader.reset", "corr-profile-continue", [], TimeSpan.FromSeconds(1))).ConfigureAwait(true);
            Assert.Null(continued.ErrorCode);
            Assert.Equal("reader.reset", adapter.LastInvocation!.FunctionId);

            SdkInvocationResult unmatched = await runtime.InvokeAsync("connection-a",
                new SdkFunctionInvocation("reader.status", "corr-profile-pass", [], TimeSpan.FromSeconds(1))).ConfigureAwait(true);
            Assert.Null(unmatched.ErrorCode);
            Assert.Equal("reader.status", adapter.LastInvocation!.FunctionId);
        }
        finally
        {
            await runtime.DisposeAsync().ConfigureAwait(true);
        }
    }

    /// <summary>Profile delay rules produce bounded time-provider-driven fault decisions.</summary>
    [Fact]
    public void SdkInvocationFaultProfileCreatesBoundedDelayRule()
    {
        using JsonDocument profile = JsonDocument.Parse("""{"faults":[{"functionId":"reader.read","action":"delay","delayMs":25}]}""");
        ISdkInvocationFaultStrategy strategy = Assert.Single(SdkInvocationFaultProfile.CreateStrategies(profile.RootElement));
        SdkInvocationFaultDecision decision = strategy.Evaluate(new SdkFunctionInvocation("reader.read", "corr-delay", [], TimeSpan.FromSeconds(1)));
        Assert.Equal(SdkInvocationFaultAction.Delay, decision.Action);
        Assert.Equal(TimeSpan.FromMilliseconds(25), decision.Delay);
        Assert.Equal(SdkInvocationFaultAction.Continue, strategy.Evaluate(new SdkFunctionInvocation("reader.other", "corr-other", [], TimeSpan.FromSeconds(1))).Action);
    }

    /// <summary>Runtime applies profile delay rules using the injected TimeProvider before invoking the adapter.</summary>
    [Fact]
    public async Task SdkRuntimeAppliesProfileDelayBeforeAdapterCall()
    {
        using JsonDocument profile = JsonDocument.Parse("""{"faults":[{"functionId":"reader.read","action":"delay","delayMs":25}]}""");
        ManualTimeProvider clock = new();
        FakeSdkAdapter adapter = new();
        SdkInvocationRuntime runtime = new(adapter, clock, profile.RootElement);
        try
        {
            await runtime.OpenAsync("connection-a").ConfigureAwait(true);
            Task<SdkInvocationResult> operation = runtime.InvokeAsync("connection-a",
                new SdkFunctionInvocation("reader.read", "corr-profile-delay", [], TimeSpan.FromSeconds(1))).AsTask();
            await Task.Delay(10).ConfigureAwait(true);
            Assert.Null(adapter.LastInvocation);
            clock.Advance(TimeSpan.FromMilliseconds(25));

            SdkInvocationResult result = await operation.WaitAsync(TimeSpan.FromSeconds(1)).ConfigureAwait(true);
            Assert.Null(result.ErrorCode);
            Assert.Equal("reader.read", adapter.LastInvocation!.FunctionId);
        }
        finally
        {
            await runtime.DisposeAsync().ConfigureAwait(true);
        }
    }

    /// <summary>Rejects malformed, ambiguous and out-of-bound declarative SDK fault rules.</summary>
    [Theory]
    [InlineData("{\"faults\":[{\"functionId\":\"read\",\"action\":\"delay\",\"delayMs\":0}]}")]
    [InlineData("{\"faults\":[{\"functionId\":\"read\",\"action\":\"unknown\"}]}")]
    [InlineData("{\"faults\":[{\"functionId\":\"read\",\"action\":\"continue\"},{\"functionId\":\"read\",\"action\":\"fail\",\"errorCode\":\"ERR\"}]}")]
    [InlineData("{\"faults\":[],\"faults\":[]}")]
    [InlineData("{\"faults\":[{\"functionId\":\"read\",\"functionId\":\"write\",\"action\":\"continue\"}]}")]
    public void SdkInvocationFaultProfileRejectsInvalidRules(string json)
    {
        using JsonDocument profile = JsonDocument.Parse(json);
        Assert.Throws<ArgumentException>(() => SdkInvocationFaultProfile.CreateStrategies(profile.RootElement));
    }

    private sealed class FakeSdkAdapter : ISdkInvocationAdapter
    {
        public SdkFunctionInvocation? LastInvocation { get; private set; }
        public List<string> ClosedHandles { get; } = [];
        public bool BlockInvocation { get; init; }
        public TaskCompletionSource InvocationStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public ValueTask<string> OpenAsync(string connectionId, CancellationToken cancellationToken)
            => ValueTask.FromResult($"logical:{connectionId}");

        public ValueTask<SdkInvocationResult> InvokeAsync(SdkFunctionInvocation invocation, CancellationToken cancellationToken)
        {
            LastInvocation = invocation;
            if (BlockInvocation)
            {
                return new ValueTask<SdkInvocationResult>(WaitForCancellationAsync(cancellationToken));
            }

            return ValueTask.FromResult(new SdkInvocationResult(SdkValue.FromSignedInteger(0), null, []));
        }

        private async Task<SdkInvocationResult> WaitForCancellationAsync(CancellationToken cancellationToken)
        {
            InvocationStarted.TrySetResult();
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken).ConfigureAwait(false);
            throw new InvalidOperationException("Cancellation wait unexpectedly completed.");
        }

        public ValueTask CloseAsync(string logicalHandle, CancellationToken cancellationToken)
        {
            ClosedHandles.Add(logicalHandle);
            return ValueTask.CompletedTask;
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class FixedSdkFault(SdkInvocationFaultDecision decision) : ISdkInvocationFaultStrategy
    {
        public SdkInvocationFaultDecision Evaluate(SdkFunctionInvocation invocation) => decision;
    }

    private sealed class ManualTimeProvider : TimeProvider
    {
        private readonly object _gate = new();
        private readonly List<ManualTimer> _timers = [];
        private DateTimeOffset _now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow()
        {
            lock (_gate) return _now;
        }

        public override long GetTimestamp()
        {
            lock (_gate) return _now.UtcTicks;
        }

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            ManualTimer timer = new(this, callback, state);
            Change(timer, dueTime, period);
            return timer;
        }

        public void Advance(TimeSpan amount)
        {
            List<ManualTimer> due;
            lock (_gate)
            {
                _now += amount;
                due = _timers.Where(timer => timer.IsDue(_now)).ToList();
                foreach (ManualTimer timer in due) timer.MarkFired();
            }

            foreach (ManualTimer timer in due) timer.Fire();
        }

        private void Change(ManualTimer timer, TimeSpan dueTime, TimeSpan period)
        {
            lock (_gate)
            {
                if (!_timers.Contains(timer)) _timers.Add(timer);
                timer.SetSchedule(dueTime == Timeout.InfiniteTimeSpan ? null : _now + dueTime, period);
            }
        }

        private void Remove(ManualTimer timer)
        {
            lock (_gate) _timers.Remove(timer);
        }

        private sealed class ManualTimer(ManualTimeProvider owner, TimerCallback callback, object? state) : ITimer
        {
            private DateTimeOffset? _due;
            private TimeSpan _period;
            private bool _disposed;
            public bool IsDue(DateTimeOffset now) => !_disposed && _due is { } due && due <= now;
            public void SetSchedule(DateTimeOffset? due, TimeSpan period) { _due = due; _period = period; }
            public void MarkFired() { _due = _period == Timeout.InfiniteTimeSpan ? null : owner._now + _period; }
            public void Fire() { if (!_disposed) callback(state); }
            public bool Change(TimeSpan dueTime, TimeSpan period) { if (_disposed) return false; owner.Change(this, dueTime, period); return true; }
            public void Dispose() { if (_disposed) return; _disposed = true; owner.Remove(this); }
            public ValueTask DisposeAsync() { Dispose(); return ValueTask.CompletedTask; }
        }
    }
}
