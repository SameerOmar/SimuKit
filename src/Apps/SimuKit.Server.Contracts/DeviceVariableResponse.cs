// -----------------------------------------------------------------------
//  <copyright file="DeviceVariableResponse.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

namespace SimuKit.Server.Contracts;

/// <summary>Variable metadata without potentially sensitive configured values.</summary>
public sealed record DeviceVariableResponse(string Name, string JsonKind);
