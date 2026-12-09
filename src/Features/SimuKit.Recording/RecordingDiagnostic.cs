// -----------------------------------------------------------------------
//  <copyright file="RecordingDiagnostic.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

namespace SimuKit.Recording;

/// <summary>Safe import, proxy, or replay diagnostic without captured payload data.</summary>
public sealed record RecordingDiagnostic(string Code, string Message, int? LineNumber = null);
