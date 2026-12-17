// -----------------------------------------------------------------------
//  <copyright file="ScenarioActionIds.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

namespace SimuKit.Scenarios;

/// <summary>Stable identifiers for built-in scenario actions and control steps.</summary>
public static class ScenarioActionIds
{
    /// <summary>Waits for a simulator state.</summary>
    public const string WaitForState = "wait.state";
    /// <summary>Waits for a behavior rule match.</summary>
    public const string WaitForRule = "wait.rule";
    /// <summary>Triggers a named simulator event.</summary>
    public const string TriggerEvent = "event.trigger";
    /// <summary>Sets a local scenario variable or a declared simulator variable.</summary>
    public const string SetVariable = "variable.set";
    /// <summary>Enables a profile-declared fault.</summary>
    public const string SetFault = "fault.set";
    /// <summary>Disables a profile-declared fault.</summary>
    public const string ClearFault = "fault.clear";
    /// <summary>Waits using the configured scenario clock.</summary>
    public const string Delay = "delay";
    /// <summary>Checks a simulator state or scenario/simulator variable.</summary>
    public const string Assert = "assert";
    /// <summary>Runs isolated branches concurrently.</summary>
    public const string Parallel = "parallel";
    /// <summary>Runs a fixed bounded number of iterations.</summary>
    public const string Loop = "loop";

    /// <summary>All built-in action identifiers.</summary>
    internal static IReadOnlyList<string> All { get; } = [WaitForState, WaitForRule, TriggerEvent, SetVariable, SetFault, ClearFault, Delay, Assert, Parallel, Loop];
}
