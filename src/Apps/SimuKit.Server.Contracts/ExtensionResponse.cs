// -----------------------------------------------------------------------
//  <copyright file="ExtensionResponse.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

namespace SimuKit.Server.Contracts;

/// <summary>Safe registered extension contract, version, and capability identifiers.</summary>
public sealed record ExtensionResponse(string Id, string Contract, string Version, IReadOnlyList<string> Capabilities);
