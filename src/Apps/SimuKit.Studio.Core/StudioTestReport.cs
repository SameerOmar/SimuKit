// -----------------------------------------------------------------------
//  <copyright file="StudioTestReport.cs" company="Excerya">
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Collections.Immutable;

namespace SimuKit.Studio.Core;

/// <summary>Sanitized, data-only report model used by the Studio Test Sessions screen.</summary>
public sealed record StudioTestReport(
    string SchemaVersion,
    string ReportId,
    string Source,
    DateTimeOffset CreatedAt,
    string Outcome,
    string? OriginalSource,
    string? SessionId,
    ImmutableArray<StudioReportSimulator> Simulators,
    ImmutableArray<StudioReportCase> Cases,
    ImmutableDictionary<string, int> TraceCounts,
    int DroppedTraceRecords,
    long? TraceStartSequence,
    long? TraceEndSequence,
    string? FailureCode);

/// <summary>Simulator participation without endpoints or credentials.</summary>
public sealed record StudioReportSimulator(string Id, string Name, string Transport);

/// <summary>One assertion or imported test case result.</summary>
public sealed record StudioReportCase(string Name, string Status, double? DurationMilliseconds, string? FailureCode, string? FailureMessage, string? Expected, string? Actual);
