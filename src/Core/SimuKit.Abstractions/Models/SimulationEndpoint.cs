// -----------------------------------------------------------------------
//  <copyright file="SimulationEndpoint.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Collections.Immutable;

namespace SimuKit.Abstractions.Models;

/// <summary>A bound endpoint published by a transport adapter.</summary>
public sealed record SimulationEndpoint
{
    /// <summary>Creates an endpoint descriptor.</summary>
    public SimulationEndpoint(string kind, string address, ImmutableDictionary<string, string>? metadata = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(kind);
        ArgumentException.ThrowIfNullOrWhiteSpace(address);
        Kind = kind;
        Address = address;
        Metadata = metadata ?? ImmutableDictionary<string, string>.Empty;
    }

    /// <summary>Extensible endpoint kind, such as a serial port or HTTP base address.</summary>
    public string Kind
    {
        get;
    }

    /// <summary>Endpoint address meaningful to its adapter and consumer.</summary>
    public string Address
    {
        get;
    }

    /// <summary>Additional immutable endpoint metadata.</summary>
    public ImmutableDictionary<string, string> Metadata
    {
        get;
    }
}
