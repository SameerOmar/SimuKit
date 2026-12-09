// -----------------------------------------------------------------------
//  <copyright file="RecordingRecord.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

namespace SimuKit.Recording;

/// <summary>One bounded, ordered byte observation in a capture.</summary>
public sealed record RecordingRecord(string RecordType, long Sequence, long DeltaTicks, string ConnectionId, CaptureDirection Direction, int PayloadLength, string? PayloadBase64, bool Redacted, string? CorrelationId = null);
