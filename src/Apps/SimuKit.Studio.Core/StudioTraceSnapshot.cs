// -----------------------------------------------------------------------
//  <copyright file="StudioTraceSnapshot.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

namespace SimuKit.Studio.Core;

/// <summary>Payload-free traffic observation.</summary>
public sealed record StudioTraceSnapshot(long Sequence, DateTimeOffset Timestamp, string? DeviceId, string Kind, string? CorrelationId,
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
}
