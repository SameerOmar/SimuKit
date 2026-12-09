// -----------------------------------------------------------------------
//  <copyright file="ScenarioRunStatus.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

namespace SimuKit.Scenarios;

/// <summary>Final outcome of a scenario run.</summary>
public enum ScenarioRunStatus
{
    /// <summary>All steps completed successfully.</summary>
    Succeeded,
    /// <summary>A step failed.</summary>
    Failed,
    /// <summary>The overall scenario deadline elapsed.</summary>
    TimedOut,
    /// <summary>The caller cancelled the run.</summary>
    Cancelled
}
