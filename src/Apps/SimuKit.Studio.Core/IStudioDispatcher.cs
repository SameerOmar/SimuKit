// -----------------------------------------------------------------------
//  <copyright file="IStudioDispatcher.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

namespace SimuKit.Studio.Core;

/// <summary>Minimal dispatcher boundary for publishing background snapshots to an observable UI.</summary>
public interface IStudioDispatcher
{
    /// <summary>Posts a short state update to the UI thread.</summary>
    void Post(Action action);
}
