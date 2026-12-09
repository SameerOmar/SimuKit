// -----------------------------------------------------------------------
//  <copyright file="StagingRegistry.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using SimuKit.Abstractions.Plugins;

namespace SimuKit.PluginHost;

internal sealed class StagingRegistry : IPluginRegistry
{
    private readonly string _pluginId;
    private readonly string? _file;
    private readonly List<StagedRegistration> _registrations = [];

    public StagingRegistry(string pluginId, string? file)
    {
        _pluginId = pluginId;
        _file = file;
    }

    public IReadOnlyList<StagedRegistration> Registrations => _registrations;

    public void Register<TContract>(string id, IExtensionFactory<TContract> factory, ExtensionDescriptor descriptor)
        where TContract : class
    {
        try
        {
            PluginIdValidator.Validate(id, _file);
            ArgumentNullException.ThrowIfNull(factory);
            ArgumentNullException.ThrowIfNull(descriptor);
            if (descriptor.ContractType != typeof(TContract) || !StringComparer.Ordinal.Equals(descriptor.Id, id))
            {
                throw new PluginHostException("PLUGIN_EXTENSION_DESCRIPTOR_MISMATCH", "Extension descriptor contract type and ID must match the registration.", _pluginId, _file);
            }

            if (descriptor.Version.Major < 0)
            {
                throw new PluginHostException("PLUGIN_EXTENSION_VERSION_INVALID", "Extension version is invalid.", _pluginId, _file);
            }

            _registrations.Add(new StagedRegistration(typeof(TContract), id, factory, descriptor));
        }
        catch (PluginHostException)
        {
            throw;
        }
        catch (Exception exception) when (exception is ArgumentException or ArgumentNullException)
        {
            throw new PluginHostException("PLUGIN_REGISTRATION_INVALID", "Plugin supplied an invalid extension registration.", _pluginId, _file, exception);
        }
    }
}

internal sealed record StagedRegistration(Type ContractType, string Id, object Factory, ExtensionDescriptor Descriptor);

internal sealed record ExtensionKey(Type ContractType, string Id);
