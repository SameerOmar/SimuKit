// -----------------------------------------------------------------------
//  <copyright file="ScenarioLoadResult.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Collections.Immutable;
using SimuKit.Abstractions.Diagnostics;

namespace SimuKit.Scenarios;

/// <summary>Outcome of schema and structural scenario loading.</summary>
public sealed record ScenarioLoadResult(ScenarioDefinition? Definition, ImmutableArray<Diagnostic> Diagnostics)
{
    /// <summary>True when a complete validated definition is available.</summary>
    public bool IsValid => Definition is not null && Diagnostics.All(diagnostic => diagnostic.Severity != DiagnosticSeverity.Error);
}
