// -----------------------------------------------------------------------
//  <copyright file="PluginCatalogResponse.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

namespace SimuKit.Server.Contracts;

/// <summary>Sanitized plugin and registered extension catalog.</summary>
public sealed record PluginCatalogResponse(IReadOnlyList<PluginResponse> Plugins, IReadOnlyList<ExtensionResponse> Extensions);
