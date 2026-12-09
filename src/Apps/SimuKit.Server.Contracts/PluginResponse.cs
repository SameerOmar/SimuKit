// -----------------------------------------------------------------------
//  <copyright file="PluginResponse.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

namespace SimuKit.Server.Contracts;

/// <summary>Safe plugin descriptor without settings or secrets.</summary>
public sealed record PluginResponse(string Id, string Version);
