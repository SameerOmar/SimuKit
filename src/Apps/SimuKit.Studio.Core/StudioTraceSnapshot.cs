// -----------------------------------------------------------------------
//  <copyright file="StudioTraceSnapshot.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

namespace SimuKit.Studio.Core;

/// <summary>Payload-free traffic observation.</summary>
public sealed record StudioTraceSnapshot(long Sequence, DateTimeOffset Timestamp, string? DeviceId, string Kind, string? CorrelationId,
    int PayloadLength, string? DiagnosticCode);
