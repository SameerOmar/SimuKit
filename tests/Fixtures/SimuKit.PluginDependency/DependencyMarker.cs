// -----------------------------------------------------------------------
//  <copyright file="DependencyMarker.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

namespace SimuKit.PluginDependency;

/// <summary>Dependency used to verify plugin dependency resolution.</summary>
public static class DependencyMarker
{
    /// <summary>Returns a stable marker from the plugin's private dependency.</summary>
    public static string GetValue()
    {
        return "dependency-loaded";
    }
}
