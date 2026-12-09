// -----------------------------------------------------------------------
//  <copyright file="SimuKitFixture.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using Xunit;

namespace SimuKit.Testing.Xunit;

/// <summary>xUnit async fixture base that starts one ready simulation and disposes it after the fixture scope.</summary>
public abstract class SimuKitFixture : IAsyncLifetime
{
    /// <summary>Ready host available to tests after initialization.</summary>
    public SimuKitHost Host { get; private set; } = null!;

    /// <summary>Creates the configured host for this fixture.</summary>
    protected abstract ValueTask<SimuKitHost> CreateHostAsync(CancellationToken cancellationToken);

    /// <inheritdoc />
    public async Task InitializeAsync()
    {
        Host = await CreateHostAsync(CancellationToken.None).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task DisposeAsync()
    {
        if (Host is not null)
        {
            await Host.DisposeAsync().ConfigureAwait(false);
        }
    }
}
