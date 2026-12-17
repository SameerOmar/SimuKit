// -----------------------------------------------------------------------
//  <copyright file="Assertions.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using SimuKit.Engine;

namespace SimuKit.Testing;

/// <summary>Expected occurrence count for a rule assertion.</summary>
public sealed record Times
{
    private Times(int minimum, int? maximum)
    {
        Minimum = minimum;
        Maximum = maximum;
    }

    /// <summary>Expected minimum occurrences.</summary>
    public int Minimum
    {
        get;
    }

    /// <summary>Expected maximum occurrences, or null for no upper bound.</summary>
    public int? Maximum
    {
        get;
    }

    /// <summary>Exactly one occurrence.</summary>
    public static Times Once { get; } = new(1, 1);

    /// <summary>No occurrences.</summary>
    public static Times Never { get; } = new(0, 0);

    /// <summary>Exactly the requested number of occurrences.</summary>
    public static Times Exactly(int count)
    {
        return count < 0 ? throw new ArgumentOutOfRangeException(nameof(count)) : new Times(count, count);
    }

    /// <summary>At least the requested number of occurrences.</summary>
    public static Times AtLeast(int count)
    {
        return count < 0 ? throw new ArgumentOutOfRangeException(nameof(count)) : new Times(count, null);
    }

    /// <summary>Whether an observed count satisfies this expectation.</summary>
    public bool Matches(int count)
    {
        return count >= Minimum && (Maximum is null || count <= Maximum.Value);
    }

    /// <inheritdoc />
    public override string ToString()
    {
        return Maximum == Minimum ? $"exactly {Minimum}" : Maximum is null ? $"at least {Minimum}" : $"between {Minimum} and {Maximum}";
    }
}

/// <summary>Metadata filter used in ordered sequence assertions.</summary>
public sealed record TraceExpectation(string Kind, string? SimulatorId = null, string? CorrelationId = null)
{
    /// <summary>Whether the trace record satisfies this expectation.</summary>
    public bool Matches(EngineTraceRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        return StringComparer.Ordinal.Equals(Kind, record.Kind) &&
            (SimulatorId is null || StringComparer.Ordinal.Equals(SimulatorId, record.SimulatorId)) &&
            (CorrelationId is null || StringComparer.Ordinal.Equals(CorrelationId, record.CorrelationId));
    }
}

/// <summary>Readable assertion failure with state and sanitized trace context.</summary>
public class SimulationAssertionException(string message) : Exception(message);

/// <summary>Raised when a bounded session trace cannot prove a negative or complete-history assertion.</summary>
public sealed class HistoryTruncatedException(long cursor, long firstAvailable, long droppedCount)
    : SimulationAssertionException($"Trace history was truncated after cursor {cursor}; first available sequence is {firstAvailable} with {droppedCount} total dropped records. Assertion result is inconclusive.");

/// <summary>Configuration validation failure before runtime resources are allocated.</summary>
public sealed class SimuKitConfigurationException : Exception
{
    /// <summary>Creates a failure with the complete immutable configuration diagnostics.</summary>
    public SimuKitConfigurationException(IEnumerable<SimuKit.Abstractions.Diagnostics.Diagnostic> diagnostics)
        : this((diagnostics ?? throw new ArgumentNullException(nameof(diagnostics))).ToArray()) { }

    private SimuKitConfigurationException(SimuKit.Abstractions.Diagnostics.Diagnostic[] diagnostics)
        : base($"Simulation configuration failed validation: {string.Join("; ", diagnostics.Select(diagnostic => $"{diagnostic.Code}{(diagnostic.JsonPointer is null ? string.Empty : " at " + diagnostic.JsonPointer)}: {diagnostic.Message}"))}")
    {
        Diagnostics = diagnostics;
    }

    /// <summary>Immutable typed diagnostics from the failed preflight.</summary>
    public IReadOnlyList<SimuKit.Abstractions.Diagnostics.Diagnostic> Diagnostics
    {
        get;
    }
}
