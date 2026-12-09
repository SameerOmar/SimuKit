// -----------------------------------------------------------------------
//  <copyright file="NetworkTransportAdapterFactory.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Text.Json;
using SimuKit.Abstractions.Diagnostics;
using SimuKit.Abstractions.Plugins;

namespace SimuKit.Transport.Network;

internal sealed class NetworkTransportAdapterFactory(Func<JsonElement, TimeProvider, Action<Diagnostic>, ITransportAdapter> create) : ITransportAdapterFactory
{
    public ITransportAdapter Create(ExtensionContext context, JsonElement settings)
    {
        return create(settings, context.TimeProvider, context.ReportDiagnostic);
    }
}
