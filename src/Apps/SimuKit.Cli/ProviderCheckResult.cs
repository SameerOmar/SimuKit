// -----------------------------------------------------------------------
//  <copyright file="ProviderCheckResult.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

namespace SimuKit.Cli;

internal sealed record ProviderCheckResult(string Provider, bool Available, string? Reason);
