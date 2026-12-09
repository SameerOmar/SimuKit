// -----------------------------------------------------------------------
//  <copyright file="ApiErrorResponse.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

namespace SimuKit.Server.Contracts;

/// <summary>Stable RFC 9457-style API error body with a typed SimuKit code.</summary>
public sealed record ApiErrorResponse(string Type, string Title, int Status, string Detail, string Code);
