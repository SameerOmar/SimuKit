// -----------------------------------------------------------------------
//  <copyright file="ScheduledEventScheduler.cs" company="Excerya">
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using SimuKit.Abstractions.Plugins;

namespace SimuKit.Engine.Internal;

/// <summary>Bounds delayed behavior events and dispatches them back through the simulator actor.</summary>
internal sealed class ScheduledEventScheduler : IAsyncDisposable
{
    private readonly object _gate = new();
    private readonly PriorityQueue<ScheduledEvent, (long Due, long Sequence)> _queue = new();
    private readonly SemaphoreSlim _changed = new(0);
    private readonly CancellationTokenSource _lifetime = new();
    private readonly SimulationEngineOptions _options;
    private readonly Func<long> _currentGeneration;
    private readonly Func<SimulatorEvent, int, CancellationToken, ValueTask> _dispatch;
    private readonly Action<string, string?> _report;
    private readonly Action<string, string?> _record;
    private readonly TaskCompletionSource _started = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private Task? _worker;
    private long _sequence;
    private int _queued;
    private int _disposed;

    public ScheduledEventScheduler(
        SimulationEngineOptions options,
        Func<long> currentGeneration,
        Func<SimulatorEvent, int, CancellationToken, ValueTask> dispatch,
        Action<string, string?> report,
        Action<string, string?> record)
    {
        _options = options;
        _currentGeneration = currentGeneration;
        _dispatch = dispatch;
        _report = report;
        _record = record;
    }

    public async ValueTask StartAsync(CancellationToken cancellationToken)
    {
        _worker = Task.Run(RunAsync);
        await _started.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
    }

    public ValueTask EnqueueAsync(ScheduledSimulatorEvent scheduled, long generation, CancellationToken cancellationToken, int depth)
    {
        ArgumentNullException.ThrowIfNull(scheduled);
        cancellationToken.ThrowIfCancellationRequested();
        if (Volatile.Read(ref _disposed) != 0) throw new SimulationEngineException("SCHEDULED_EVENT_STOPPED", "Simulator scheduled-event queue is stopping.");

        lock (_gate)
        {
            if (Volatile.Read(ref _disposed) != 0) throw new SimulationEngineException("SCHEDULED_EVENT_STOPPED", "Simulator scheduled-event queue is stopping.");
            if (_queued >= _options.ScheduledEventCapacity)
            {
                _report("SCHEDULED_EVENT_QUEUE_LIMIT", scheduled.Event.Name);
                throw new SimulationEngineException("SCHEDULED_EVENT_QUEUE_LIMIT", "Simulator scheduled-event queue is full.");
            }

            long timestampDelta = checked((long)Math.Ceiling(scheduled.Delay.TotalSeconds * _options.TimeProvider.TimestampFrequency));
            long due = checked(_options.TimeProvider.GetTimestamp() + timestampDelta);
            _queue.Enqueue(new ScheduledEvent(scheduled.Event, generation, depth), (due, ++_sequence));
            _queued++;
            _changed.Release();
        }

        _record("BehaviorEventScheduled", scheduled.Event.Name);
        return ValueTask.CompletedTask;
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        _lifetime.Cancel();
        _changed.Release();
        if (_worker is not null)
        {
            try { await _worker.ConfigureAwait(false); }
            catch (OperationCanceledException) { }
        }

        lock (_gate)
        {
            _queue.Clear();
            _queued = 0;
        }

        _lifetime.Dispose();
        _changed.Dispose();
    }

    private async Task RunAsync()
    {
        CancellationToken cancellationToken = _lifetime.Token;
        _started.TrySetResult();
        while (!cancellationToken.IsCancellationRequested)
        {
            if (!TryPeek(out ScheduledEvent next, out long due))
            {
                await _changed.WaitAsync(cancellationToken).ConfigureAwait(false);
                continue;
            }

            long remaining = due - _options.TimeProvider.GetTimestamp();
            if (remaining > 0)
            {
                TimeSpan wait = TimeSpan.FromSeconds((double)remaining / _options.TimeProvider.TimestampFrequency);
                using CancellationTokenSource waitCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                Task signalTask = _changed.WaitAsync(waitCancellation.Token);
                Task delayTask = Task.Delay(wait, _options.TimeProvider, waitCancellation.Token);
                Task completed = await Task.WhenAny(signalTask, delayTask).ConfigureAwait(false);
                waitCancellation.Cancel();
                try { await completed.ConfigureAwait(false); }
                catch (OperationCanceledException) when (waitCancellation.IsCancellationRequested) { }
                continue;
            }

            if (!TryDequeueDue(out next)) continue;
            if (next.Generation != _currentGeneration())
            {
                _record("BehaviorEventSuppressedAfterReset", next.Event.Name);
                continue;
            }

            try
            {
                await _dispatch(next.Event, next.Depth, cancellationToken).ConfigureAwait(false);
                _record("BehaviorEventDispatched", next.Event.Name);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { return; }
            catch (Exception) { _report("SCHEDULED_EVENT_DISPATCH_FAILED", next.Event.Name); }
        }
    }

    private bool TryPeek(out ScheduledEvent scheduled, out long due)
    {
        lock (_gate)
        {
            if (_queue.TryPeek(out scheduled, out (long Due, long Sequence) priority))
            {
                due = priority.Due;
                return true;
            }
        }

        scheduled = default;
        due = 0;
        return false;
    }

    private bool TryDequeueDue(out ScheduledEvent scheduled)
    {
        lock (_gate)
        {
            if (_queue.TryPeek(out _, out (long Due, long Sequence) priority) && priority.Due <= _options.TimeProvider.GetTimestamp())
            {
                scheduled = _queue.Dequeue();
                _queued--;
                return true;
            }
        }

        scheduled = default;
        return false;
    }

    private readonly record struct ScheduledEvent(SimulatorEvent Event, long Generation, int Depth);
}
