// -----------------------------------------------------------------------
//  <copyright file="StudioFaultSnapshot.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

namespace SimuKit.Studio.Core;

/// <summary>Profile-declared fault state.</summary>
public sealed record StudioFaultSnapshot(string Id, bool Enabled);
