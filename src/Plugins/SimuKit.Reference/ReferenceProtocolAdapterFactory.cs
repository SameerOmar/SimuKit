// -----------------------------------------------------------------------
//  <copyright file="ReferenceProtocolAdapterFactory.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Text.Json;
using SimuKit.Abstractions.Plugins;

namespace SimuKit.Reference;

internal sealed class ReferenceProtocolAdapterFactory(Func<IProtocolAdapter> create) : IProtocolAdapterFactory
{
    public IProtocolAdapter Create(ExtensionContext context, JsonElement settings) => create();
}
