// -----------------------------------------------------------------------
//  <copyright file="StudioSessionSnapshot.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Collections.Immutable;

namespace SimuKit.Studio.Core;

/// <summary>Sanitized immutable runtime state for Studio simulator cards and traffic panels.</summary>
public sealed record StudioSessionSnapshot(Guid SessionId, string Lifecycle, ImmutableArray<StudioSimulatorSnapshot> Simulators,
    ImmutableArray<StudioTraceSnapshot> Trace, int DroppedTraceRecords);
