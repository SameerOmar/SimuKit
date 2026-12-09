// -----------------------------------------------------------------------
//  <copyright file="WorkspaceDocument.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Collections.Immutable;

namespace SimuKit.Studio.Core;

/// <summary>Mutable editing session containing original JSON text and workspace-contained profile snapshots.</summary>
public sealed record WorkspaceDocument(string FullPath, string Json, ImmutableArray<WorkspaceProfileDocument> Profiles)
{
    /// <summary>Workspace directory used as the root for referenced profile documents.</summary>
    public string Root => Path.GetDirectoryName(FullPath)!;
}
