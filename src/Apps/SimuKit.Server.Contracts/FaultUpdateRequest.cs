// -----------------------------------------------------------------------
//  <copyright file="FaultUpdateRequest.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

namespace SimuKit.Server.Contracts;

/// <summary>Enables or disables a profile-declared fault.</summary>
public sealed record FaultUpdateRequest(string FaultId, bool Enabled);
