// -----------------------------------------------------------------------
//  <copyright file="PluginsCommand.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using SimuKit.Abstractions.Plugins;
using SimuKit.Configuration;

namespace SimuKit.Cli;

internal sealed class PluginsCommand
{
    public async Task<int> ExecuteAsync(CliInvocation invocation)
    {
        List<string> arguments = invocation.Arguments;
        string action = CliArguments.RequirePositional(arguments, "plugins action");
        if (action == "list")
        {
            CliArguments.RequireNoArguments(arguments);
            using SimuKit.Defaults.DefaultPluginSet plugins = CliRuntime.CreatePluginSet();
            object[] extensions = Describe(plugins.Catalog);
            object[] pluginDescriptors = plugins.Catalog.Plugins.Select(plugin => (object)new
            {
                plugin.Id,
                version = plugin.Version.ToString(),
                minimumContractVersion = plugin.MinimumContractVersion.ToString(),
                maximumContractVersion = plugin.MaximumContractVersion?.ToString()
            }).ToArray();
            CliOutput.WriteSuccess(invocation, $"{pluginDescriptors.Length} plugins and {extensions.Length} extensions are registered.", new { plugins = pluginDescriptors, extensions });
            return 0;
        }

        if (action != "validate") throw new CliCommandException(4, "CLI_USAGE", "Plugins action must be list or validate.");
        string manifestPath = CliArguments.RequirePositional(arguments, "manifest path");
        CliArguments.RequireNoArguments(arguments);
        ConfigurationLoadResult<PluginManifestConfiguration> result = await new SimulationConfigurationLoader()
            .LoadPluginManifestAsync(manifestPath, cancellationToken: invocation.CancellationToken).ConfigureAwait(false);
        if (!result.IsValid)
        {
            bool missingDependency = result.Diagnostics.Any(diagnostic => diagnostic.Code == "CFG_PLUGIN_ENTRY_MISSING");
            throw new CliCommandException(missingDependency ? 3 : 2, missingDependency ? "PLUGIN_ENTRY_MISSING" : "PLUGIN_MANIFEST_INVALID", "Plugin manifest validation failed.", result.Diagnostics);
        }

        PluginManifestConfiguration manifest = result.Value!;
        CliOutput.WriteSuccess(invocation, $"Plugin manifest '{manifest.Id}' is valid; its assembly was not loaded.", new
        {
            status = "valid",
            id = manifest.Id,
            version = manifest.Version.ToString(),
            entryAssembly = manifest.EntryAssemblyPath,
            entryType = manifest.EntryType,
            assemblyLoaded = false
        });
        return 0;
    }

    private static object[] Describe(IExtensionResolver resolver)
    {
        return new[]
        {
            (Name: "transport", Items: resolver.Describe<ITransportAdapter>()),
            (Name: "protocol", Items: resolver.Describe<IProtocolAdapter>()),
            (Name: "framing", Items: resolver.Describe<IFramingAdapter>()),
            (Name: "behavior", Items: resolver.Describe<ISimulatorBehaviorAdapter>()),
            (Name: "provider", Items: resolver.Describe<IVirtualSerialPortProvider>())
        }.SelectMany(group => group.Items.Select(item => (object)new
        {
            category = group.Name,
            item.Id,
            item.Name,
            version = item.Version.ToString(),
            settingsSchema = item.SettingsSchema?.ToString(),
            capabilities = item.Capabilities,
            platforms = item.SupportedPlatforms
        })).ToArray();
    }
}
