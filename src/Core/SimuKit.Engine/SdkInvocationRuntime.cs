// -----------------------------------------------------------------------
//  <copyright file="SdkInvocationRuntime.cs" company="Excerya">
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Text.Json;
using SimuKit.Abstractions.Models;
using SimuKit.Abstractions.Plugins;

namespace SimuKit.Engine;

/// <summary>Metadata-only record for one SDK invocation attempt.</summary>
public sealed record SdkInvocationHistoryRecord(
    string ConnectionId,
    string FunctionId,
    string CorrelationId,
    DateTimeOffset StartedAt,
    DateTimeOffset CompletedAt,
    int ArgumentCount,
    string? ErrorCode);

/// <summary>Runs SDK calls against a scoped adapter with bounded history and logical connection handles.</summary>
public sealed class SdkInvocationRuntime : IAsyncDisposable
{
    private readonly ISdkInvocationAdapter _adapter;
    private readonly TimeProvider _timeProvider;
    private readonly int _historyCapacity;
    private readonly int _maximumConnections;
    private readonly ImmutableArray<ISdkInvocationFaultStrategy> _faultStrategies;
    private readonly object _connectionsGate = new();
    private readonly ConcurrentDictionary<string, ConnectionState> _connections = new(StringComparer.Ordinal);
    private readonly object _historyGate = new();
    private readonly Queue<SdkInvocationHistoryRecord> _history = [];
    private int _disposed;

    /// <summary>Creates a runtime with declarative, function-selected fault rules from a JSON SDK profile.</summary>
    public SdkInvocationRuntime(ISdkInvocationAdapter adapter, TimeProvider timeProvider, JsonElement profile, int historyCapacity = 1024, int maximumConnections = 1024)
        : this(adapter, timeProvider, historyCapacity, maximumConnections, SdkInvocationFaultProfile.CreateStrategies(profile))
    {
    }

    /// <summary>Creates a runtime scoped to one plugin/session lifetime.</summary>
    public SdkInvocationRuntime(ISdkInvocationAdapter adapter, TimeProvider timeProvider, int historyCapacity = 1024, int maximumConnections = 1024,
        IEnumerable<ISdkInvocationFaultStrategy>? faultStrategies = null)
    {
        ArgumentNullException.ThrowIfNull(adapter);
        ArgumentNullException.ThrowIfNull(timeProvider);
        if (historyCapacity is < 1 or > 1_000_000)
        {
            throw new ArgumentOutOfRangeException(nameof(historyCapacity));
        }

        if (maximumConnections is < 1 or > 65_536)
        {
            throw new ArgumentOutOfRangeException(nameof(maximumConnections));
        }

        _adapter = adapter;
        _timeProvider = timeProvider;
        _historyCapacity = historyCapacity;
        _maximumConnections = maximumConnections;
        _faultStrategies = faultStrategies?.ToImmutableArray() ?? [];
        if (_faultStrategies.Length > 16 || _faultStrategies.Any(strategy => strategy is null))
        {
            throw new ArgumentException("At most 16 non-null SDK invocation fault strategies may be configured.", nameof(faultStrategies));
        }
    }

    /// <summary>Snapshot of bounded, payload-free invocation history.</summary>
    public ImmutableArray<SdkInvocationHistoryRecord> History
    {
        get
        {
            lock (_historyGate)
            {
                return _history.ToImmutableArray();
            }
        }
    }

    /// <summary>Opens one connection and stores its opaque logical handle.</summary>
    public async ValueTask OpenAsync(string connectionId, CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionId);
        if (connectionId.Length > 256) throw new ArgumentOutOfRangeException(nameof(connectionId), "Connection identifiers are limited to 256 characters.");
        ConnectionState state;
        lock (_connectionsGate)
        {
            if (!_connections.TryGetValue(connectionId, out state!))
            {
                if (_connections.Count >= _maximumConnections)
                {
                    throw new InvalidOperationException($"The SDK runtime is at its {_maximumConnections} connection limit.");
                }

                state = new ConnectionState();
                _connections.TryAdd(connectionId, state);
            }
        }
        await state.Gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (state.LogicalHandle is not null)
            {
                throw new InvalidOperationException("The SDK connection is already open.");
            }

            string handle = await _adapter.OpenAsync(connectionId, cancellationToken).ConfigureAwait(false);
            if (string.IsNullOrWhiteSpace(handle))
            {
                throw new InvalidOperationException("SDK adapter returned an empty logical handle.");
            }

            state.LogicalHandle = handle;
        }
        finally
        {
            state.Gate.Release();
        }
    }

    /// <summary>Invokes a function with the connection handle and enforces its timeout.</summary>
    public async ValueTask<SdkInvocationResult> InvokeAsync(string connectionId, SdkFunctionInvocation invocation, CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionId);
        if (connectionId.Length > 256) throw new ArgumentOutOfRangeException(nameof(connectionId), "Connection identifiers are limited to 256 characters.");
        ArgumentNullException.ThrowIfNull(invocation);
        if (!_connections.TryGetValue(connectionId, out ConnectionState? state))
        {
            throw new InvalidOperationException("The SDK connection is not open.");
        }

        await state.Gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        DateTimeOffset started = _timeProvider.GetUtcNow();
        string? errorCode = null;
        try
        {
            if (state.LogicalHandle is null)
            {
                throw new InvalidOperationException("The SDK connection is not open.");
            }

            SdkFunctionInvocation scoped = new(invocation.FunctionId, invocation.CorrelationId, invocation.Arguments,
                invocation.Timeout, state.LogicalHandle);
            using CancellationTokenSource timeout = new(invocation.Timeout, _timeProvider);
            using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
            try
            {
                foreach (ISdkInvocationFaultStrategy strategy in _faultStrategies)
                {
                    SdkInvocationFaultDecision decision = strategy.Evaluate(scoped)
                        ?? throw new InvalidOperationException("SDK invocation fault strategy returned no decision.");
                    if (decision.Action == SdkInvocationFaultAction.Delay)
                    {
                        await Task.Delay(decision.Delay, _timeProvider, linked.Token).ConfigureAwait(false);
                    }
                    else if (decision.Action == SdkInvocationFaultAction.Fail)
                    {
                        errorCode = decision.ErrorCode;
                        return new SdkInvocationResult(null, errorCode, ImmutableArray<SdkArgument>.Empty);
                    }
                }

                SdkInvocationResult result = await _adapter.InvokeAsync(scoped, linked.Token).ConfigureAwait(false);
                errorCode = result.ErrorCode;
                return result;
            }
            catch (OperationCanceledException) when (timeout.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
            {
                errorCode = "SDK_TIMEOUT";
                return new SdkInvocationResult(null, errorCode, ImmutableArray<SdkArgument>.Empty);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                errorCode = "SDK_CANCELED";
                throw;
            }
            catch
            {
                errorCode = "SDK_INVOKE_FAILED";
                throw;
            }
        }
        finally
        {
            Record(new SdkInvocationHistoryRecord(connectionId, invocation.FunctionId, invocation.CorrelationId,
                started, _timeProvider.GetUtcNow(), invocation.Arguments.Length, errorCode));
            state.Gate.Release();
        }
    }

    /// <summary>Closes one connection and releases its logical handle.</summary>
    public async ValueTask CloseAsync(string connectionId, CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionId);
        if (connectionId.Length > 256) throw new ArgumentOutOfRangeException(nameof(connectionId), "Connection identifiers are limited to 256 characters.");
        if (!_connections.TryGetValue(connectionId, out ConnectionState? state))
        {
            return;
        }

        await state.Gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (state.LogicalHandle is { } handle)
            {
                await _adapter.CloseAsync(handle, cancellationToken).ConfigureAwait(false);
                state.LogicalHandle = null;
            }
        }
        finally
        {
            state.Gate.Release();
        }

    }

    /// <summary>Closes open SDK connections and disposes their adapter deterministically.</summary>
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        List<Exception> failures = [];
        foreach (string connectionId in _connections.Keys)
        {
            if (_connections.TryGetValue(connectionId, out ConnectionState? state))
            {
                await state.Gate.WaitAsync().ConfigureAwait(false);
                try
                {
                    if (state.LogicalHandle is { } handle)
                    {
                        try
                        {
                            await _adapter.CloseAsync(handle, CancellationToken.None).ConfigureAwait(false);
                        }
                        catch (Exception exception)
                        {
                            failures.Add(exception);
                        }

                        state.LogicalHandle = null;
                    }
                }
                finally
                {
                    state.Gate.Release();
                }
            }
        }

        try
        {
            await _adapter.DisposeAsync().ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            failures.Add(exception);
        }

        _connections.Clear();
        if (failures.Count > 0)
        {
            throw new AggregateException("One or more SDK connections or the adapter failed to close cleanly.", failures);
        }
    }

    private void Record(SdkInvocationHistoryRecord record)
    {
        lock (_historyGate)
        {
            if (_history.Count == _historyCapacity)
            {
                _history.Dequeue();
            }

            _history.Enqueue(record);
        }
    }

    private void ThrowIfDisposed()
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
    }

    private sealed class ConnectionState
    {
        public SemaphoreSlim Gate { get; } = new(1, 1);
        public string? LogicalHandle { get; set; }
    }
}
