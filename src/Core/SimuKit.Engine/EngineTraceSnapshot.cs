// -----------------------------------------------------------------------
//  <copyright file="EngineTraceSnapshot.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Collections.Immutable;

namespace SimuKit.Engine;

/// <summary>A bounded immutable trace view with sequence and truncation metadata.</summary>
public sealed record EngineTraceSnapshot(
    ImmutableArray<EngineTraceRecord> Records,
    long DroppedRecordCount,
    long FirstAvailableSequence,
    long LatestSequence);
