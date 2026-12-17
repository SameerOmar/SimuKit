// -----------------------------------------------------------------------
//  <copyright file="SessionResponse.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

namespace SimuKit.Server.Contracts;

/// <summary>Public session lifecycle and published simulator endpoint view.</summary>
public sealed record SessionResponse(Guid Id, string Lifecycle, DateTimeOffset CreatedAt, DateTimeOffset ExpiresAt, IReadOnlyList<SimulatorResponse> Simulators);
