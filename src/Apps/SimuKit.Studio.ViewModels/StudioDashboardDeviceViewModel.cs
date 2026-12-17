// -----------------------------------------------------------------------
//  <copyright file="StudioDashboardDeviceViewModel.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

namespace SimuKit.Studio.ViewModels;

/// <summary>Sanitized device row presented by the Studio dashboard.</summary>
public sealed record StudioDashboardDeviceViewModel(string Id, string Name, string Transport, string Endpoint, string State, bool IsRunning, bool IsEnabled)
{
    /// <summary>Compact name/identifier label used by the device inventory.</summary>
    public string DisplayNameAndId => $"{Name} / {Id}";
}
