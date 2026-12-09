// -----------------------------------------------------------------------
//  <copyright file="DiagnosticGapResponse.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

namespace SimuKit.Server.Contracts;

/// <summary>Cursor range lost after bounded trace retention overwrote older diagnostics.</summary>
public sealed record DiagnosticGapResponse(long FirstAvailableSequence, long LatestSequence);
