// -----------------------------------------------------------------------
//  <copyright file="SimulationEngineOptions.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

namespace SimuKit.Engine;

/// <summary>Resource bounds and deterministic clock used by one simulation session.</summary>
public sealed class SimulationEngineOptions
{
    /// <summary>Creates session bounds. Every value is validated before any adapter is created.</summary>
    public SimulationEngineOptions(
        int mailboxCapacity = 128,
        int outboxCapacity = 128,
        int maximumFrameBytes = 1024 * 1024,
        int traceCapacity = 2048,
        TimeProvider? timeProvider = null,
        int maximumSimulators = 256,
        int maximumStreamConnections = 256,
        int maximumBufferedBytes = 16 * 1024 * 1024,
        int scheduledEventCapacity = 128,
        int maximumScheduledEventDepth = 16)
    {
        if (mailboxCapacity is < 1 or > 65536)
        {
            throw new ArgumentOutOfRangeException(nameof(mailboxCapacity));
        }

        if (outboxCapacity is < 1 or > 65536)
        {
            throw new ArgumentOutOfRangeException(nameof(outboxCapacity));
        }

        if (maximumFrameBytes is < 1 or > 64 * 1024 * 1024)
        {
            throw new ArgumentOutOfRangeException(nameof(maximumFrameBytes));
        }

        if (traceCapacity is < 1 or > 1_000_000)
        {
            throw new ArgumentOutOfRangeException(nameof(traceCapacity));
        }

        if (maximumSimulators is < 1 or > 65536)
        {
            throw new ArgumentOutOfRangeException(nameof(maximumSimulators));
        }

        if (maximumStreamConnections is < 1 or > 65536)
        {
            throw new ArgumentOutOfRangeException(nameof(maximumStreamConnections));
        }

        if (maximumBufferedBytes < maximumFrameBytes || maximumBufferedBytes > 1024 * 1024 * 1024)
        {
            throw new ArgumentOutOfRangeException(nameof(maximumBufferedBytes), "Aggregate stream buffer must hold at least one maximum-sized frame and be no larger than 1 GiB.");
        }

        if (scheduledEventCapacity is < 1 or > 65536) throw new ArgumentOutOfRangeException(nameof(scheduledEventCapacity));
        if (maximumScheduledEventDepth is < 1 or > 1024) throw new ArgumentOutOfRangeException(nameof(maximumScheduledEventDepth));

        MailboxCapacity = mailboxCapacity;
        OutboxCapacity = outboxCapacity;
        MaximumFrameBytes = maximumFrameBytes;
        TraceCapacity = traceCapacity;
        TimeProvider = timeProvider ?? TimeProvider.System;
        MaximumSimulators = maximumSimulators;
        MaximumStreamConnections = maximumStreamConnections;
        MaximumBufferedBytes = maximumBufferedBytes;
        ScheduledEventCapacity = scheduledEventCapacity;
        MaximumScheduledEventDepth = maximumScheduledEventDepth;
    }

    /// <summary>Maximum queued commands per simulator.</summary>
    public int MailboxCapacity
    {
        get;
    }

    /// <summary>Maximum queued sends per simulator, excluding the one currently in I/O.</summary>
    public int OutboxCapacity
    {
        get;
    }

    /// <summary>Maximum buffered or completed frame size.</summary>
    public int MaximumFrameBytes
    {
        get;
    }

    /// <summary>Maximum trace and diagnostic records retained by the session.</summary>
    public int TraceCapacity
    {
        get;
    }

    /// <summary>Clock for timestamps and delayed outbound work.</summary>
    public TimeProvider TimeProvider
    {
        get;
    }

    /// <summary>Maximum enabled simulator count accepted for a session.</summary>
    public int MaximumSimulators
    {
        get;
    }

    /// <summary>Maximum stream connection buffers owned by one simulator receive loop.</summary>
    public int MaximumStreamConnections
    {
        get;
    }

    /// <summary>Maximum aggregate incomplete stream data retained by one simulator.</summary>
    public int MaximumBufferedBytes
    {
        get;
    }

    /// <summary>Maximum delayed behavior events retained per simulator.</summary>
    public int ScheduledEventCapacity { get; }

    /// <summary>Maximum consecutive scheduled event re-dispatch depth.</summary>
    public int MaximumScheduledEventDepth { get; }
}
