// -----------------------------------------------------------------------
//  <copyright file="DeviceEventRequest.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Text.Json;

namespace SimuKit.Server.Contracts;

/// <summary>Actor-queued event request with bounded JSON parameters.</summary>
public sealed record DeviceEventRequest(string Name, IReadOnlyDictionary<string, JsonElement>? Parameters = null, string? Source = null);
