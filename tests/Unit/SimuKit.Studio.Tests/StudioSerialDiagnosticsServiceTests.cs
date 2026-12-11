// -----------------------------------------------------------------------
//  <copyright file="StudioSerialDiagnosticsServiceTests.cs" company="Excerya">
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Text.Json;
using SimuKit.Studio.Core;
using Xunit;

namespace SimuKit.Studio.Tests;

/// <summary>Tests OS serial diagnostics without pretending to provide a serial driver.</summary>
public sealed class StudioSerialDiagnosticsServiceTests
{
    /// <summary>Port enumeration is sorted, unique, and does not open endpoints.</summary>
    [Fact]
    public async Task PhysicalPortEnumerationIsSortedAndUnique()
    {
        StudioSerialDiagnosticsService service = new();

        IReadOnlyList<string> ports = await service.GetPhysicalPortsAsync();

        Assert.Equal(ports.OrderBy(port => port, StringComparer.OrdinalIgnoreCase), ports);
        Assert.Equal(ports.Distinct(StringComparer.OrdinalIgnoreCase), ports);
    }

    /// <summary>Cancellation is observed before an OS endpoint is opened.</summary>
    [Fact]
    public async Task OpenTestHonorsPreCanceledToken()
    {
        StudioSerialDiagnosticsService service = new();
        using JsonDocument settings = JsonDocument.Parse("{}");
        using CancellationTokenSource cancellation = new();
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            service.TestOpenAsync("COM_SIMUKIT_CANCELED", settings.RootElement, cancellation.Token));
    }
}
