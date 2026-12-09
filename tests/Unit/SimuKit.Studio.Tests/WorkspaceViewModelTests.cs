// -----------------------------------------------------------------------
//  <copyright file="WorkspaceViewModelTests.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Text.Json;
using SimuKit.Studio.ViewModels;
using Xunit;

namespace SimuKit.Studio.Tests;

/// <summary>Verifies JSON-backed profile editing in the workspace view model.</summary>
public sealed class WorkspaceViewModelTests
{
    /// <summary>Formats profile objects while preserving unknown properties.</summary>
    [Fact]
    public void SetProfileJsonPreservesUnknownProperties()
    {
        WorkspaceViewModel viewModel = new(null!, null!, null!, null!, null!);

        viewModel.SetProfileJson("{\"id\":\"device-a\",\"custom\":{\"flag\":true}}");

        using JsonDocument profile = JsonDocument.Parse(viewModel.ProfileJson);
        Assert.Equal("device-a", profile.RootElement.GetProperty("id").GetString());
        Assert.True(profile.RootElement.GetProperty("custom").GetProperty("flag").GetBoolean());
    }

    /// <summary>Updates one profile property without dropping other fields.</summary>
    [Fact]
    public void SetProfilePropertyRetainsOtherFields()
    {
        WorkspaceViewModel viewModel = new(null!, null!, null!, null!, null!);
        viewModel.ProfileJson = "{\"id\":\"device-a\",\"enabled\":false}";
        using JsonDocument replacement = JsonDocument.Parse("true");

        viewModel.SetProfileProperty("enabled", replacement.RootElement);

        using JsonDocument profile = JsonDocument.Parse(viewModel.ProfileJson);
        Assert.Equal("device-a", profile.RootElement.GetProperty("id").GetString());
        Assert.True(profile.RootElement.GetProperty("enabled").GetBoolean());
    }
}
