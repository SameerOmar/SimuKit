// -----------------------------------------------------------------------
//  <copyright file="SessionCreateRequest.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

namespace SimuKit.Server.Contracts;

/// <summary>Requests a server-approved workspace by identifier.</summary>
public sealed record SessionCreateRequest(string WorkspaceId);
