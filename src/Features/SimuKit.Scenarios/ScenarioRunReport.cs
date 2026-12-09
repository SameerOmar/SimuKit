// -----------------------------------------------------------------------
//  <copyright file="ScenarioRunReport.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Collections.Immutable;
using System.Text.Json;

namespace SimuKit.Scenarios;

/// <summary>Bounded, payload-free report for one scenario execution.</summary>
public sealed record ScenarioRunReport(string ScenarioId, ScenarioRunStatus Status, DateTimeOffset StartedAt, DateTimeOffset CompletedAt, ImmutableArray<ScenarioStepResult> Steps, ImmutableDictionary<string, JsonElement> Variables, long TraceStartSequence, long TraceEndSequence, long DroppedTraceRecords, string? FailureCode);
