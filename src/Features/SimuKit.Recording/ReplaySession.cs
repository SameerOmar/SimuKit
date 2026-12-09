// -----------------------------------------------------------------------
//  <copyright file="ReplaySession.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------
namespace SimuKit.Recording;

/// <summary>Replays captured request and response byte sequences.</summary>
public sealed class ReplaySession
{
    private readonly RecordingDocument _document;
    private readonly string _connectionId;
    private readonly TimeProvider _timeProvider;
    private readonly ReplayMatchMode _mode;
    private readonly List<(byte[] Request, byte[] Response, long Delay)> _exchanges;
    private readonly HashSet<int> _used = new();
    private int _cursor;

    /// <summary>Creates an isolated replay state for a connection.</summary>
    public ReplaySession(RecordingDocument document, string connectionId, ReplayMatchMode mode, TimeProvider? timeProvider = null)
    {
        _document = document;
        _connectionId = connectionId;
        _mode = mode;
        _timeProvider = timeProvider ?? TimeProvider.System;
        _exchanges = BuildExchanges();
    }

    /// <summary>Returns captured response bytes for a request.</summary>
    public async ValueTask<ReadOnlyMemory<byte>> ExchangeAsync(ReadOnlyMemory<byte> request, CancellationToken cancellationToken = default)
    {
        int match;
        if (_mode == ReplayMatchMode.ExactSequence)
        {
            match = _cursor;
            if (match >= _exchanges.Count || !_exchanges[match].Request.AsSpan().SequenceEqual(request.Span))
                throw new RecordingException("REPLAY_SEQUENCE_MISMATCH", "Request does not match the next captured exchange.");
        }
        else
        {
            int[] candidates = Enumerable.Range(0, _exchanges.Count).Where(i => !_used.Contains(i) && _exchanges[i].Request.AsSpan().SequenceEqual(request.Span)).ToArray();
            if (candidates.Length == 0) throw new RecordingException("REPLAY_MATCH_MISSING", "No captured request matches this request.");
            if (candidates.Length > 1) throw new RecordingException("REPLAY_MATCH_AMBIGUOUS", "More than one captured exchange matches this request.");
            match = candidates[0];
        }
        (byte[] Request, byte[] Response, long Delay) exchange = _exchanges[match];
        _used.Add(match);
        _cursor = Math.Max(_cursor, match + 1);
        if (exchange.Delay > 0) await Task.Delay(TimeSpan.FromTicks(exchange.Delay), _timeProvider, cancellationToken).ConfigureAwait(false);
        return exchange.Response;
    }

    private List<(byte[] Request, byte[] Response, long Delay)> BuildExchanges()
    {
        List<(byte[] Request, byte[] Response, long Delay)> result = new();
        List<byte> request = new();
        List<byte> response = new();
        long elapsedTicks = 0;
        long requestAt = 0;
        long responseAt = 0;
        foreach (RecordingRecord record in _document.Records.Where(record => record.ConnectionId == _connectionId))
        {
            if (record.Redacted || record.PayloadBase64 is null) throw new RecordingException("REPLAY_PAYLOAD_REDACTED", "Redacted captures cannot be replayed.");
            byte[] payload = Convert.FromBase64String(record.PayloadBase64);
            elapsedTicks += record.DeltaTicks;
            if (record.Direction == CaptureDirection.ClientToUpstream)
            {
                if (response.Count != 0 && request.Count != 0)
                {
                    result.Add((request.ToArray(), response.ToArray(), Math.Max(0, responseAt - requestAt)));
                    request.Clear();
                    response.Clear();
                }
                if (request.Count == 0) requestAt = elapsedTicks;
                request.AddRange(payload);
            }
            else if (request.Count != 0)
            {
                if (response.Count == 0) responseAt = elapsedTicks;
                response.AddRange(payload);
            }
        }
        if (request.Count != 0 && response.Count != 0) result.Add((request.ToArray(), response.ToArray(), Math.Max(0, responseAt - requestAt)));
        return result;
    }
}
