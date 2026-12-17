// -----------------------------------------------------------------------
//  <copyright file="Diagnostic.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

namespace SimuKit.Abstractions.Diagnostics;

/// <summary>Severity of a diagnostic produced while validating or running a simulation.</summary>
public enum DiagnosticSeverity
{
    /// <summary>Informational detail.</summary>
    Information,
    /// <summary>A recoverable problem that may affect behavior.</summary>
    Warning,
    /// <summary>An operation could not complete.</summary>
    Error
}

/// <summary>A structured, safe-to-present diagnostic.</summary>
/// <param name="Code">Stable, extensible diagnostic code.</param>
/// <param name="Severity">Diagnostic severity.</param>
/// <param name="Message">Human-readable explanation with secrets removed.</param>
/// <param name="File">Optional source file path.</param>
/// <param name="JsonPointer">Optional RFC 6901 pointer into the source document.</param>
/// <param name="SessionId">Optional session associated with the diagnostic.</param>
/// <param name="SimulatorId">Optional simulator associated with the diagnostic.</param>
/// <param name="CorrelationId">Optional operation correlation identifier.</param>
public sealed record Diagnostic(
    string Code,
    DiagnosticSeverity Severity,
    string Message,
    string? File = null,
    string? JsonPointer = null,
    Guid? SessionId = null,
    string? SimulatorId = null,
    string? CorrelationId = null);
