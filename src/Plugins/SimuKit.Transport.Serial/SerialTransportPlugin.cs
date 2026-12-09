// -----------------------------------------------------------------------
//  <copyright file="SerialTransportPlugin.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Collections.Immutable;
using System.Text.Json;
using SimuKit.Abstractions.Plugins;

namespace SimuKit.Transport.Serial;

/// <summary>Registers the physical/virtual System.IO.Ports serial transport.</summary>
public sealed class SerialTransportPlugin : ISimulatorPlugin
{
    /// <inheritdoc />
    public PluginDescriptor Descriptor { get; } = new("simukit.transport.serial", new Version(1, 0), new Version(1, 0));

    /// <inheritdoc />
    public void Register(IPluginRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);
        registry.Register<ITransportAdapter>("transport.serial", new Factory(), new ExtensionDescriptor(
            typeof(ITransportAdapter), "transport.serial", "Serial transport", new Version(1, 0),
            new Uri("urn:simukit:settings:transport-serial:v1"),
            ImmutableDictionary<string, string>.Empty.Add("physical", "true").Add("virtual", "true")));
    }

    private sealed class Factory : ITransportAdapterFactory
    {
        public ITransportAdapter Create(ExtensionContext context, JsonElement settings)
        {
            ArgumentNullException.ThrowIfNull(context);
            return new SerialTransportAdapter(
                SerialPortConfiguration.Parse(settings), context.Resolver,
                new SerialPortConnectionFactory(), context.TimeProvider, context.ReportDiagnostic);
        }
    }
}
