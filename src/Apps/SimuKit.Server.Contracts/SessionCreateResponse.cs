// -----------------------------------------------------------------------
//  <copyright file="SessionCreateResponse.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

namespace SimuKit.Server.Contracts;

/// <summary>Created session identifier and readiness snapshot.</summary>
public sealed record SessionCreateResponse(SessionResponse Session);
