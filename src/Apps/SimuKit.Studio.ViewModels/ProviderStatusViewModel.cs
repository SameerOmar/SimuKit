// -----------------------------------------------------------------------
//  <copyright file="ProviderStatusViewModel.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

namespace SimuKit.Studio.ViewModels;

/// <summary>Provider metadata and non-invasive availability diagnostics.</summary>
public sealed record ProviderStatusViewModel(string Id, string Name, string Capabilities, bool IsAvailable, string Status,
    string ManagementCapabilities = "Provider pair enumeration and orphan detection are not reported.",
    bool CanCreatePairs = false, bool CanReserveExistingPairs = false, bool CanEnumerateProviderPairs = false,
    bool CanDeleteOwnedPairs = false, bool CanDetectOrphans = false);
