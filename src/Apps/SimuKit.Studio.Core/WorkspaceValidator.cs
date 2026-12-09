// -----------------------------------------------------------------------
//  <copyright file="WorkspaceValidator.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Collections.Immutable;
using System.Text.Json;
using SimuKit.Abstractions.Plugins;
using SimuKit.Configuration;

namespace SimuKit.Studio.Core;

/// <summary>Runs the canonical configuration loader before simulation resources are allocated.</summary>
public sealed class WorkspaceValidator(SimulationConfigurationLoader loader, IExtensionResolver resolver,
    IReadOnlyDictionary<Uri, JsonElement>? pluginSchemas = null)
{
    /// <summary>Validates workspace and profiles and returns canonical typed diagnostics.</summary>
    public async Task<WorkspaceValidationResult> ValidateAsync(string path, CancellationToken cancellationToken = default)
    {
        ConfigurationLoadResult<WorkspaceConfiguration> result = await loader.LoadWorkspaceAsync(path,
            new ConfigurationLoadOptions(Path.GetDirectoryName(Path.GetFullPath(path)), extensionResolver: resolver,
                pluginSettingsSchemas: pluginSchemas), cancellationToken).ConfigureAwait(false);
        return new WorkspaceValidationResult(result.IsValid, result.Diagnostics);
    }
}
