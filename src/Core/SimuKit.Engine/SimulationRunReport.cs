// -----------------------------------------------------------------------
//  <copyright file="SimulationRunReport.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Collections.Immutable;

namespace SimuKit.Engine;

/// <summary>Bounded, sanitized summary of a simulation session's retained trace.</summary>
public sealed record SimulationRunReport(
    Guid SessionId,
    ImmutableDictionary<string, int> TraceCounts,
    int DroppedTraceRecordCount,
    long FirstAvailableSequence,
    long LastSequence,
    ImmutableArray<string> DiagnosticCodes);
