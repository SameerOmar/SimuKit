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
    /// <summary>Creates an active workspace session with only the selected device started.</summary>
    Task<StudioSessionSnapshot> StartDeviceSessionAsync(string workspacePath, string deviceId, CancellationToken cancellationToken = default);
    /// <summary>Stops the current runtime and releases acquired endpoints.</summary>
    Task StopAsync(CancellationToken cancellationToken = default);
    /// <summary>Starts one configured device inside the active session.</summary>
    Task StartDeviceAsync(string deviceId, CancellationToken cancellationToken = default);
    /// <summary>Stops one device and releases its endpoint while keeping the session alive.</summary>
    Task StopDeviceAsync(string deviceId, CancellationToken cancellationToken = default);
    /// <summary>Returns a bounded current snapshot.</summary>
    StudioSessionSnapshot? GetSnapshot();
    /// <summary>Clears retained trace history for the active simulator session without stopping it.</summary>
    bool ClearTraceHistory();
    /// <summary>Triggers a profile-declared device event with JSON object parameters.</summary>
    Task TriggerEventAsync(string deviceId, string eventId, string parametersJson, CancellationToken cancellationToken = default);
    /// <summary>Sets a declared runtime variable from JSON.</summary>
    Task SetVariableAsync(string deviceId, string name, string valueJson, CancellationToken cancellationToken = default);
    /// <summary>Changes a profile-declared fault.</summary>
    Task SetFaultAsync(string deviceId, string faultId, bool enabled, CancellationToken cancellationToken = default);
    /// <summary>Resets a device to its initial state.</summary>
    Task ResetDeviceAsync(string deviceId, CancellationToken cancellationToken = default);
    /// <summary>Validates and executes a workspace-contained scenario against the ready session.</summary>
    Task<string> RunScenarioAsync(string scenarioPath, string workspaceRoot, CancellationToken cancellationToken = default);
}
