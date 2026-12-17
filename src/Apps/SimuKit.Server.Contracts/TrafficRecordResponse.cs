// -----------------------------------------------------------------------
//  <copyright file="TrafficRecordResponse.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

namespace SimuKit.Server.Contracts;

/// <summary>Metadata-only engine trace event.</summary>
public sealed record TrafficRecordResponse(long Sequence, DateTimeOffset Timestamp, string? SimulatorId, string Kind, string? CorrelationId, int? PayloadLength, long? Revision, string? DiagnosticCode);
