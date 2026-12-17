// -----------------------------------------------------------------------
//  <copyright file="SimulatorVariableResponse.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

namespace SimuKit.Server.Contracts;

/// <summary>Variable metadata without potentially sensitive configured values.</summary>
public sealed record SimulatorVariableResponse(string Name, string JsonKind);
