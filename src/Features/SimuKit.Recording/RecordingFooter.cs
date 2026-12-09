// -----------------------------------------------------------------------
//  <copyright file="RecordingFooter.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

namespace SimuKit.Recording;

/// <summary>Completeness, bounds, and integrity information at the end of a capture.</summary>
public sealed record RecordingFooter(string RecordType, long RecordCount, long DataBytes, string Sha256, bool Complete, string? FailureCode = null);
