// -----------------------------------------------------------------------
//  <copyright file="VirtualPortProvidersPlugin.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Collections.Immutable;
using System.Text.Json;
using SimuKit.Abstractions.Plugins;

namespace SimuKit.VirtualPort.Providers;

/// <summary>Opt-in composition plugin registering existing, SerialLoom, and socat virtual-port providers.</summary>
public sealed class VirtualPortProvidersPlugin : ISimulatorPlugin
{
    private static readonly Uri ExistingSchema = new("urn:simukit:settings:virtualport-existing:v1");
    private static readonly Uri SerialLoomSchema = new("urn:simukit:settings:virtualport-serialloom:v1");
    private static readonly Uri SocatSchema = new("urn:simukit:settings:virtualport-socat:v1");

    /// <inheritdoc />
    public PluginDescriptor Descriptor { get; } = new("simukit.virtualport.providers", new Version(1, 0), new Version(1, 0));

    /// <inheritdoc />
    public void Register(IPluginRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);
        ProviderPluginRegistration.RegisterExisting(registry);
        ProviderPluginRegistration.RegisterSerialLoom(registry);
        ProviderPluginRegistration.RegisterSocat(registry);
    }
}

/// <summary>Registers only the provider for externally provisioned serial endpoints.</summary>
public sealed class ExistingVirtualPortPlugin : ISimulatorPlugin
{
    /// <inheritdoc />
    public PluginDescriptor Descriptor { get; } = new("simukit.virtualport.existing", new Version(1, 0), new Version(1, 0));
    /// <inheritdoc />
    public void Register(IPluginRegistry registry)
    {
        ProviderPluginRegistration.RegisterExisting(registry);
    }
}

/// <summary>Registers only the opt-in Windows SerialLoom CLI provider.</summary>
public sealed class SerialLoomVirtualPortPlugin : ISimulatorPlugin
{
    /// <inheritdoc />
    public PluginDescriptor Descriptor { get; } = new("simukit.virtualport.serialloom", new Version(1, 0), new Version(1, 0));
    /// <inheritdoc />
    public void Register(IPluginRegistry registry)
    {
        ProviderPluginRegistration.RegisterSerialLoom(registry);
    }
}

/// <summary>Registers only the opt-in Unix socat PTY provider.</summary>
public sealed class SocatVirtualPortPlugin : ISimulatorPlugin
{
    /// <inheritdoc />
    public PluginDescriptor Descriptor { get; } = new("simukit.virtualport.socat", new Version(1, 0), new Version(1, 0));
    /// <inheritdoc />
    public void Register(IPluginRegistry registry)
    {
        ProviderPluginRegistration.RegisterSocat(registry);
    }
}

internal static class ProviderPluginRegistration
{
    private static readonly Uri ExistingSchema = new("urn:simukit:settings:virtualport-existing:v1");
    private static readonly Uri SerialLoomSchema = new("urn:simukit:settings:virtualport-serialloom:v1");
    private static readonly Uri SocatSchema = new("urn:simukit:settings:virtualport-socat:v1");

    public static void RegisterExisting(IPluginRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);
        registry.Register<IVirtualSerialPortProvider>("virtualport.existing", new ExistingFactory(),
            new ExtensionDescriptor(typeof(IVirtualSerialPortProvider), "virtualport.existing", "Existing serial endpoints", new Version(1, 0), ExistingSchema,
                ImmutableDictionary<string, string>.Empty.Add("existingEndpoints", "true")));
    }

    public static void RegisterSerialLoom(IPluginRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);
        registry.Register<IVirtualSerialPortProvider>("virtualport.serialloom", new SerialLoomFactory(),
            new ExtensionDescriptor(typeof(IVirtualSerialPortProvider), "virtualport.serialloom", "SerialLoom virtual pair", new Version(1, 0), SerialLoomSchema,
                ImmutableDictionary<string, string>.Empty.Add("dynamicAllocation", "true").Add("osVisible", "true").Add("parallelSessions", "true"), ImmutableArray.Create("windows")));
    }

    public static void RegisterSocat(IPluginRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);
        registry.Register<IVirtualSerialPortProvider>("virtualport.socat", new SocatFactory(),
            new ExtensionDescriptor(typeof(IVirtualSerialPortProvider), "virtualport.socat", "socat PTY pair", new Version(1, 0), SocatSchema,
                ImmutableDictionary<string, string>.Empty.Add("dynamicAllocation", "true").Add("osVisible", "true").Add("parallelSessions", "true"), ImmutableArray.Create("linux", "osx")));
    }

    private sealed class ExistingFactory : IVirtualSerialPortProviderFactory
    {
        public IVirtualSerialPortProvider Create(ExtensionContext context, JsonElement settings)
        {
            ProviderProcessSettings.RequireEmptyObject(settings, "virtualport.existing");
            return new ExistingVirtualSerialPortProvider(context.ReportDiagnostic);
        }
    }

    private sealed class SerialLoomFactory : IVirtualSerialPortProviderFactory
    {
        public IVirtualSerialPortProvider Create(ExtensionContext context, JsonElement settings)
        {
            return new SerialLoomVirtualSerialPortProvider(ProviderProcessSettings.ParseProcessSettings(settings, "virtualport.serialloom", allowPathDefault: true), context.TimeProvider, context.ReportDiagnostic);
        }
    }

    private sealed class SocatFactory : IVirtualSerialPortProviderFactory
    {
        public IVirtualSerialPortProvider Create(ExtensionContext context, JsonElement settings)
        {
            return new SocatVirtualSerialPortProvider(ProviderProcessSettings.ParseProcessSettings(settings, "virtualport.socat", allowPathDefault: false), context.TimeProvider, context.ReportDiagnostic);
        }
    }
}
