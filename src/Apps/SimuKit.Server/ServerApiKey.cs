// -----------------------------------------------------------------------
//  <copyright file="ServerApiKey.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

namespace SimuKit.Server;

/// <summary>Bearer credential and stable owner identifier for management API access.</summary>
public sealed record ServerApiKey(string OwnerId, string Token);
