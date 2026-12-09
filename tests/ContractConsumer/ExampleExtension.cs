// -----------------------------------------------------------------------
//  <copyright file="ExampleExtension.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Collections.Immutable;
using System.Text;
using System.Text.Json;
using SimuKit.Abstractions.Plugins;

namespace SimuKit.ExternalContractConsumer;

/// <summary>A compile-time proof that an independent consumer can implement public contracts.</summary>
public sealed class ExampleExtension : ISimulatorPlugin
{
    /// <inheritdoc />
    public PluginDescriptor Descriptor
    {
        get;
    } = new(
        "example.echo", new Version(1, 0), new Version(1, 0));

    /// <inheritdoc />
    public void Register(IPluginRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);
        registry.Register<IProtocolAdapter>(
            Descriptor.Id,
            new EchoFactory(),
            new ExtensionDescriptor(
                typeof(IProtocolAdapter), Descriptor.Id, "Example Echo", new Version(1, 0)));
    }

    private sealed class EchoFactory : IProtocolAdapterFactory
    {
        public IProtocolAdapter Create(ExtensionContext context, JsonElement settings)
        {
            ArgumentNullException.ThrowIfNull(context);
            _ = settings.ValueKind;
            return new EchoAdapter();
        }
    }

    private sealed class EchoAdapter : IProtocolAdapter
    {
        public ProtocolDecodeResult Decode(SimuKit.Abstractions.Models.TransportEnvelope completeFrame, ProtocolContext context)
        {
            ArgumentNullException.ThrowIfNull(completeFrame);
            ArgumentNullException.ThrowIfNull(context);
            using JsonDocument payload = JsonDocument.Parse("{}");
            ProtocolMessage message = new ProtocolMessage(
                "example.echo",
                Encoding.UTF8.GetString(completeFrame.Payload.AsSpan()),
                completeFrame.Payload,
                payload.RootElement.Clone(),
                ImmutableDictionary<string, string>.Empty,
                completeFrame.CorrelationId);
            return new ProtocolDecodeResult(ProtocolDecodeStatus.Valid, message);
        }

        public SimuKit.Abstractions.Models.TransportEnvelope Encode(ProtocolMessage message, ProtocolContext context)
        {
            ArgumentNullException.ThrowIfNull(message);
            ArgumentNullException.ThrowIfNull(context);
            return new SimuKit.Abstractions.Models.TransportEnvelope("example", message.RawFrame.AsSpan(), message.CorrelationId);
        }
    }
}
