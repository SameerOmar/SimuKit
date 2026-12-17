// -----------------------------------------------------------------------
//  <copyright file="IStudioSimulationController.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

namespace SimuKit.Studio.Core;

/// <summary>Runtime operations exposed to Studio view models through framework-independent async methods.</summary>
public interface IStudioSimulationController : IAsyncDisposable
{
    /// <summary>Starts a new isolated runtime after canonical validation succeeds.</summary>
    Task<StudioSessionSnapshot> StartAsync(string workspacePath, CancellationToken cancellationToken = default);
    /// <summary>Creates an active workspace session with only the selected simulator started.</summary>
    Task<StudioSessionSnapshot> StartSimulatorSessionAsync(string workspacePath, string simulatorId, CancellationToken cancellationToken = default);
    /// <summary>Stops the current runtime and releases acquired endpoints.</summary>
    Task StopAsync(CancellationToken cancellationToken = default);
    /// <summary>Starts one configured simulator inside the active session.</summary>
    Task StartSimulatorAsync(string simulatorId, CancellationToken cancellationToken = default);
    /// <summary>Stops one simulator and releases its endpoint while keeping the session alive.</summary>
    Task StopSimulatorAsync(string simulatorId, CancellationToken cancellationToken = default);
    /// <summary>Returns a bounded current snapshot.</summary>
    StudioSessionSnapshot? GetSnapshot();
    /// <summary>Clears retained trace history for the active simulator session without stopping it.</summary>
    bool ClearTraceHistory();
    /// <summary>Triggers a profile-declared simulator event with JSON object parameters.</summary>
    Task TriggerEventAsync(string simulatorId, string eventId, string parametersJson, CancellationToken cancellationToken = default);
    /// <summary>Sets a declared runtime variable from JSON.</summary>
    Task SetVariableAsync(string simulatorId, string name, string valueJson, CancellationToken cancellationToken = default);
    /// <summary>Changes a profile-declared fault.</summary>
    Task SetFaultAsync(string simulatorId, string faultId, bool enabled, CancellationToken cancellationToken = default);
    /// <summary>Resets a simulator to its initial state.</summary>
    Task ResetSimulatorAsync(string simulatorId, CancellationToken cancellationToken = default);
    /// <summary>Validates and executes a workspace-contained scenario against the ready session.</summary>
    Task<string> RunScenarioAsync(string scenarioPath, string workspaceRoot, CancellationToken cancellationToken = default);
}
