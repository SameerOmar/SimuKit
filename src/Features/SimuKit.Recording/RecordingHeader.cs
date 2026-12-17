// -----------------------------------------------------------------------
//  <copyright file="RecordingHeader.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

namespace SimuKit.Recording;

/// <summary>Versioned metadata at the start of a JSON Lines capture.</summary>
public sealed record RecordingHeader(string RecordType, string SchemaVersion, string CaptureId, string TransportId, DateTimeOffset CreatedAt, string PayloadMode, string? SessionId = null, string? SimulatorId = null);
