// -----------------------------------------------------------------------
//  <copyright file="CommunicationSessionCoordinator.cs" company="Excerya">
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Collections.Concurrent;
using SimuKit.Abstractions.Models;

namespace SimuKit.Engine;

/// <summary>Result of waiting for a peer acknowledgment.</summary>
public enum CommunicationAcknowledgmentResult
{
    /// <summary>The peer acknowledged the exchange.</summary>
    Acknowledged,
    /// <summary>The peer rejected the exchange with a negative acknowledgment.</summary>
    NegativeAcknowledged,
    /// <summary>The configured number of sends elapsed without an acknowledgment.</summary>
    TimedOut,
    /// <summary>The connection session was reset while waiting.</summary>
    Reset
}

/// <summary>
/// Coordinates acknowledgment and response replay state per transport connection.
/// This coordinator is independent of Simulator state and must be owned by a session/runtime scope.
/// </summary>
public sealed class CommunicationSessionCoordinator
{
    private const int MaximumRequestBytes = 1024 * 1024;
    private readonly TimeProvider _timeProvider;
    private readonly int _maximumCachedResponses;
    private readonly int _maximumPendingExchanges;
    private readonly SemaphoreSlim _pendingSlots;
    private readonly ConcurrentDictionary<ExchangeKey, PendingExchange> _pending = new();
    private readonly object _cacheGate = new();
    private readonly Dictionary<ExchangeKey, TransportEnvelope> _cachedResponses = [];
    private readonly Queue<ExchangeKey> _cacheOrder = [];
    private long _exchangeSequence;

    /// <summary>Creates a coordinator with an injected clock and a bounded response cache.</summary>
    public CommunicationSessionCoordinator(TimeProvider timeProvider, int maximumCachedResponses = 256, int maximumPendingExchanges = 1024)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);
        if (maximumCachedResponses is < 0 or > 65_536)
        {
            throw new ArgumentOutOfRangeException(nameof(maximumCachedResponses));
        }

        if (maximumPendingExchanges is < 1 or > 65_536)
        {
            throw new ArgumentOutOfRangeException(nameof(maximumPendingExchanges));
        }

        _timeProvider = timeProvider;
        _maximumCachedResponses = maximumCachedResponses;
        _maximumPendingExchanges = maximumPendingExchanges;
        _pendingSlots = new SemaphoreSlim(maximumPendingExchanges, maximumPendingExchanges);
    }

    /// <summary>Sends a request and retries it until acknowledged, reset, canceled or timed out.</summary>
    /// <param name="connectionId">Stable transport connection identifier.</param>
    /// <param name="correlationId">Unique exchange identifier within the connection.</param>
    /// <param name="request">Owned immutable request bytes to resend.</param>
    /// <param name="transmit">Transport send operation, called without holding coordinator locks.</param>
    /// <param name="acknowledgmentTimeout">Timeout for each send attempt.</param>
    /// <param name="maximumRetries">Number of retransmissions after the initial send.</param>
    /// <param name="cancellationToken">Cancels this exchange.</param>
    public async ValueTask<CommunicationAcknowledgmentResult> SendUntilAcknowledgedAsync(
        string connectionId,
        string correlationId,
        ReadOnlyMemory<byte> request,
        Func<ReadOnlyMemory<byte>, CancellationToken, ValueTask> transmit,
        TimeSpan acknowledgmentTimeout,
        int maximumRetries,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionId);
        ArgumentException.ThrowIfNullOrWhiteSpace(correlationId);
        if (connectionId.Length > 256 || correlationId.Length > 256)
        {
            throw new ArgumentOutOfRangeException(nameof(connectionId), "Connection and correlation identifiers are limited to 256 characters.");
        }
        ArgumentNullException.ThrowIfNull(transmit);
        if (acknowledgmentTimeout <= TimeSpan.Zero || acknowledgmentTimeout > TimeSpan.FromMinutes(10))
        {
            throw new ArgumentOutOfRangeException(nameof(acknowledgmentTimeout));
        }

        if (maximumRetries is < 0 or > 100)
        {
            throw new ArgumentOutOfRangeException(nameof(maximumRetries));
        }

        if (request.Length > MaximumRequestBytes)
        {
            throw new ArgumentOutOfRangeException(nameof(request), "Communication request exceeds the 1 MiB bound.");
        }

        byte[] ownedRequest = request.ToArray();
        ExchangeKey key = new(connectionId, correlationId);
        PendingExchange pending = new(Interlocked.Increment(ref _exchangeSequence));
        if (!_pendingSlots.Wait(0))
        {
            throw new InvalidOperationException($"The coordinator is at its {_maximumPendingExchanges} pending exchange limit.");
        }

        if (!_pending.TryAdd(key, pending))
        {
            _pendingSlots.Release();
            throw new InvalidOperationException("An exchange with this connection and correlation ID is already pending.");
        }

        try
        {
            for (int attempt = 0; attempt <= maximumRetries; attempt++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (pending.Completion.Task.IsCompleted)
                {
                    return await pending.Completion.Task.ConfigureAwait(false);
                }

                await transmit(ownedRequest, cancellationToken).ConfigureAwait(false);
                Task timeout = Task.Delay(acknowledgmentTimeout, _timeProvider, cancellationToken);
                Task completed = await Task.WhenAny(pending.Completion.Task, timeout).ConfigureAwait(false);
                if (completed == pending.Completion.Task)
                {
                    return await pending.Completion.Task.ConfigureAwait(false);
                }

                cancellationToken.ThrowIfCancellationRequested();
            }

            return CommunicationAcknowledgmentResult.TimedOut;
        }
        finally
        {
            _pending.TryRemove(new KeyValuePair<ExchangeKey, PendingExchange>(key, pending));
            _pendingSlots.Release();
        }
    }

    /// <summary>Completes a pending exchange for the specified connection and correlation ID.</summary>
    public bool Acknowledge(string connectionId, string correlationId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionId);
        ArgumentException.ThrowIfNullOrWhiteSpace(correlationId);
        return _pending.TryGetValue(new ExchangeKey(connectionId, correlationId), out PendingExchange? pending)
            && pending.Completion.TrySetResult(CommunicationAcknowledgmentResult.Acknowledged);
    }

    /// <summary>Completes a pending exchange with a negative acknowledgment.</summary>
    public bool Reject(string connectionId, string correlationId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionId);
        ArgumentException.ThrowIfNullOrWhiteSpace(correlationId);
        return _pending.TryGetValue(new ExchangeKey(connectionId, correlationId), out PendingExchange? pending)
            && pending.Completion.TrySetResult(CommunicationAcknowledgmentResult.NegativeAcknowledged);
    }

    /// <summary>Completes the oldest pending exchange on a connection; use when the wire ACK has no correlation ID.</summary>
    public bool AcknowledgeNext(string connectionId) => CompleteNext(connectionId, CommunicationAcknowledgmentResult.Acknowledged);

    /// <summary>Rejects the oldest pending exchange on a connection; use when the wire NAK has no correlation ID.</summary>
    public bool RejectNext(string connectionId) => CompleteNext(connectionId, CommunicationAcknowledgmentResult.NegativeAcknowledged);

    private bool CompleteNext(string connectionId, CommunicationAcknowledgmentResult result)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionId);
        KeyValuePair<ExchangeKey, PendingExchange> oldest = _pending
            .Where(pair => StringComparer.Ordinal.Equals(pair.Key.ConnectionId, connectionId))
            .OrderBy(pair => pair.Value.Sequence)
            .FirstOrDefault();
        return oldest.Value is not null && oldest.Value.Completion.TrySetResult(result);
    }

    /// <summary>Resets all connection sessions and completes pending exchanges as reset.</summary>
    public void ResetAll()
    {
        foreach (PendingExchange pending in _pending.Values)
        {
            pending.Completion.TrySetResult(CommunicationAcknowledgmentResult.Reset);
        }

        lock (_cacheGate)
        {
            _cachedResponses.Clear();
            _cacheOrder.Clear();
        }
    }

    /// <summary>Resets pending exchanges and cached responses for one connection.</summary>
    public void ResetConnection(string connectionId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionId);
        foreach ((ExchangeKey key, PendingExchange pending) in _pending)
        {
            if (StringComparer.Ordinal.Equals(key.ConnectionId, connectionId))
            {
                pending.Completion.TrySetResult(CommunicationAcknowledgmentResult.Reset);
            }
        }

        lock (_cacheGate)
        {
            foreach (ExchangeKey key in _cachedResponses.Keys.Where(key => StringComparer.Ordinal.Equals(key.ConnectionId, connectionId)).ToArray())
            {
                _cachedResponses.Remove(key);
            }

            if (_cacheOrder.Count > 0)
            {
                ExchangeKey[] retained = _cacheOrder.Where(key => !StringComparer.Ordinal.Equals(key.ConnectionId, connectionId)).ToArray();
                _cacheOrder.Clear();
                foreach (ExchangeKey key in retained)
                {
                    _cacheOrder.Enqueue(key);
                }
            }
        }
    }

    /// <summary>Caches a response for duplicate-request replay, evicting the oldest cache entry at capacity.</summary>
    public void CacheResponse(string connectionId, string correlationId, TransportEnvelope response)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionId);
        ArgumentException.ThrowIfNullOrWhiteSpace(correlationId);
        ArgumentNullException.ThrowIfNull(response);
        if (_maximumCachedResponses == 0)
        {
            return;
        }

        ExchangeKey key = new(connectionId, correlationId);
        lock (_cacheGate)
        {
            if (_cachedResponses.ContainsKey(key))
            {
                _cachedResponses[key] = response;
                return;
            }

            while (_cachedResponses.Count >= _maximumCachedResponses)
            {
                _cachedResponses.Remove(_cacheOrder.Dequeue());
            }

            _cachedResponses.Add(key, response);
            _cacheOrder.Enqueue(key);
        }
    }

    /// <summary>Replays a cached response for a duplicate request without holding cache locks during I/O.</summary>
    public async ValueTask<bool> TryReplayCachedResponseAsync(
        string connectionId,
        string correlationId,
        Func<TransportEnvelope, CancellationToken, ValueTask> transmit,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionId);
        ArgumentException.ThrowIfNullOrWhiteSpace(correlationId);
        ArgumentNullException.ThrowIfNull(transmit);
        TransportEnvelope? response;
        lock (_cacheGate)
        {
            _cachedResponses.TryGetValue(new ExchangeKey(connectionId, correlationId), out response);
        }

        if (response is null)
        {
            return false;
        }

        await transmit(response, cancellationToken).ConfigureAwait(false);
        return true;
    }

    private readonly record struct ExchangeKey(string ConnectionId, string CorrelationId);

    private sealed class PendingExchange(long sequence)
    {
        public long Sequence { get; } = sequence;
        public TaskCompletionSource<CommunicationAcknowledgmentResult> Completion { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }
}
