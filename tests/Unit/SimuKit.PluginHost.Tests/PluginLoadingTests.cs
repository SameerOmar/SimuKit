// -----------------------------------------------------------------------
//  <copyright file="PluginLoadingTests.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Runtime.Loader;
using System.Security.Cryptography;
using System.Text.Json;
using SimuKit.Abstractions.Plugins;
using Xunit;

namespace SimuKit.PluginHost.Tests;

/// <summary>Verifies trusted manifest loading, dependency resolution, and contract identity.</summary>
public sealed class PluginLoadingTests
{
    /// <summary>Confirms disk-based plugin loading is off by default.</summary>
    [Fact]
    public async Task DynamicLoadingIsDisabledUnlessExplicitlyEnabled()
    {
        string pluginRoot = CreatePluginDirectory(includeDependency: true);
        try
        {
            PluginCatalogBuilder builder = new PluginCatalogBuilder(new PluginHostOptions(new Version(1, 0)));
            PluginHostException exception = await Assert.ThrowsAsync<PluginHostException>(
                () => builder.AddPluginsFromDirectoryAsync(pluginRoot).AsTask()).ConfigureAwait(true);

            Assert.Equal("PLUGIN_TRUST_REQUIRED", exception.Diagnostic.Code);
        }
        finally
        {
            Directory.Delete(pluginRoot, recursive: true);
        }
    }

    /// <summary>Rejects a manifest whose plugin ID is absent from the trust allowlist.</summary>
    [Fact]
    public async Task UnallowlistedPluginIsRejectedBeforeItsAssemblyLoads()
    {
        string pluginRoot = CreatePluginDirectory(includeDependency: true);
        try
        {
            PluginTrustPolicy policy = new PluginTrustPolicy(true, trustedPluginIds: [], trustedDirectories: [pluginRoot]);
            PluginCatalogBuilder builder = new PluginCatalogBuilder(new PluginHostOptions(new Version(1, 0), policy));
            PluginHostException exception = await Assert.ThrowsAsync<PluginHostException>(
                () => builder.AddPluginsFromDirectoryAsync(pluginRoot).AsTask()).ConfigureAwait(true);

            Assert.Equal("PLUGIN_NOT_ALLOWLISTED", exception.Diagnostic.Code);
        }
        finally
        {
            Directory.Delete(pluginRoot, recursive: true);
        }
    }

    /// <summary>Loads a trusted separate assembly while preserving shared contract identity.</summary>
    [Fact]
    public async Task TrustedPluginLoadsInCollectibleContextAndSharesContractIdentity()
    {
        string pluginRoot = CreatePluginDirectory(includeDependency: true);
        try
        {
            string enginePath = GetEngineAssemblyPath();
            byte[] engineHashBefore = SHA256.HashData(await File.ReadAllBytesAsync(enginePath).ConfigureAwait(true));
            await LoadTrustedPluginAndAssert(pluginRoot).ConfigureAwait(true);
            byte[] engineHashAfter = SHA256.HashData(await File.ReadAllBytesAsync(enginePath).ConfigureAwait(true));
            Assert.Equal(engineHashBefore, engineHashAfter);
        }
        finally
        {
            DeletePluginDirectory(pluginRoot);
        }
    }

    /// <summary>Reports unresolved plugin dependencies and commits no partial catalog entries.</summary>
    [Fact]
    public async Task MissingPrivateAssemblyDependencyIsReportedAndRegistrationRollsBack()
    {
        string pluginRoot = CreatePluginDirectory(includeDependency: false);
        try
        {
            await LoadMissingDependencyAndAssert(pluginRoot).ConfigureAwait(true);
        }
        finally
        {
            DeletePluginDirectory(pluginRoot);
        }
    }

    /// <summary>Requires the plugin discovery root itself to be explicitly trusted.</summary>
    [Fact]
    public async Task DirectoryTrustMustBeExplicit()
    {
        string pluginRoot = CreatePluginDirectory(includeDependency: true);
        try
        {
            PluginTrustPolicy policy = new PluginTrustPolicy(true, ["fixture.echo"], trustedDirectories: []);
            PluginCatalogBuilder builder = new PluginCatalogBuilder(new PluginHostOptions(new Version(1, 0), policy));
            PluginHostException exception = await Assert.ThrowsAsync<PluginHostException>(
                () => builder.AddPluginsFromDirectoryAsync(pluginRoot).AsTask()).ConfigureAwait(true);

            Assert.Equal("PLUGIN_DIRECTORY_UNTRUSTED", exception.Diagnostic.Code);
        }
        finally
        {
            Directory.Delete(pluginRoot, recursive: true);
        }
    }

    /// <summary>Rejects incompatible manifests before resolving or loading their entry assembly.</summary>
    [Fact]
    public async Task ManifestCompatibilityIsCheckedBeforeEntryAssemblyAccess()
    {
        string pluginRoot = CreatePluginDirectory(includeDependency: true, minimumContractVersion: "2.0", maximumContractVersion: "3.0");
        try
        {
            string entryAssembly = Path.Combine(pluginRoot, "fixture.echo", "SimuKit.HostLoadPlugin.dll");
            File.Delete(entryAssembly);
            PluginCatalogBuilder builder = new PluginCatalogBuilder(new PluginHostOptions(new Version(1, 0), TrustFixture(pluginRoot)));
            PluginHostException exception = await Assert.ThrowsAsync<PluginHostException>(
                () => builder.AddPluginsFromDirectoryAsync(pluginRoot).AsTask()).ConfigureAwait(true);

            Assert.Equal("PLUGIN_VERSION_INCOMPATIBLE", exception.Diagnostic.Code);
        }
        finally
        {
            DeletePluginDirectory(pluginRoot);
        }
    }

    /// <summary>Rejects runtime plugin metadata that disagrees with its accepted manifest.</summary>
    [Fact]
    public async Task RuntimeDescriptorMustMatchManifest()
    {
        string pluginRoot = CreatePluginDirectory(includeDependency: true, pluginVersion: "1.1");
        try
        {
            PluginCatalogBuilder builder = new PluginCatalogBuilder(new PluginHostOptions(new Version(1, 0), TrustFixture(pluginRoot)));
            PluginHostException exception = await Assert.ThrowsAsync<PluginHostException>(
                () => builder.AddPluginsFromDirectoryAsync(pluginRoot).AsTask()).ConfigureAwait(true);

            Assert.Equal("PLUGIN_MANIFEST_MISMATCH", exception.Diagnostic.Code);
            using PluginCatalog catalog = builder.Build();
            Assert.Empty(catalog.Plugins);
        }
        finally
        {
            DeletePluginDirectory(pluginRoot);
        }
    }

    private static PluginTrustPolicy TrustFixture(string pluginRoot)
    {
        return new(true, ["fixture.echo"], [pluginRoot]);
    }

    private static async Task LoadTrustedPluginAndAssert(string pluginRoot)
    {
        PluginCatalogBuilder builder = new PluginCatalogBuilder(new PluginHostOptions(new Version(1, 0), TrustFixture(pluginRoot)));
        await builder.AddPluginsFromDirectoryAsync(pluginRoot).ConfigureAwait(true);
        using PluginCatalog catalog = builder.Build();
        using JsonDocument settings = JsonDocument.Parse("{}");
        ExtensionContext context = new ExtensionContext(catalog, TimeProvider.System, _ => { });
        IProtocolAdapter adapter = catalog.Create<IProtocolAdapter>("fixture.echo", settings.RootElement, context);

        Assert.True(typeof(IProtocolAdapter).IsAssignableFrom(adapter.GetType()));
        Assert.Same(typeof(IProtocolAdapter).Assembly, adapter.GetType().GetInterfaces().Single(type => type.Name == nameof(IProtocolAdapter)).Assembly);
        Assert.NotSame(AssemblyLoadContext.Default, AssemblyLoadContext.GetLoadContext(adapter.GetType().Assembly));
        Assert.Equal("fixture.echo", Assert.Single(catalog.Describe<IProtocolAdapter>()).Id);
    }

    private static async Task LoadMissingDependencyAndAssert(string pluginRoot)
    {
        PluginCatalogBuilder builder = new PluginCatalogBuilder(new PluginHostOptions(new Version(1, 0), TrustFixture(pluginRoot)));
        PluginHostException exception = await Assert.ThrowsAsync<PluginHostException>(
            () => builder.AddPluginsFromDirectoryAsync(pluginRoot).AsTask()).ConfigureAwait(true);

        Assert.Equal("PLUGIN_DEPENDENCY_MISSING", exception.Diagnostic.Code);
        using PluginCatalog catalog = builder.Build();
        Assert.Empty(catalog.Plugins);
        Assert.Empty(catalog.Describe<IProtocolAdapter>());
    }

    private static void DeletePluginDirectory(string pluginRoot)
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        Directory.Delete(pluginRoot, recursive: true);
    }

    private static string CreatePluginDirectory(
        bool includeDependency,
        string minimumContractVersion = "1.0",
        string maximumContractVersion = "1.0",
        string pluginVersion = "1.0")
    {
        string root = Path.Combine(Path.GetTempPath(), "SimuKit.PluginHost.Tests", Guid.NewGuid().ToString("N"));
        string pluginDirectory = Path.Combine(root, "fixture.echo");
        Directory.CreateDirectory(pluginDirectory);
        string fixtureSource = Path.Combine(AppContext.BaseDirectory, "PluginFixture");
        foreach (string file in Directory.EnumerateFiles(fixtureSource))
        {
            if (!includeDependency && Path.GetFileName(file) == "SimuKit.PluginDependency.dll")
            {
                continue;
            }

            File.Copy(file, Path.Combine(pluginDirectory, Path.GetFileName(file)));
        }

        File.WriteAllText(Path.Combine(pluginDirectory, "plugin.json"), """
            {
              "$schema": "https://example.invalid/simukit/plugin.schema.json",
              "id": "fixture.echo",
              "version": "{{pluginVersion}}",
              "minimumContractVersion": "{{minimumContractVersion}}",
              "maximumContractVersion": "{{maximumContractVersion}}",
              "entryAssembly": "SimuKit.HostLoadPlugin.dll",
              "entryType": "SimuKit.HostLoadPlugin.FixturePlugin",
              "supportedPlatforms": [ "any" ],
              "externalDependencies": [],
              "capabilities": {}
            }
            """.Replace("{{minimumContractVersion}}", minimumContractVersion, StringComparison.Ordinal)
            .Replace("{{maximumContractVersion}}", maximumContractVersion, StringComparison.Ordinal)
            .Replace("{{pluginVersion}}", pluginVersion, StringComparison.Ordinal));
        return root;
    }

    private static string GetEngineAssemblyPath()
    {
        DirectoryInfo? directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "SimuKit.sln")))
        {
            directory = directory.Parent;
        }

        if (directory is null)
        {
            throw new DirectoryNotFoundException("Could not locate SimuKit.sln.");
        }

        return Path.Combine(directory.FullName, "src", "Core", "SimuKit.Engine", "bin", "Release", "net10.0", "SimuKit.Engine.dll");
    }
}
