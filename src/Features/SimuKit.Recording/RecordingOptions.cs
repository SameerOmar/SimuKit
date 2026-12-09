// -----------------------------------------------------------------------
//  <copyright file="RecordingOptions.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

namespace SimuKit.Recording;

/// <summary>Bounds and payload privacy mode for one recording segment.</summary>
public sealed class RecordingOptions
{
    /// <summary>Creates bounds; payload bytes are omitted unless raw capture is explicitly enabled.</summary>
    public RecordingOptions(bool includePayload = false, int maximumRecords = 100_000, long maximumCaptureBytes = 64 * 1024 * 1024, int maximumPayloadBytes = 1024 * 1024)
    {
        if (maximumRecords is < 1 or > 1_000_000)
        {
            throw new ArgumentOutOfRangeException(nameof(maximumRecords));
        }

        if (maximumCaptureBytes is < 1024 or > 1024L * 1024 * 1024)
        {
            throw new ArgumentOutOfRangeException(nameof(maximumCaptureBytes));
        }

        if (maximumPayloadBytes is < 1 or > 1024 * 1024)
        {
            throw new ArgumentOutOfRangeException(nameof(maximumPayloadBytes));
        }

        IncludePayload = includePayload;
        MaximumRecords = maximumRecords;
        MaximumCaptureBytes = maximumCaptureBytes;
        MaximumPayloadBytes = maximumPayloadBytes;
    }

    /// <summary>Whether raw payload bytes are explicitly captured.</summary>
    public bool IncludePayload { get; }
    /// <summary>Maximum data records in a segment.</summary>
    public int MaximumRecords { get; }
    /// <summary>Maximum observed payload bytes in a segment.</summary>
    public long MaximumCaptureBytes { get; }
    /// <summary>Maximum forwarded payload size accepted for a record.</summary>
    public int MaximumPayloadBytes { get; }
}
