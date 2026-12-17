// -----------------------------------------------------------------------
//  <copyright file="StudioDashboardSimulatorViewModel.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

namespace SimuKit.Studio.ViewModels;

/// <summary>Sanitized simulator row presented by the Studio dashboard.</summary>
public sealed record StudioDashboardSimulatorViewModel(string Id, string Name, string Transport, string Endpoint, string State, bool IsRunning, bool IsEnabled)
{
    /// <summary>Compact name/identifier label used by the simulator inventory.</summary>
    public string DisplayNameAndId => $"{Name} / {Id}";
}
