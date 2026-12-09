// -----------------------------------------------------------------------
//  <copyright file="ReplayMatchMode.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------
namespace SimuKit.Recording;

/// <summary>Replay request selection policy.</summary>
public enum ReplayMatchMode
{
    /// <summary>Requires each request to match the next captured exchange.</summary>
    ExactSequence,
    /// <summary>Finds one unique matching unused request exchange.</summary>
    RequestMatched
}
