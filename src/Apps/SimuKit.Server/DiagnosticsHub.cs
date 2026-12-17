// -----------------------------------------------------------------------
//  <copyright file="DiagnosticsHub.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using Microsoft.AspNetCore.SignalR;
using SimuKit.Engine;
using SimuKit.Server.Contracts;

namespace SimuKit.Server;

internal sealed class DiagnosticsHub(SimulationSessionRegistry sessions) : Hub
{
    public async Task Subscribe(string sessionId, long after)
    {
        if (!Guid.TryParse(sessionId, out Guid id) || after < 0)
            throw new HubException("DIAGNOSTIC_SUBSCRIPTION_INVALID");

        string ownerId = ServerIdentity.GetOwnerId(Context.GetHttpContext() ?? throw new HubException("AUTH_REQUIRED"));
        ManagedSimulationSession session = sessions.GetOwned(ownerId, id);
        using DiagnosticStreamLease? lease = sessions.TryAcquireDiagnosticStream(ownerId);
        if (lease is null) throw new HubException("DIAGNOSTIC_STREAM_QUOTA_EXCEEDED");

        using CancellationTokenSource lifetime = CancellationTokenSource.CreateLinkedTokenSource(Context.ConnectionAborted, session.LifetimeToken);
        CancellationToken cancellationToken = lifetime.Token;
        long cursor = after;
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                EngineTraceSnapshot snapshot = session.Host.GetTraceSnapshot();
                if (cursor < snapshot.FirstAvailableSequence - 1)
                {
                    DiagnosticGapResponse gap = new(snapshot.FirstAvailableSequence, snapshot.LatestSequence);
                    await Clients.Caller.SendAsync("Gap", gap, cancellationToken).ConfigureAwait(false);
                    cursor = snapshot.FirstAvailableSequence - 1;
                }

                foreach (EngineTraceRecord record in snapshot.Records.Where(record => record.Sequence > cursor))
                {
                    cursor = record.Sequence;
                    TrafficRecordResponse trace = new(record.Sequence, record.Timestamp, record.SimulatorId, record.Kind, record.CorrelationId,
                        record.PayloadLength, record.SnapshotRevision, record.Diagnostic?.Code);
                    string target = record.Diagnostic is null ? "Trace" : "Diagnostic";
                    await Clients.Caller.SendAsync(target, trace, cancellationToken).ConfigureAwait(false);
                }

                if (cursor < snapshot.LatestSequence) cursor = snapshot.LatestSequence;
                await session.Host.EngineSession.WaitForTraceChangeAsync(cursor, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (session.LifetimeToken.IsCancellationRequested)
        {
            await Clients.Caller.SendAsync("SessionEnded", new { sessionId = id }, Context.ConnectionAborted).ConfigureAwait(false);
        }
    }
}
