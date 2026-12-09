// -----------------------------------------------------------------------
//  <copyright file="StudioModuleViewModel.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

namespace SimuKit.Studio.ViewModels;

/// <summary>Accessible left-navigation entry for one Studio workspace screen.</summary>
public sealed record StudioModuleViewModel(string Id, string Title, string Description, string IconLabel);
