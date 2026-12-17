// -----------------------------------------------------------------------
//  <copyright file="ProfilePreflightTests.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using System.Text.Json;
using SimuKit.Abstractions.Models;
using SimuKit.Abstractions.Plugins;
using SimuKit.Engine;
using Xunit;

namespace SimuKit.Behavior.Generic.IntegrationTests;

/// <summary>Verifies generic profile validation is wired into Engine startup.</summary>
public sealed class ProfilePreflightTests
{
    /// <summary>Rejects an invalid behavior profile before the transport binds.</summary>
    [Fact]
    public async Task InvalidBehaviorProfileFailsBeforeTransportStart()
    {
        Resolver resolver = new Resolver();
        using JsonDocument settings = JsonDocument.Parse("{}");
        SimulatorDefinition Simulator = new SimulatorDefinition("unit", "Unit", new PluginSelection("transport.fake", settings.RootElement),
            new PluginSelection("protocol.fake", settings.RootElement), new PluginSelection("behavior.generic", settings.RootElement));
        SimulationDefinition definition = new SimulationDefinition("1.0", "preflight", ImmutableArray.Create(Simulator));
        using JsonDocument profile = JsonDocument.Parse("""{"behavior":{"initialState":"Missing","states":["Ready"],"variables":{}},"rules":[],"events":[]}""");
        SimulationBuilder builder = new SimulationBuilder(definition, resolver).WithSimulatorProfile("unit", profile.RootElement);

        SimulationEngineException exception = await Assert.ThrowsAsync<SimulationEngineException>(() => builder.StartAsync().AsTask());
        Assert.Equal("CFG_BEHAVIOR_INVALID", exception.Code);
        Assert.Contains(exception.Diagnostics, diagnostic => diagnostic.Code == "BEHAVIOR_STATE_INVALID");
        Assert.False(resolver.Transport.Started);
    }

    private sealed class Resolver : IExtensionResolver
    {
        public FakeTransport Transport { get; } = new();
        public TContract Create<TContract>(string id, JsonElement settings, ExtensionContext context) where TContract : class
        {
            object adapter = typeof(TContract) == typeof(ITransportAdapter) ? Transport
                : typeof(TContract) == typeof(IProtocolAdapter) ? new FakeProtocol()
                : typeof(TContract) == typeof(ISimulatorBehaviorAdapter) ? new GenericBehaviorAdapter(context.TimeProvider, context.ReportDiagnostic)
                : throw new InvalidOperationException($"Unsupported contract {typeof(TContract)}");
            return (TContract)adapter;
        }
        public IReadOnlyList<ExtensionDescriptor> Describe<TContract>() where TContract : class
        {
            return [];
        }
    }

    private sealed class FakeTransport : ITransportAdapter
    {
        public bool Started
        {
            get; private set;
        }
        public TransportCapabilities Capabilities => TransportCapabilities.None;
        public ValueTask<SimulationEndpoint> StartAsync(TransportStartContext context, CancellationToken cancellationToken)
        {
            Started = true;
            return ValueTask.FromResult(new SimulationEndpoint("fake", "fake://unit"));
        }
        public async IAsyncEnumerable<TransportEnvelope> ReceiveAsync([EnumeratorCancellation] CancellationToken cancellationToken)
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken).ConfigureAwait(false);
            yield break;
        }
        public ValueTask SendAsync(TransportEnvelope envelope, CancellationToken cancellationToken)
        {
            return ValueTask.CompletedTask;
        }

        public ValueTask StopAsync(CancellationToken cancellationToken)
        {
            return ValueTask.CompletedTask;
        }

        public ValueTask DisposeAsync()
        {
            return ValueTask.CompletedTask;
        }
    }

    private sealed class FakeProtocol : IProtocolAdapter
    {
        public ProtocolDecodeResult Decode(TransportEnvelope completeFrame, ProtocolContext context)
        {
            return new(ProtocolDecodeStatus.Invalid, null);
        }

        public TransportEnvelope Encode(ProtocolMessage message, ProtocolContext context)
        {
            return new("fake", message.RawFrame.AsSpan());
        }
    }
}
