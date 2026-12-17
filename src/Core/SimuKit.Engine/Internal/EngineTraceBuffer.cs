// -----------------------------------------------------------------------
//  <copyright file="EngineTraceBuffer.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Collections.Immutable;
using SimuKit.Abstractions.Diagnostics;

namespace SimuKit.Engine.Internal;

internal sealed class EngineTraceBuffer(int capacity, Guid sessionId, TimeProvider timeProvider)
{
    private readonly object _gate = new();
    private readonly Queue<EngineTraceRecord> _entries = new(capacity);
    private long _sequence;
    private long _droppedCount;
    private TaskCompletionSource<long> _changed = NewSignal();

    public ImmutableArray<EngineTraceRecord> Snapshot
    {
        get
        {
            lock (_gate)
            {
                return _entries.ToImmutableArray();
            }
        }
    }

    public ImmutableArray<Diagnostic> Diagnostics
    {
        get
        {
            lock (_gate)
            {
                return _entries.Where(entry => entry.Diagnostic is not null).Select(entry => entry.Diagnostic!).ToImmutableArray();
            }
        }
    }

    public EngineTraceSnapshot GetSnapshot()
    {
        lock (_gate)
        {
            ImmutableArray<EngineTraceRecord> entries = _entries.ToImmutableArray();
            return new EngineTraceSnapshot(entries, _droppedCount,
                entries.IsDefaultOrEmpty ? _sequence + 1 : entries[0].Sequence,
                _sequence);
        }
    }

    public void Clear()
    {
        lock (_gate)
        {
            _entries.Clear();
            _droppedCount = 0;
        }
    }

    public Task<long> WaitForChangeAsync(long afterSequence, CancellationToken cancellationToken)
    {
        Task<long> signal;
        lock (_gate)
        {
            if (_sequence > afterSequence)
            {
                return Task.FromResult(_sequence);
            }

            signal = _changed.Task;
        }

        return signal.WaitAsync(cancellationToken);
    }

    public void Record(string kind, string? simulatorId = null, string? correlationId = null, int? payloadLength = null, long? revision = null, Diagnostic? diagnostic = null)
    {
        TaskCompletionSource<long> changed;
        long sequence;
        lock (_gate)
        {
            if (_entries.Count == capacity)
            {
                _entries.Dequeue();
                _droppedCount++;
            }

            sequence = ++_sequence;
            _entries.Enqueue(new EngineTraceRecord(sequence, timeProvider.GetUtcNow(), sessionId, simulatorId, kind, correlationId, payloadLength, revision, diagnostic));
            changed = _changed;
            _changed = NewSignal();
        }

        changed.TrySetResult(sequence);
    }

    private static TaskCompletionSource<long> NewSignal()
    {
        return new(TaskCreationOptions.RunContinuationsAsynchronously);
    }
}
