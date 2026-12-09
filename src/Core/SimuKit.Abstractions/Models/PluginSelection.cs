// -----------------------------------------------------------------------
//  <copyright file="PluginSelection.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Text.Json;

namespace SimuKit.Abstractions.Models;

/// <summary>Selects an extension by its extensible identifier and opaque JSON settings.</summary>
public sealed class PluginSelection
{
    /// <summary>Creates a selection and clones settings so it does not depend on a caller-owned document.</summary>
    public PluginSelection(string pluginId, JsonElement settings)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        PluginId = pluginId;
        Settings = settings.Clone();
    }

    /// <summary>Extension identifier; the core does not interpret protocol-specific identifiers.</summary>
    public string PluginId
    {
        get;
    }

    /// <summary>Opaque, immutable snapshot of extension settings.</summary>
    public JsonElement Settings
    {
        get;
    }
}
