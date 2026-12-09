// -----------------------------------------------------------------------
//  <copyright file="ScenarioStepStatus.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

namespace SimuKit.Scenarios;

/// <summary>Outcome of an individual scenario step.</summary>
public enum ScenarioStepStatus
{
    /// <summary>The step completed successfully.</summary>
    Succeeded,
    /// <summary>The step failed.</summary>
    Failed,
    /// <summary>The step-specific deadline elapsed.</summary>
    TimedOut,
    /// <summary>The step was cancelled.</summary>
    Cancelled,
    /// <summary>The step condition evaluated false.</summary>
    Skipped
}
