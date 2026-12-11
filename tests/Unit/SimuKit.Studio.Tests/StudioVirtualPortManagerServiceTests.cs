// -----------------------------------------------------------------------
//  <copyright file="StudioVirtualPortManagerServiceTests.cs" company="Excerya">
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Collections.Immutable;
using System.Text.Json;
using SimuKit.Abstractions.Plugins;
using SimuKit.Defaults;
using SimuKit.Studio.Core;
using SimuKit.Studio.ViewModels;
using Xunit;

namespace SimuKit.Studio.Tests;

/// <summary>Verifies virtual port capability reporting without creating OS resources.</summary>
public sealed class StudioVirtualPortManagerServiceTests
{
    /// <summary>Existing-endpoint capabilities exclude creation and deletion.</summary>
    [Fact]
    public async Task ExistingProviderCapabilitiesAreAccurateAndNonDestructive()
    {
        using DefaultPluginSet plugins = DefaultPluginSet.Create();
        StudioVirtualPortManagerService manager = new(plugins.Catalog, TimeProvider.System);
        try
        {

        IReadOnlyList<StudioVirtualPortProviderInfo> providers = await manager.GetProvidersAsync().ConfigureAwait(true);
        StudioVirtualPortProviderInfo existing = Assert.Single(providers, item => item.Id == "virtualport.existing");

        Assert.True(existing.Management.CanReserveExistingPairs);
        Assert.False(existing.Management.CanCreatePairs);
        Assert.False(existing.Management.CanDeleteOwnedPairs);
        Assert.False(existing.Management.CanEnumerateProviderPairs);
        Assert.Empty(manager.GetActiveLeases());
            await Assert.ThrowsAsync<NotSupportedException>(() => manager.CreatePairAsync("virtualport.existing", "{}", "auto", "auto")).ConfigureAwait(true);
        }
        finally { await manager.DisposeAsync().ConfigureAwait(true); }
    }

    /// <summary>Physical endpoint listing remains separate from known pair ownership.</summary>
    [Fact]
    public async Task PhysicalEndpointListDoesNotInventPairRelationships()
    {
        using DefaultPluginSet plugins = DefaultPluginSet.Create();
        StudioVirtualPortManagerService manager = new(plugins.Catalog, TimeProvider.System);
        try
        {

        IReadOnlyList<string> ports = await manager.GetPhysicalPortsAsync().ConfigureAwait(true);

        Assert.Equal(ports.Order(StringComparer.OrdinalIgnoreCase), ports);
        Assert.Equal(ports.Distinct(StringComparer.OrdinalIgnoreCase), ports);
            Assert.Empty(manager.GetActiveLeases());
        }
        finally { await manager.DisposeAsync().ConfigureAwait(true); }
    }

    /// <summary>Refresh command projects provider and physical endpoint data into the production manager view model.</summary>
    [Fact]
    public async Task RefreshCommandPopulatesProviderAndEndpointRows()
    {
        using DefaultPluginSet plugins = DefaultPluginSet.Create();
        StudioVirtualPortManagerService manager = new(plugins.Catalog, TimeProvider.System);
        try
        {
            ProviderManagerViewModel viewModel = new(manager, new DialogsStub());
            await viewModel.RefreshCommand.ExecuteAsync(null).ConfigureAwait(true);
            Assert.Contains(viewModel.Providers, provider => provider.Id == "virtualport.existing");
            Assert.All(viewModel.Providers, provider => Assert.NotNull(provider.ManagementCapabilities));
            Assert.Equal(viewModel.PhysicalPorts.Order(StringComparer.OrdinalIgnoreCase), viewModel.PhysicalPorts);
            Assert.Contains("Checked", viewModel.Status, StringComparison.OrdinalIgnoreCase);
        }
        finally { await manager.DisposeAsync().ConfigureAwait(true); }
    }

    /// <summary>A provider factory failure is reported as a provider diagnostic instead of escaping refresh.</summary>
    [Fact]
    public async Task ProviderFactoryFailureIsReportedAndDoesNotAbortRefresh()
    {
        using DefaultPluginSet plugins = DefaultPluginSet.Create();
        StudioVirtualPortManagerService manager = new(new FailingProviderResolver(plugins.Catalog), TimeProvider.System);
        try
        {
            IReadOnlyList<StudioVirtualPortProviderInfo> providers = await manager.GetProvidersAsync().ConfigureAwait(true);
            StudioVirtualPortProviderInfo broken = Assert.Single(providers, item => item.Id == "virtualport.broken");
            Assert.False(broken.IsAvailable);
            Assert.Contains("provider startup failed", broken.Status, StringComparison.OrdinalIgnoreCase);
            Assert.Contains(providers, item => item.Id == "virtualport.existing" && item.IsAvailable);
        }
        finally { await manager.DisposeAsync().ConfigureAwait(true); }
    }

    private sealed class FailingProviderResolver(IExtensionResolver inner) : IExtensionResolver
    {
        public TContract Create<TContract>(string id, JsonElement settings, ExtensionContext context) where TContract : class =>
            id == "virtualport.broken" ? throw new InvalidOperationException("Provider startup failed.") : inner.Create<TContract>(id, settings, context);

        public IReadOnlyList<ExtensionDescriptor> Describe<TContract>() where TContract : class
        {
            IReadOnlyList<ExtensionDescriptor> descriptors = inner.Describe<TContract>();
            if (typeof(TContract) != typeof(IVirtualSerialPortProvider)) return descriptors;
            return descriptors.Append(new ExtensionDescriptor(typeof(IVirtualSerialPortProvider), "virtualport.broken", "Broken provider", new Version(1, 0),
                capabilities: ImmutableDictionary<string, string>.Empty)).ToArray();
        }
    }

    private sealed class DialogsStub : IStudioDialogs
    {
        public string? OpenWorkspace(string? initialDirectory) => null;
        public string? SaveWorkspace(string? initialDirectory) => null;
        public string? SelectDirectory(string? initialDirectory) => null;
        public string? OpenSchema(string workspaceRoot) => null;
        public string? SelectPluginDirectory(string? initialDirectory) => null;
        public bool ConfirmPluginTrust(string directory, IReadOnlyList<string> pluginIds) => false;
        public bool ConfirmSerialEndpointAccess(string portName) => false;
        public bool ConfirmDeleteOwnedVirtualPair(string clientPort, string simulatorPort) => false;
        public string? OpenScenario(string workspaceRoot) => null;
    }
}
