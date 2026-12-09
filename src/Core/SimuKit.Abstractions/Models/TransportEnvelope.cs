// -----------------------------------------------------------------------
//  <copyright file="TransportEnvelope.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Collections.Immutable;

namespace SimuKit.Abstractions.Models;

/// <summary>An owned transport payload with endpoint and correlation metadata.</summary>
public sealed record TransportEnvelope
{
    /// <summary>Creates an envelope and copies payload bytes across the ownership boundary.</summary>
    public TransportEnvelope(
        string endpointId,
        ReadOnlySpan<byte> payload,
        string? connectionId = null,
        string? correlationId = null,
        DateTimeOffset? timestamp = null,
        ImmutableDictionary<string, string>? metadata = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(endpointId);
        EndpointId = endpointId;
        Payload = ImmutableArray.Create(payload.ToArray());
        ConnectionId = connectionId;
        CorrelationId = correlationId;
        Timestamp = timestamp;
        Metadata = metadata ?? ImmutableDictionary<string, string>.Empty;
    }

    /// <summary>Transport endpoint identifier.</summary>
    public string EndpointId
    {
        get;
    }

    /// <summary>Immutable payload owned by this envelope.</summary>
    public ImmutableArray<byte> Payload
    {
        get;
    }

    /// <summary>Optional transport connection identifier.</summary>
    public string? ConnectionId
    {
        get;
    }

    /// <summary>Optional request/response correlation identifier.</summary>
    public string? CorrelationId
    {
        get;
    }

    /// <summary>Optional source timestamp.</summary>
    public DateTimeOffset? Timestamp
    {
        get;
    }

    /// <summary>Opaque transport metadata.</summary>
    public ImmutableDictionary<string, string> Metadata
    {
        get;
    }
}
