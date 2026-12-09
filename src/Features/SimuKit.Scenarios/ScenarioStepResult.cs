// -----------------------------------------------------------------------
//  <copyright file="ScenarioStepResult.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

namespace SimuKit.Scenarios;

/// <summary>Sanitized result metadata for one executed scenario step.</summary>
public sealed record ScenarioStepResult(int Sequence, string Path, string StepId, string ActionId, ScenarioStepStatus Status, DateTimeOffset StartedAt, DateTimeOffset CompletedAt, string? FailureCode);
