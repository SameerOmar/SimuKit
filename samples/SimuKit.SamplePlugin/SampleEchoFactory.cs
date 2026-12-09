// -----------------------------------------------------------------------
//  <copyright file="SampleEchoFactory.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Text.Json;
using SimuKit.Abstractions.Plugins;

namespace SimuKit.SamplePlugin;

/// <summary>Creates the sample protocol codec.</summary>
public sealed class SampleEchoFactory : IProtocolAdapterFactory
{
    /// <inheritdoc />
    public IProtocolAdapter Create(ExtensionContext context, JsonElement settings)
    {
        return new SampleEchoAdapter();
    }
}
