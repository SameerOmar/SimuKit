// -----------------------------------------------------------------------
//  <copyright file="StudioSessionSnapshot.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Collections.Immutable;

namespace SimuKit.Studio.Core;

/// <summary>Sanitized immutable runtime state for Studio device cards and traffic panels.</summary>
public sealed record StudioSessionSnapshot(Guid SessionId, string Lifecycle, ImmutableArray<StudioDeviceSnapshot> Devices,
    ImmutableArray<StudioTraceSnapshot> Trace, int DroppedTraceRecords);
