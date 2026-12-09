// -----------------------------------------------------------------------
//  <copyright file="TrafficResponse.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Collections.Generic;

namespace SimuKit.Server.Contracts;

/// <summary>Bounded trace page with cursor and truncation metadata.</summary>
public sealed record TrafficResponse(IReadOnlyList<TrafficRecordResponse> Records, long FirstAvailableSequence, long LatestSequence, long DroppedRecordCount, bool Truncated);
