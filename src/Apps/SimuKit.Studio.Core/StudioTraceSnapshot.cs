// -----------------------------------------------------------------------
//  <copyright file="StudioTraceSnapshot.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

namespace SimuKit.Studio.Core;

/// <summary>Payload-free traffic observation.</summary>
public sealed record StudioTraceSnapshot(long Sequence, DateTimeOffset Timestamp, string? SimulatorId, string Kind, string? CorrelationId,
    int PayloadLength, string? DiagnosticCode)
{
    /// <summary>Best-effort direction inferred from the trace kind; the trace stores metadata only.</summary>
    public string Direction => Kind.Contains("Received", StringComparison.OrdinalIgnoreCase) ||
        Kind.Contains("Receive", StringComparison.OrdinalIgnoreCase) ||
        Kind.Contains("Inbound", StringComparison.OrdinalIgnoreCase) ||
        Kind.StartsWith("Rx", StringComparison.OrdinalIgnoreCase) ? "Receive" :
        Kind.Contains("Sent", StringComparison.OrdinalIgnoreCase) ||
        Kind.Contains("Send", StringComparison.OrdinalIgnoreCase) ||
        Kind.Contains("Outbound", StringComparison.OrdinalIgnoreCase) ||
        Kind.StartsWith("Tx", StringComparison.OrdinalIgnoreCase) ? "Send" : "Runtime";

    /// <summary>Compact receive/send label for the Dashboard traffic table.</summary>
    public string DirectionLabel => Direction switch { "Receive" => "RX", "Send" => "TX", _ => "Event" };

    /// <summary>Payload-free event summary using only recorded kind, length, and diagnostic metadata.</summary>
    public string MetadataSummary => DiagnosticCode is null
        ? $"{Kind} · {PayloadLength} bytes"
        : $"{Kind} · {PayloadLength} bytes · {DiagnosticCode}";
}
