// -----------------------------------------------------------------------
//  <copyright file="WorkspaceValidationResult.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Collections.Immutable;
using SimuKit.Abstractions.Diagnostics;

namespace SimuKit.Studio.Core;

/// <summary>Workspace validation result mapped to actionable file and JSON pointer locations.</summary>
public sealed record WorkspaceValidationResult(bool IsValid, ImmutableArray<Diagnostic> Diagnostics);
