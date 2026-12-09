// -----------------------------------------------------------------------
//  <copyright file="RecordingDocument.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Collections.Immutable;

namespace SimuKit.Recording;

/// <summary>Validated immutable header, records, and footer imported from JSON Lines.</summary>
public sealed record RecordingDocument(RecordingHeader Header, ImmutableArray<RecordingRecord> Records, RecordingFooter Footer);
