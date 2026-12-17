// -----------------------------------------------------------------------
//  <copyright file="SerialTransportTests.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Text.Json;
using System.Threading.Channels;
using SimuKit.Abstractions.Models;
using SimuKit.Abstractions.Plugins;
using Xunit;

namespace SimuKit.Transport.Serial.Tests;

/// <summary>Contract tests for serial transport behavior using an injected fake port.</summary>
public sealed class SerialTransportTests
{
    /// <summary>Preserves arbitrary binary reads and serializes outbound bytes in physical mode.</summary>
    [Fact]
    public async Task PhysicalPortCopiesBinaryReadsAndSerializesWrites()
    {
        FakePortFactory factory = new FakePortFactory();
        await using SerialTransportAdapter adapter = Create("""{"portMode":"physical","portName":"COM-fake","maximumWriteBytes":16}""", factory);
        SimulationEndpoint endpoint = await adapter.StartAsync(new("Simulator", CancellationToken.None), CancellationToken.None);
        Assert.Equal("COM-fake", endpoint.Address);
        Assert.Equal("physical", endpoint.Metadata["portMode"]);
        IAsyncEnumerator<TransportEnvelope> reading = adapter.ReceiveAsync(CancellationToken.None).GetAsyncEnumerator();
        byte[] input = new byte[] { 0, 1, 127, 128, 255 };
        factory.Port!.Reads.Writer.TryWrite(input);
        Assert.True(await reading.MoveNextAsync().ConfigureAwait(true));
        Assert.Equal(input, reading.Current.Payload);
        input[0] = 99;
        Assert.Equal(0, reading.Current.Payload[0]);

        TransportEnvelope outgoing = new TransportEnvelope(endpoint.Address, new byte[] { 255, 0, 65 });
        await adapter.SendAsync(outgoing, CancellationToken.None);
        Assert.Equal(new byte[] { 255, 0, 65 }, Assert.Single(factory.Port.Writes));
        await reading.DisposeAsync();
        await adapter.StopAsync(CancellationToken.None);
        Assert.True(factory.Port.Closed);
    }

    /// <summary>Uses the simulator-side leased port while publishing the client-side port and deterministic ownership order.</summary>
    [Fact]
    public async Task VirtualPortPublishesClientSideAndDisposesPortBeforeLease()
    {
        FakePortFactory factory = new FakePortFactory();
        FakeResolver resolver = new FakeResolver();
        SerialTransportAdapter adapter = Create("""{"portMode":"virtual","virtualPort":{"plugin":"provider.fake","requiredCapabilities":{"parallelSessions":true},"settings":{"clientPort":"CLIENT","simulatorPort":"SIM","deleteOnDispose":true}}}""", factory, resolver);
        SimulationEndpoint endpoint = await adapter.StartAsync(new("Simulator", CancellationToken.None), CancellationToken.None);
        Assert.Equal("CLIENT", endpoint.Address);
        Assert.Equal("SIM", factory.Port!.PortName);
        Assert.Equal("provider.fake", endpoint.Metadata["providerId"]);
        Assert.Equal("SIM", resolver.LastOptions!.SimulatorPort);
        await adapter.DisposeAsync();
        Assert.True(factory.Port.Closed);
        Assert.True(resolver.Lease!.Disposed);
        Assert.True(factory.Port.DisposeOrder < resolver.Lease.DisposeOrder);
    }

    /// <summary>Maps zero timeout settings to the operating system serial API's infinite timeout.</summary>
    [Fact]
    public async Task SystemPortAcceptsZeroAsNoTimeoutWithoutOpeningTheSimulator()
    {
        using JsonDocument document = JsonDocument.Parse("""{"portMode":"physical","portName":"COM-no-open"}""");
        SerialPortConfiguration configuration = SerialPortConfiguration.Parse(document.RootElement);
        await using ISerialPortConnection port = new SerialPortConnectionFactory().Create("COM-no-open", configuration);
        Assert.False(port.IsOpen);
    }

    /// <summary>Honors receive cancellation and closes the OS port during stop.</summary>
    [Fact]
    public async Task ReceiveCancellationIsObservedAndStopClosesPort()
    {
        FakePortFactory factory = new FakePortFactory();
        await using SerialTransportAdapter adapter = Create("""{"portMode":"physical","portName":"COM-fake"}""", factory);
        await adapter.StartAsync(new("Simulator", CancellationToken.None), CancellationToken.None);
        using CancellationTokenSource cancellation = new CancellationTokenSource();
        IAsyncEnumerator<TransportEnvelope> enumeration = adapter.ReceiveAsync(cancellation.Token).GetAsyncEnumerator();
        Task<bool> pending = enumeration.MoveNextAsync().AsTask();
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending);
        await adapter.StopAsync(CancellationToken.None);
        Assert.True(factory.Port!.Closed);
        await enumeration.DisposeAsync();
    }

    /// <summary>Auto resolution follows workspace preference order and passes only the selected provider's settings.</summary>
    [Fact]
    public async Task AutomaticResolutionUsesPreferencesAndProviderSpecificSettings()
    {
        FakePortFactory factory = new FakePortFactory();
        FakeResolver resolver = new FakeResolver("provider.offline", "provider.available");
        SerialTransportAdapter adapter = Create("""{"portMode":"virtual","virtualPort":{"plugin":"auto","preferredProviders":["provider.offline","provider.available"],"requiredCapabilities":{"parallelSessions":true},"settings":{"clientPort":"CLIENT","simulatorPort":"SIM","deleteOnDispose":true},"providerSettings":{"provider.available":{"marker":"provider-only"}}}}""", factory, resolver);
        SimulationEndpoint endpoint = await adapter.StartAsync(new("Simulator", CancellationToken.None), CancellationToken.None);
        Assert.Equal("CLIENT", endpoint.Address);
        Assert.Equal(new[] { "provider.offline", "provider.available" }, resolver.CreationOrder);
        Assert.Equal("provider-only", resolver.LastProviderSettings!.Value.GetProperty("marker").GetString());
        Assert.Equal("SIM", resolver.LastOptions!.SimulatorPort);
        await adapter.DisposeAsync();
    }

    /// <summary>Rejects invalid port settings before a port resource is created.</summary>
    [Theory]
    [InlineData("""{"portMode":"physical"}""")]
    [InlineData("""{"portMode":"physical","portName":"COM1","dataBits":9}""")]
    [InlineData("""{"portMode":"physical","portName":"COM1","stopBits":"None"}""")]
    public void InvalidSerialSettingsAreRejectedBeforePortCreation(string json)
    {
        using JsonDocument document = JsonDocument.Parse(json);
        Assert.ThrowsAny<ArgumentException>(() => SerialPortConfiguration.Parse(document.RootElement));
    }

    private static SerialTransportAdapter Create(string json, FakePortFactory factory, FakeResolver? resolver = null)
    {
        using JsonDocument document = JsonDocument.Parse(json);
        return new SerialTransportAdapter(SerialPortConfiguration.Parse(document.RootElement), resolver ?? new FakeResolver(), factory, TimeProvider.System, _ => { });
    }

    private sealed class FakePortFactory : ISerialPortConnectionFactory
    {
        public FakePort? Port
        {
            get; private set;
        }
        public ISerialPortConnection Create(string portName, SerialPortConfiguration configuration)
        {
            return Port = new FakePort(portName);
        }
    }

    private sealed class FakePort(string portName) : ISerialPortConnection
    {
        public static int Order;
        public string PortName { get; } = portName;
        public bool IsOpen
        {
            get; private set;
        }
        public bool Closed
        {
            get; private set;
        }
        public int DisposeOrder
        {
            get; private set;
        }
        public Channel<byte[]> Reads { get; } = Channel.CreateUnbounded<byte[]>();
        public ConcurrentQueue<byte[]> Writes { get; } = new();
        public ValueTask OpenAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            IsOpen = true;
            return ValueTask.CompletedTask;
        }
        public async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken)
        {
            byte[] bytes = await Reads.Reader.ReadAsync(cancellationToken).ConfigureAwait(false);
            bytes.CopyTo(buffer);
            return bytes.Length;
        }
        public ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Writes.Enqueue(buffer.ToArray());
            return ValueTask.CompletedTask;
        }
        public ValueTask CloseAsync()
        {
            Closed = true;
            IsOpen = false;
            return ValueTask.CompletedTask;
        }
        public ValueTask DisposeAsync()
        {
            DisposeOrder = Interlocked.Increment(ref Order);
            return ValueTask.CompletedTask;
        }
    }

    private sealed class FakeResolver(params string[] providerIds) : IExtensionResolver
    {
        private readonly string[] _providerIds = providerIds.Length == 0 ? ["provider.fake"] : providerIds;
        public List<string> CreationOrder { get; } = [];
        public FakeLease? Lease
        {
            get; private set;
        }
        public VirtualSerialPortOptions? LastOptions
        {
            get; private set;
        }
        public JsonElement? LastProviderSettings
        {
            get; private set;
        }
        public TContract Create<TContract>(string id, JsonElement settings, ExtensionContext context) where TContract : class
        {
            if (typeof(TContract) != typeof(IVirtualSerialPortProvider) || !_providerIds.Contains(id, StringComparer.Ordinal))
            {
                throw new InvalidOperationException("Unknown extension.");
            }

            CreationOrder.Add(id);
            LastProviderSettings = settings.Clone();
            return (TContract)(object)new FakeProvider(this, id);
        }
        public IReadOnlyList<ExtensionDescriptor> Describe<TContract>() where TContract : class
        {
            return typeof(TContract) == typeof(IVirtualSerialPortProvider)
                ? _providerIds.Select(id => new ExtensionDescriptor(typeof(IVirtualSerialPortProvider), id, "Fake", new Version(1, 0),
                    capabilities: ImmutableDictionary<string, string>.Empty.Add("parallelSessions", "true"))).ToArray()
                : Array.Empty<ExtensionDescriptor>();
        }

        private sealed class FakeProvider(FakeResolver parent, string id) : IVirtualSerialPortProvider
        {
            public string Id => id;
            public VirtualPortCapabilities Capabilities { get; } = new(ImmutableHashSet.Create(StringComparer.Ordinal, "parallelSessions"));
            public ValueTask<ProviderAvailability> CheckAvailabilityAsync(CancellationToken cancellationToken)
            {
                return ValueTask.FromResult(new ProviderAvailability(id != "provider.offline", "unavailable"));
            }

            public ValueTask<IVirtualSerialPortLease> AcquireAsync(VirtualSerialPortOptions options, CancellationToken cancellationToken)
            {
                parent.LastOptions = options;
                return ValueTask.FromResult<IVirtualSerialPortLease>(parent.Lease = new FakeLease(id));
            }
        }
    }

    private sealed class FakeLease(string providerId = "provider.fake") : IVirtualSerialPortLease
    {
        public string Id => "lease";
        public string ProviderId => providerId;
        public string ClientPort => "CLIENT";
        public string SimulatorPort => "SIM";
        public bool IsOwned => true;
        public bool Disposed
        {
            get; private set;
        }
        public int DisposeOrder
        {
            get; private set;
        }
        public ValueTask DisposeAsync()
        {
            Disposed = true;
            DisposeOrder = Interlocked.Increment(ref FakePort.Order);
            return ValueTask.CompletedTask;
        }
    }
}
