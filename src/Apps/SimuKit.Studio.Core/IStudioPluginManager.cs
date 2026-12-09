// -----------------------------------------------------------------------
//  <copyright file="IStudioPluginManager.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using SimuKit.Abstractions.Plugins;

namespace SimuKit.Studio.Core;

/// <summary>Inspects and explicitly trusts separately installed plugin directories.</summary>
public interface IStudioPluginManager
{
    /// <summary>Current static and trusted plugin descriptors.</summary>
    IReadOnlyList<PluginDescriptor> Plugins { get; }
    /// <summary>Current registered extensions and capability descriptors.</summary>
    IReadOnlyList<ExtensionDescriptor> Extensions { get; }
    /// <summary>Reads manifest identifiers without loading or executing plugin code.</summary>
    IReadOnlyList<string> InspectDirectory(string directory);
    /// <summary>Loads the inspected plugin IDs after explicit user approval and session shutdown.</summary>
    Task TrustAndLoadAsync(string directory, IReadOnlyCollection<string> inspectedPluginIds, CancellationToken cancellationToken = default);
}
