// -----------------------------------------------------------------------
//  <copyright file="FixturePlugin.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Text.Json;
using SimuKit.Abstractions.Plugins;
using SimuKit.PluginDependency;

namespace SimuKit.HostLoadPlugin;

/// <summary>Separately built plugin used by PluginHost integration tests.</summary>
public sealed class FixturePlugin : ISimulatorPlugin
{
    /// <inheritdoc />
    public PluginDescriptor Descriptor { get; } = new("fixture.echo", new Version(1, 0), new Version(1, 0), new Version(1, 0));

    /// <inheritdoc />
    public void Register(IPluginRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);
        if (DependencyMarker.GetValue() != "dependency-loaded")
        {
            throw new InvalidOperationException("Plugin dependency did not load.");
        }

        registry.Register<IProtocolAdapter>(
            Descriptor.Id,
            new FixtureFactory(),
            new ExtensionDescriptor(typeof(IProtocolAdapter), Descriptor.Id, "Fixture Echo", new Version(1, 0)));
    }

    private sealed class FixtureFactory : IProtocolAdapterFactory
    {
        public IProtocolAdapter Create(ExtensionContext context, JsonElement settings)
        {
            ArgumentNullException.ThrowIfNull(context);
            _ = settings.ValueKind;
            return new FixtureProtocolAdapter();
        }
    }

    private sealed class FixtureProtocolAdapter : IProtocolAdapter
    {
        public ProtocolDecodeResult Decode(SimuKit.Abstractions.Models.TransportEnvelope completeFrame, ProtocolContext context)
        {
            ArgumentNullException.ThrowIfNull(completeFrame);
            ArgumentNullException.ThrowIfNull(context);
            return new ProtocolDecodeResult(ProtocolDecodeStatus.Invalid, null, "FIXTURE_INVALID");
        }

        public SimuKit.Abstractions.Models.TransportEnvelope Encode(ProtocolMessage message, ProtocolContext context)
        {
            ArgumentNullException.ThrowIfNull(message);
            ArgumentNullException.ThrowIfNull(context);
            return new SimuKit.Abstractions.Models.TransportEnvelope("fixture", message.RawFrame.AsSpan(), message.CorrelationId);
        }
    }
}
