// -----------------------------------------------------------------------
//  <copyright file="SimulationLifecycle.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

namespace SimuKit.Engine;

/// <summary>Observable lifecycle of a simulation session.</summary>
public enum SimulationLifecycle
{
    /// <summary>Configuration was accepted but resources have not started.</summary>
    Created,
    /// <summary>Resources are being acquired and readiness is not yet published.</summary>
    Starting,
    /// <summary>All enabled simulators passed the readiness barrier.</summary>
    Running,
    /// <summary>Ingress is stopping and owned resources are being released.</summary>
    Stopping,
    /// <summary>Owned resources have been released.</summary>
    Stopped,
    /// <summary>A startup or fatal runtime failure occurred.</summary>
    Faulted,
    /// <summary>The session has been disposed.</summary>
    Disposed
}
