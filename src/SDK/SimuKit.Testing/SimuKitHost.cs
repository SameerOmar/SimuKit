// -----------------------------------------------------------------------
//  <copyright file="SimuKitHost.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Collections.Immutable;
using SimuKit.Abstractions.Diagnostics;
using SimuKit.Engine;

namespace SimuKit.Testing;

/// <summary>Ready test host that owns one isolated simulation session.</summary>
public sealed class SimuKitHost : IAsyncDisposable
{
    private readonly SimulationSession _session;
    private readonly IDisposable? _resolverOwner;
    private readonly long _historyStartSequence;
    private int _disposed;

    internal SimuKitHost(SimulationSession session, IDisposable? resolverOwner)
    {
        _session = session;
        _resolverOwner = resolverOwner;
        _historyStartSequence = session.GetTraceSnapshot().LatestSequence;
    }

    /// <summary>Creates a fluent host builder.</summary>
    public static SimuKitHostBuilder CreateBuilder()
    {
        return new();
    }

    /// <summary>Underlying engine session for advanced, framework-neutral integrations.</summary>
    public SimulationSession EngineSession => _session;

    /// <summary>Session identifier.</summary>
    public Guid Id => _session.Id;

    /// <summary>Enabled device handles in workspace order, including devices currently stopped.</summary>
    public ImmutableArray<SimuKitTestDevice> Devices => _session.Devices.Select(device => new SimuKitTestDevice(this, device, _historyStartSequence)).ToImmutableArray();

    /// <summary>Gets a ready device by its stable profile ID.</summary>
    public SimuKitTestDevice GetDevice(string deviceId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(deviceId);
        return new SimuKitTestDevice(this, _session.GetDevice(deviceId), _historyStartSequence);
    }

    /// <summary>Current bounded trace snapshot.</summary>
    public EngineTraceSnapshot GetTraceSnapshot()
    {
        return _session.GetTraceSnapshot();
    }

    /// <summary>Sanitized summary of retained trace and diagnostic codes.</summary>
    public SimulationRunReport GetReport()
    {
        return _session.GetReport();
    }

    /// <summary>Retained diagnostics in trace order.</summary>
    public ImmutableArray<Diagnostic> Diagnostics => _session.Diagnostics;

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        try
        {
            await _session.DisposeAsync().ConfigureAwait(false);
        }
        finally { _resolverOwner?.Dispose(); }
    }

    internal EngineTraceSnapshot GetHistorySince(long sequence)
    {
        EngineTraceSnapshot snapshot = _session.GetTraceSnapshot();
        if (snapshot.FirstAvailableSequence > sequence + 1)
        {
            throw new HistoryTruncatedException(sequence, snapshot.FirstAvailableSequence, snapshot.DroppedRecordCount);
        }

        return snapshot;
    }

    internal ValueTask<EngineTraceSnapshot> WaitForTraceChangeAsync(long sequence, CancellationToken cancellationToken)
    {
        return _session.WaitForTraceChangeAsync(sequence, cancellationToken);
    }
}
