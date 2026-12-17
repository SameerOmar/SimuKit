// -----------------------------------------------------------------------
//  <copyright file="PluginCatalogTests.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Text.Json;
using SimuKit.Abstractions.Plugins;
using Xunit;

namespace SimuKit.PluginHost.Tests;

/// <summary>Verifies frozen registration and per-use factory scoping.</summary>
public sealed class PluginCatalogTests
{
    /// <summary>Build freezes registration and resolves a new extension for each use.</summary>
    [Fact]
    public void CatalogFreezesAndCreatesFreshExtensionInstances()
    {
        PluginCatalogBuilder builder = new PluginCatalogBuilder(new PluginHostOptions(new Version(2, 0)));
        builder.AddPlugin(new ProbePlugin("fixture.probe", "probe"));
        using PluginCatalog catalog = builder.Build();

        using JsonDocument settingsDocument = JsonDocument.Parse("{}");
        ExtensionContext context = new ExtensionContext(catalog, TimeProvider.System, _ => { });
        IProbe first = catalog.Create<IProbe>("probe", settingsDocument.RootElement, context);
        IProbe second = catalog.Create<IProbe>("probe", settingsDocument.RootElement, context);

        Assert.NotSame(first, second);
        Assert.Single(catalog.Describe<IProbe>());
        Assert.Throws<InvalidOperationException>(() => builder.AddPlugin(new ProbePlugin("fixture.late", "late")));
    }

    /// <summary>Rejects duplicate contract and extension ID pairs atomically.</summary>
    [Fact]
    public void DuplicateExtensionRegistrationIsRejectedWithoutCommittingTheDuplicate()
    {
        PluginCatalogBuilder builder = new PluginCatalogBuilder(new PluginHostOptions(new Version(2, 0)));
        builder.AddPlugin(new ProbePlugin("fixture.first", "shared.extension"));

        PluginHostException exception = Assert.Throws<PluginHostException>(() =>
            builder.AddPlugin(new ProbePlugin("fixture.second", "shared.extension")));

        Assert.Equal("PLUGIN_EXTENSION_DUPLICATE", exception.Diagnostic.Code);
        using PluginCatalog catalog = builder.Build();
        Assert.Single(catalog.Plugins);
        Assert.Single(catalog.Describe<IProbe>());
    }

    /// <summary>Rejects repeated plugin identity even when extension IDs differ.</summary>
    [Fact]
    public void DuplicatePluginIdIsRejected()
    {
        PluginCatalogBuilder builder = new PluginCatalogBuilder(new PluginHostOptions(new Version(2, 0)));
        builder.AddPlugin(new ProbePlugin("fixture.same", "first.extension"));

        PluginHostException exception = Assert.Throws<PluginHostException>(() =>
            builder.AddPlugin(new ProbePlugin("fixture.same", "second.extension")));

        Assert.Equal("PLUGIN_DUPLICATE", exception.Diagnostic.Code);
        using PluginCatalog catalog = builder.Build();
        Assert.Single(catalog.Plugins);
    }

    /// <summary>Discards staged registrations when plugin registration throws.</summary>
    [Fact]
    public void RegistrationFailureDiscardsAllEntriesFromThatPlugin()
    {
        PluginCatalogBuilder builder = new PluginCatalogBuilder(new PluginHostOptions(new Version(2, 0)));
        PluginHostException exception = Assert.Throws<PluginHostException>(() => builder.AddPlugin(new FailingPlugin()));

        Assert.Equal("PLUGIN_REGISTER_FAILED", exception.Diagnostic.Code);
        using PluginCatalog catalog = builder.Build();
        Assert.Empty(catalog.Plugins);
        Assert.Empty(catalog.Describe<IProbe>());
    }

    /// <summary>Rejects incompatible plugins before invoking their registration callback.</summary>
    [Fact]
    public void UnboundedCrossMajorStaticPluginIsRejectedBeforeRegistration()
    {
        PluginCatalogBuilder builder = new PluginCatalogBuilder(new PluginHostOptions(new Version(2, 0)));
        PluginHostException exception = Assert.Throws<PluginHostException>(() =>
            builder.AddPlugin(new ProbePlugin("fixture.newer", "newer", minimumContract: new Version(1, 0))));

        Assert.Equal("PLUGIN_VERSION_INCOMPATIBLE", exception.Diagnostic.Code);
    }

    private interface IProbe
    {
    }

    private sealed class Probe : IProbe
    {
    }

    private sealed class ProbeFactory : IExtensionFactory<IProbe>
    {
        public IProbe Create(ExtensionContext context, JsonElement settings)
        {
            _ = context.TimeProvider;
            _ = settings.ValueKind;
            return new Probe();
        }
    }

    private sealed class ProbePlugin : ISimulatorPlugin
    {
        private readonly string _extensionId;

        public ProbePlugin(string id, string extensionId, Version? minimumContract = null)
        {
            _extensionId = extensionId;
            Descriptor = new PluginDescriptor(id, new Version(1, 0), minimumContract ?? new Version(2, 0));
        }

        public PluginDescriptor Descriptor
        {
            get;
        }

        public void Register(IPluginRegistry registry)
        {
            registry.Register<IProbe>(_extensionId, new ProbeFactory(), new ExtensionDescriptor(typeof(IProbe), _extensionId, "Probe", new Version(1, 0)));
        }
    }

    private sealed class FailingPlugin : ISimulatorPlugin
    {
        public PluginDescriptor Descriptor { get; } = new("fixture.failure", new Version(1, 0), new Version(2, 0));

        public void Register(IPluginRegistry registry)
        {
            registry.Register<IProbe>("staged.probe", new ProbeFactory(), new ExtensionDescriptor(typeof(IProbe), "staged.probe", "Probe", new Version(1, 0)));
            throw new InvalidOperationException("intentional test failure");
        }
    }
}
