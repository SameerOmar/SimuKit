// -----------------------------------------------------------------------
//  <copyright file="DiagnosticStreamGapException.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

namespace SimuKit.Server.Client;

/// <summary>Indicates that bounded server trace retention discarded events since the client's cursor.</summary>
public sealed class DiagnosticStreamGapException(long firstAvailableSequence, long latestSequence)
    : IOException($"Diagnostic history was truncated; sequence {firstAvailableSequence} is the earliest retained event.")
{
    /// <summary>Earliest retained trace sequence.</summary>
    public long FirstAvailableSequence { get; } = firstAvailableSequence;
    /// <summary>Most recent trace sequence when the server detected the gap.</summary>
    public long LatestSequence { get; } = latestSequence;
}
