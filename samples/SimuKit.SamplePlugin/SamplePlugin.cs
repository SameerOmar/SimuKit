// -----------------------------------------------------------------------
//  <copyright file="SamplePlugin.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using SimuKit.Abstractions.Plugins;

namespace SimuKit.SamplePlugin;

/// <summary>Example independently authored plugin that registers a length-prefixed echo protocol.</summary>
public sealed class SamplePlugin : ISimulatorPlugin
{
    /// <inheritdoc />
    public PluginDescriptor Descriptor { get; } = new("example.simukit.length-prefixed-echo", new Version(1, 0), new Version(1, 0));

    /// <inheritdoc />
    public void Register(IPluginRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);
        ExtensionDescriptor descriptor = new(typeof(IProtocolAdapter), "protocol.example.length-prefixed-echo", "Example length-prefixed echo", new Version(1, 0));
        registry.Register<IProtocolAdapter>(descriptor.Id, new SampleEchoFactory(), descriptor);
    }
}
