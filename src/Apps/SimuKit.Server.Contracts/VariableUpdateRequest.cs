// -----------------------------------------------------------------------
//  <copyright file="VariableUpdateRequest.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Text.Json;

namespace SimuKit.Server.Contracts;

/// <summary>Typed JSON variable update request.</summary>
public sealed record VariableUpdateRequest(string Name, JsonElement Value);
