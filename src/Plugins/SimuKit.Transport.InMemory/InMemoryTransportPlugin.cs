// -----------------------------------------------------------------------
//  <copyright file="InMemoryTransportPlugin.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Threading.Channels;
using SimuKit.Abstractions.Models;
using SimuKit.Abstractions.Plugins;

namespace SimuKit.Transport.InMemory;

/// <summary>Registers an explicitly selected, bounded, duplex in-memory transport.</summary>
public sealed class InMemoryTransportPlugin(InMemoryTransportHub hub) : ISimulatorPlugin
{
    private readonly InMemoryTransportHub _hub = hub ?? throw new ArgumentNullException(nameof(hub));
    /// <inheritdoc />
    public PluginDescriptor Descriptor { get; } = new("simukit.transport.inmemory", new Version(1, 0), new Version(2, 0));
    /// <inheritdoc />
    public void Register(IPluginRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);
        registry.Register<ITransportAdapter>("transport.memory", new Factory(_hub),
            new ExtensionDescriptor(typeof(ITransportAdapter), "transport.memory", "In-memory duplex transport", new Version(1, 0),
                new Uri("urn:simukit:settings:transport-memory:v1")));
    }

    private sealed class Factory(InMemoryTransportHub hub) : ITransportAdapterFactory
    {
        public ITransportAdapter Create(ExtensionContext context, System.Text.Json.JsonElement settings)
        {
            return new InMemoryTransportAdapter(hub, settings);
        }
    }
}

/// <summary>Owns active in-memory transport channels and connects external test clients.</summary>
public sealed class InMemoryTransportHub : IAsyncDisposable
{
    private readonly ConcurrentDictionary<string, InMemoryLink> _links = new(StringComparer.Ordinal);
    private int _disposed;

    /// <summary>Connects one client to the exact endpoint returned by a running simulation.</summary>
    public InMemoryTransportClient Connect(SimulationEndpoint endpoint)
    {
        ArgumentNullException.ThrowIfNull(endpoint);
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        if (!_links.TryGetValue(endpoint.Address, out InMemoryLink? link))
        {
            throw new InvalidOperationException("In-memory endpoint is no longer available.");
        }

        if (!link.TryClaimClient())
        {
            throw new InvalidOperationException("An in-memory endpoint accepts one client connection.");
        }

        return new InMemoryTransportClient(link);
    }

    internal InMemoryLink Register(int capacity, int maximumPayloadBytes)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        while (true)
        {
            string address = $"memory://{Guid.NewGuid():N}";
            InMemoryLink link = new InMemoryLink(address, capacity, maximumPayloadBytes, Remove);
            if (_links.TryAdd(address, link))
            {
                return link;
            }
        }
    }

    private void Remove(InMemoryLink link)
    {
        _links.TryRemove(new KeyValuePair<string, InMemoryLink>(link.Address, link));
        link.Complete();
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 0)
        {
            foreach (InMemoryLink link in _links.Values)
            {
                Remove(link);
            }

            _links.Clear();
        }

        return ValueTask.CompletedTask;
    }
}

/// <summary>Client side of one duplex simulation transport.</summary>
public sealed class InMemoryTransportClient : IAsyncDisposable
{
    private readonly InMemoryLink _link;
    private int _disposed;
    internal InMemoryTransportClient(InMemoryLink link)
    {
        _link = link;
    }

    /// <summary>Queues one owned byte chunk for the simulator; repeated calls model split stream input.</summary>
    public ValueTask SendAsync(ReadOnlyMemory<byte> payload, string? connectionId = "client", string? correlationId = null, CancellationToken cancellationToken = default)
    {
        return SendChunkAsync(payload, connectionId, correlationId, null, cancellationToken);
    }

    /// <summary>Queues one owned byte chunk with a deterministic source timestamp for timing-sensitive tests.</summary>
    public ValueTask SendAsync(ReadOnlyMemory<byte> payload, string? connectionId, string? correlationId, DateTimeOffset? timestamp, CancellationToken cancellationToken = default)
    {
        return SendChunkAsync(payload, connectionId, correlationId, timestamp, cancellationToken);
    }

    private ValueTask SendChunkAsync(ReadOnlyMemory<byte> payload, string? connectionId, string? correlationId, DateTimeOffset? timestamp, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        _link.ValidatePayload(payload.Length);
        return _link.ClientToSimulator.Writer.WriteAsync(new TransportEnvelope(_link.Address, payload.Span, connectionId, correlationId, timestamp), cancellationToken);
    }

    /// <summary>Receives simulator output until transport completion or cancellation.</summary>
    public async IAsyncEnumerable<TransportEnvelope> ReceiveAsync([EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        await foreach (TransportEnvelope? envelope in _link.SimulatorToClient.Reader.ReadAllAsync(cancellationToken).ConfigureAwait(false))
        {
            yield return envelope;
        }
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 0)
        {
            _link.ReleaseClient();
        }

        return ValueTask.CompletedTask;
    }
}

internal sealed class InMemoryTransportAdapter(InMemoryTransportHub hub, System.Text.Json.JsonElement settings) : ITransportAdapter
{
    private readonly int _capacity = ReadBound(settings, "queueCapacity", 64, 1, 8192);
    private readonly int _maximumPayloadBytes = ReadBound(settings, "maximumPayloadBytes", 1024 * 1024, 1, 64 * 1024 * 1024);
    private InMemoryLink? _link;
    private int _stopped;
    public TransportCapabilities Capabilities { get; } = new(System.Collections.Immutable.ImmutableHashSet.Create(StringComparer.Ordinal, "message-boundary", "stream-chunks", "parallel-sessions"));

    public ValueTask<SimulationEndpoint> StartAsync(TransportStartContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        cancellationToken.ThrowIfCancellationRequested();
        if (_link is not null)
        {
            throw new InvalidOperationException("In-memory transport can start once.");
        }

        _link = hub.Register(_capacity, _maximumPayloadBytes);
        return ValueTask.FromResult(new SimulationEndpoint("memory", _link.Address));
    }

    public async IAsyncEnumerable<TransportEnvelope> ReceiveAsync([EnumeratorCancellation] CancellationToken cancellationToken)
    {
        InMemoryLink link = _link ?? throw new InvalidOperationException("Transport must start before receiving.");
        await foreach (TransportEnvelope? envelope in link.ClientToSimulator.Reader.ReadAllAsync(cancellationToken).ConfigureAwait(false))
        {
            yield return envelope;
        }
    }

    public ValueTask SendAsync(TransportEnvelope envelope, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        cancellationToken.ThrowIfCancellationRequested();
        InMemoryLink link = _link ?? throw new InvalidOperationException("Transport must start before sending.");
        if (!StringComparer.Ordinal.Equals(envelope.EndpointId, link.Address))
        {
            throw new InvalidOperationException("Envelope endpoint does not belong to this in-memory transport.");
        }

        link.ValidatePayload(envelope.Payload.Length);
        return link.SimulatorToClient.Writer.WriteAsync(envelope, cancellationToken);
    }

    public ValueTask StopAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Stop();
        return ValueTask.CompletedTask;
    }
    public ValueTask DisposeAsync()
    {
        Stop();
        return ValueTask.CompletedTask;
    }
    private void Stop()
    {
        if (Interlocked.Exchange(ref _stopped, 1) == 0 && _link is { } link)
        {
            link.Remove();
        }
    }

    private static int ReadBound(System.Text.Json.JsonElement settings, string name, int fallback, int minimum, int maximum)
    {
        if (settings.ValueKind != System.Text.Json.JsonValueKind.Object || !settings.TryGetProperty(name, out JsonElement value))
        {
            return fallback;
        }

        if (value.ValueKind != System.Text.Json.JsonValueKind.Number || !value.TryGetInt32(out int result) || result < minimum || result > maximum)
        {
            throw new ArgumentException($"In-memory transport setting '{name}' must be an integer from {minimum} through {maximum}.", nameof(settings));
        }

        return result;
    }
}

internal sealed class InMemoryLink(string address, int capacity, int maximumPayloadBytes, Action<InMemoryLink> remove)
{
    public string Address { get; } = address;
    public Channel<TransportEnvelope> ClientToSimulator { get; } = CreateChannel(capacity);
    public Channel<TransportEnvelope> SimulatorToClient { get; } = CreateChannel(capacity);
    private int _clientClaimed;
    private int _completed;
    public bool TryClaimClient()
    {
        return Interlocked.CompareExchange(ref _clientClaimed, 1, 0) == 0;
    }

    public void ReleaseClient()
    {
        Interlocked.Exchange(ref _clientClaimed, 0);
    }

    public void ValidatePayload(int length)
    {
        if (length > maximumPayloadBytes)
        {
            throw new ArgumentOutOfRangeException(nameof(length), $"Payload exceeds the configured {maximumPayloadBytes} byte limit.");
        }
    }
    public void Complete()
    {
        if (Interlocked.Exchange(ref _completed, 1) == 0)
        {
            ClientToSimulator.Writer.TryComplete();
            SimulatorToClient.Writer.TryComplete();
        }
    }
    public void Remove()
    {
        remove(this);
    }

    private static Channel<TransportEnvelope> CreateChannel(int capacity)
    {
        return Channel.CreateBounded<TransportEnvelope>(new BoundedChannelOptions(capacity) { FullMode = BoundedChannelFullMode.Wait, SingleReader = true, SingleWriter = false, AllowSynchronousContinuations = false });
    }
}
