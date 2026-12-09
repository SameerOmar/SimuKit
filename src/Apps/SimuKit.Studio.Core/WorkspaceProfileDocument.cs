// -----------------------------------------------------------------------
//  <copyright file="WorkspaceProfileDocument.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

namespace SimuKit.Studio.Core;

/// <summary>Editable JSON snapshot for one profile referenced by a workspace.</summary>
public sealed record WorkspaceProfileDocument(string Reference, string FullPath, string Json);
