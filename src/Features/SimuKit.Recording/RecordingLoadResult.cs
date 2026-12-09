// -----------------------------------------------------------------------
//  <copyright file="RecordingLoadResult.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Collections.Immutable;

namespace SimuKit.Recording;

/// <summary>Result of validating an untrusted recording document.</summary>
public sealed record RecordingLoadResult(RecordingDocument? Document, ImmutableArray<RecordingDiagnostic> Diagnostics)
{
    /// <summary>True when a complete, integrity-checked replayable document was produced.</summary>
    public bool IsValid => Document is not null && Diagnostics.IsEmpty;
}
