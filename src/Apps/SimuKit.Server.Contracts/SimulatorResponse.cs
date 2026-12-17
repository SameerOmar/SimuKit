// -----------------------------------------------------------------------
//  <copyright file="SimulatorResponse.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Collections.Generic;

namespace SimuKit.Server.Contracts;

/// <summary>Simulator state and transport endpoint exposed by a session.</summary>
public sealed record SimulatorResponse(string Id, string State, long Revision, string EndpointKind, string EndpointAddress, IReadOnlyDictionary<string, string> EndpointMetadata, IReadOnlyList<SimulatorVariableResponse> Variables);
