// -----------------------------------------------------------------------
//  <copyright file="ProviderTests.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Text.Json;
using SimuKit.Abstractions.Diagnostics;
using SimuKit.Abstractions.Plugins;
using Xunit;

namespace SimuKit.VirtualPort.Providers.Tests;

/// <summary>Unit tests for provider registration and ownership behavior without creating OS endpoints.</summary>
public sealed class ProviderTests
{
    /// <summary>Existing endpoints are non-owned, preserved on disposal, and reserved against concurrent sessions.</summary>
    [Fact]
    public async Task ExistingProviderReservesAndPreservesPreconfiguredPair()
    {
        List<Diagnostic> diagnostics = new List<Diagnostic>();
        string[] ports = new[] { "TEST-A", "TEST-B" };
        ExistingVirtualSerialPortProvider provider = new ExistingVirtualSerialPortProvider(diagnostics.Add, () => ports);
        VirtualSerialPortOptions options = new VirtualSerialPortOptions("TEST-A", "TEST-B", false);

        IVirtualSerialPortLease lease = await provider.AcquireAsync(options, CancellationToken.None);
        Assert.False(lease.IsOwned);
        Assert.Equal("TEST-A", lease.ClientPort);
        await Assert.ThrowsAsync<InvalidOperationException>(async () => await provider.AcquireAsync(options, CancellationToken.None).ConfigureAwait(true));
        Assert.Contains(diagnostics, diagnostic => diagnostic.Code == "VPORT_ENDPOINT_CONFLICT");
        await lease.DisposeAsync();
        Assert.Equal(new[] { "TEST-A", "TEST-B" }, ports);
        IVirtualSerialPortLease secondLease = await provider.AcquireAsync(options, CancellationToken.None);
        await secondLease.DisposeAsync();
    }

    /// <summary>Existing endpoints reject deletion requests and never remove endpoints that they do not own.</summary>
    [Fact]
    public async Task ExistingProviderRejectsDeleteOnDispose()
    {
        ExistingVirtualSerialPortProvider provider = new ExistingVirtualSerialPortProvider(_ => { }, () => ["LEFT", "RIGHT"]);
        await Assert.ThrowsAsync<ArgumentException>(async () => await provider.AcquireAsync(
            new VirtualSerialPortOptions("LEFT", "RIGHT", true), CancellationToken.None).ConfigureAwait(true));
    }

    /// <summary>Existing provider exposes only reservation and release management capabilities.</summary>
    [Fact]
    public async Task ExistingProviderReportsSupportedManagementOperations()
    {
        ExistingVirtualSerialPortProvider provider = new(_ => { }, () => ["LEFT", "RIGHT"]);
        IVirtualSerialPortManagementCapability management = provider;

        Assert.False(management.ManagementCapabilities.CanEnumerateProviderPairs);
        Assert.False(management.ManagementCapabilities.CanCreatePairs);
        Assert.True(management.ManagementCapabilities.CanReserveExistingPairs);
        Assert.False(management.ManagementCapabilities.CanDeleteOwnedPairs);
        Assert.False(management.ManagementCapabilities.CanDetectOrphans);
        Assert.Empty(await management.ListManagedPairsAsync(CancellationToken.None));
    }

    /// <summary>Registers all provider IDs with local schema URIs and restrictive platform metadata.</summary>
    [Fact]
    public void PluginRegistersExistingWindowsAndUnixProvidersByContract()
    {
        CapturingRegistry registry = new CapturingRegistry();
        new VirtualPortProvidersPlugin().Register(registry);
        Assert.Equal(["virtualport.existing", "virtualport.serialloom", "virtualport.socat"], registry.Descriptors.Select(value => value.Id).Order(StringComparer.Ordinal));
        Assert.Equal("urn:simukit:settings:virtualport-existing:v1", registry.Descriptors.Single(value => value.Id == "virtualport.existing").SettingsSchema!.ToString());
        Assert.Equal(new[] { "windows" }, registry.Descriptors.Single(value => value.Id == "virtualport.serialloom").SupportedPlatforms.ToArray());
        Assert.Equal(new[] { "linux", "osx" }, registry.Descriptors.Single(value => value.Id == "virtualport.socat").SupportedPlatforms.ToArray());
        Assert.DoesNotContain("parallelSessions", registry.Descriptors.Single(value => value.Id == "virtualport.existing").Capabilities.Keys);
        Assert.Equal("true", registry.Descriptors.Single(value => value.Id == "virtualport.serialloom").Capabilities["parallelSessions"]);
        Assert.Equal("true", registry.Descriptors.Single(value => value.Id == "virtualport.socat").Capabilities["parallelSessions"]);
    }

    /// <summary>Allows composition roots to register the non-owned Existing provider without process-backed providers.</summary>
    [Fact]
    public void ExistingProviderPluginRegistersOnlyExistingEndpointExtension()
    {
        CapturingRegistry registry = new CapturingRegistry();
        new ExistingVirtualPortPlugin().Register(registry);
        Assert.Equal("virtualport.existing", Assert.Single(registry.Descriptors).Id);
    }

    /// <summary>Validates provider executable path and timeout settings before process launch.</summary>
    [Theory]
    [InlineData("""{"executablePath":"relative/socat"}""")]
    [InlineData("""{"executablePath":"/usr/bin/socat","operationTimeoutMs":50}""")]
    [InlineData("""{"executablePath":"/usr/bin/socat","unexpected":true}""")]
    public void RejectsInvalidProcessProviderSettings(string json)
    {
        using JsonDocument settings = JsonDocument.Parse(json);
        Assert.ThrowsAny<ArgumentException>(() => ProviderProcessSettings.ParseProcessSettings(settings.RootElement, "virtualport.socat", false));
    }

    private sealed class CapturingRegistry : IPluginRegistry
    {
        public List<ExtensionDescriptor> Descriptors { get; } = [];
        public void Register<TContract>(string id, IExtensionFactory<TContract> factory, ExtensionDescriptor descriptor) where TContract : class
        {
            Assert.Equal(id, descriptor.Id);
            Assert.Equal(typeof(TContract), descriptor.ContractType);
            Descriptors.Add(descriptor);
        }
    }
}
