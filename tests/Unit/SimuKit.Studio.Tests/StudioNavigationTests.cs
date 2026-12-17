// -----------------------------------------------------------------------
//  <copyright file="StudioNavigationTests.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using SimuKit.Studio.ViewModels;
using Xunit;

namespace SimuKit.Studio.Tests;

/// <summary>Verifies the route ordering and labels used by the production Studio sidebar.</summary>
public sealed class StudioNavigationTests
{
    /// <summary>Places all 16 approved screens in the sidebar in design order.</summary>
    [Fact]
    public void OrderedNavigationContainsEveryProductionScreen()
    {
        Assert.Equal(
        [
            "dashboard", "simulator-editor", "serial", "http", "workspace", "protocol", "rules", "states",
            "events", "faults", "scenarios", "plugins", "ports", "reports", "traffic", "settings"
        ], StudioShellViewModel.OrderedNavigationModules.Select(module => module.Id));
    }

    /// <summary>Groups routes into the three visible navigation sections.</summary>
    [Fact]
    public void NavigationRoutesUseTheExpectedSections()
    {
        Assert.Equal("WORKSPACE", StudioShellViewModel.OrderedNavigationModules[0].NavigationGroup);
        Assert.Equal("DESIGN & SIMULATE", StudioShellViewModel.OrderedNavigationModules[5].NavigationGroup);
        Assert.Equal("INSPECT & MANAGE", StudioShellViewModel.OrderedNavigationModules[11].NavigationGroup);
    }

    /// <summary>Keeps long route names compact in the 234-pixel sidebar.</summary>
    [Fact]
    public void SidebarLabelsUseCompactNames()
    {
        Assert.Equal("State machines", StudioShellViewModel.OrderedNavigationModules[7].NavigationTitle);
        Assert.Equal("Test sessions", StudioShellViewModel.OrderedNavigationModules[13].NavigationTitle);
    }
}
