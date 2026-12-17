// -----------------------------------------------------------------------
//  <copyright file="EngineTraceRecord.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using SimuKit.Abstractions.Diagnostics;

namespace SimuKit.Engine;

/// <summary>Bounded metadata-only trace entry; payload content and configuration values are never retained.</summary>
public sealed record EngineTraceRecord(
    long Sequence,
    DateTimeOffset Timestamp,
    Guid SessionId,
    string? SimulatorId,
    string Kind,
    string? CorrelationId = null,
    int? PayloadLength = null,
    long? SnapshotRevision = null,
    Diagnostic? Diagnostic = null);
