// -----------------------------------------------------------------------
//  <copyright file="OutboundScheduler.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using SimuKit.Abstractions.Models;
using SimuKit.Abstractions.Plugins;

namespace SimuKit.Engine.Internal;

internal sealed class OutboundScheduler : IAsyncDisposable
{
    private readonly object _gate = new();
    private readonly PriorityQueue<ScheduledSend, (long Due, long Sequence)> _queue = new();
    private readonly SemaphoreSlim _changed = new(0);
    private readonly CancellationTokenSource _lifetime = new();
    private readonly ITransportAdapter _transport;
    private readonly SimulationEngineOptions _options;
    private readonly Func<long> _currentGeneration;
    private readonly Action<string, string?, int?> _report;
    private readonly Action<string, string?, int?> _record;
    private readonly TaskCompletionSource _started = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private Task? _worker;
    private long _sequence;
    private int _queued;
    private int _disposed;

    public OutboundScheduler(
        ITransportAdapter transport,
        SimulationEngineOptions options,
        Func<long> currentGeneration,
        Action<string, string?, int?> report,
        Action<string, string?, int?> record)
    {
        _transport = transport;
        _options = options;
        _currentGeneration = currentGeneration;
        _report = report;
        _record = record;
    }

    public async ValueTask StartAsync(CancellationToken cancellationToken)
    {
        _worker = Task.Run(RunAsync);
        await _started.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
    }

    public ValueTask EnqueueAsync(TransportEnvelope envelope, TimeSpan delay, long generation, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (delay < TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(delay));
        }

        if (Volatile.Read(ref _disposed) != 0)
        {
            throw new SimulationEngineException("OUTBOX_STOPPED", "Simulator outbound queue is stopping.");
        }

        lock (_gate)
        {
            if (Volatile.Read(ref _disposed) != 0)
            {
                throw new SimulationEngineException("OUTBOX_STOPPED", "Simulator outbound queue is stopping.");
            }

            if (_queued >= _options.OutboxCapacity)
            {
                _report("QUEUE_LIMIT", envelope.CorrelationId, envelope.Payload.Length);
                throw new SimulationEngineException("QUEUE_LIMIT", "Simulator outbound queue is full.");
            }

            try
            {
                long timestampDelta = checked((long)Math.Ceiling(delay.TotalSeconds * _options.TimeProvider.TimestampFrequency));
                long due = checked(_options.TimeProvider.GetTimestamp() + timestampDelta);
                _queue.Enqueue(new ScheduledSend(envelope, generation), (due, ++_sequence));
                _queued++;
                _changed.Release();
            }
            catch (OverflowException exception)
            {
                throw new ArgumentOutOfRangeException(nameof(delay), delay, $"Scheduled send exceeds the supported clock range: {exception.GetType().Name}.");
            }
        }

        _record("SendScheduled", envelope.CorrelationId, envelope.Payload.Length);
        return ValueTask.CompletedTask;
    }

    public void NotifyGenerationChanged()
    {
        if (Volatile.Read(ref _disposed) == 0)
        {
            _changed.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        _lifetime.Cancel();
        _changed.Release();
        if (_worker is not null)
        {
            try
            {
                await _worker.ConfigureAwait(false);
            }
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
            if (!TryPeek(out ScheduledSend next, out long due))
            {
                await _changed.WaitAsync(cancellationToken).ConfigureAwait(false);
                continue;
            }

            if (next.Generation != _currentGeneration())
            {
                if (TryDequeueDueOrStale(out next))
                {
                    _record("SendSuppressedAfterReset", next.Envelope.CorrelationId, next.Envelope.Payload.Length);
                }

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
                try
                {
                    await completed.ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (waitCancellation.IsCancellationRequested) { }

                continue;
            }

            if (!TryDequeueDue(out next))
            {
                continue;
            }

            if (next.Generation != _currentGeneration())
            {
                _record("SendSuppressedAfterReset", next.Envelope.CorrelationId, next.Envelope.Payload.Length);
                continue;
            }

            try
            {
                await _transport.SendAsync(next.Envelope, cancellationToken).ConfigureAwait(false);
                _record("SendCompleted", next.Envelope.CorrelationId, next.Envelope.Payload.Length);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception)
            {
                _report("SEND_FAILED", next.Envelope.CorrelationId, next.Envelope.Payload.Length);
            }
        }
    }

    private bool TryPeek(out ScheduledSend send, out long due)
    {
        lock (_gate)
        {
            if (_queue.TryPeek(out send, out (long Due, long Sequence) priority))
            {
                due = priority.Due;
                return true;
            }
        }

        send = default;
        due = 0;
        return false;
    }

    private bool TryDequeueDue(out ScheduledSend send)
    {
        lock (_gate)
        {
            if (_queue.TryPeek(out _, out (long Due, long Sequence) priority) && priority.Due <= _options.TimeProvider.GetTimestamp())
            {
                send = _queue.Dequeue();
                _queued--;
                return true;
            }
        }

        send = default;
        return false;
    }

    private bool TryDequeueDueOrStale(out ScheduledSend send)
    {
        lock (_gate)
        {
            if (_queue.TryPeek(out ScheduledSend next, out _) && next.Generation != _currentGeneration())
            {
                send = _queue.Dequeue();
                _queued--;
                return true;
            }

            send = default!;
            return false;
        }
    }

    private readonly record struct ScheduledSend(TransportEnvelope Envelope, long Generation);
}
