// -----------------------------------------------------------------------
//  <copyright file="ValidateCommand.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using SimuKit.Configuration;

namespace SimuKit.Cli;

internal sealed class ValidateCommand
{
    public async Task<int> ExecuteAsync(CliInvocation invocation)
    {
        List<string> arguments = invocation.Arguments;
        string workspacePath = CliArguments.RequirePositional(arguments, "workspace path");
        CliArguments.RequireNoArguments(arguments);
        using SimuKit.Defaults.DefaultPluginSet plugins = CliRuntime.CreatePluginSet();
        SimulationConfigurationLoader loader = new();
        ConfigurationLoadResult<WorkspaceConfiguration> result = await loader.LoadWorkspaceAsync(
            workspacePath,
            CliRuntime.CreateConfigurationOptions(plugins.Catalog),
            invocation.CancellationToken).ConfigureAwait(false);
        if (!result.IsValid)
        {
            throw new CliCommandException(2, "CFG_INVALID", "Workspace validation failed.", result.Diagnostics);
        }

        object details = new { status = "valid", path = result.Value!.SourcePath, name = result.Value.Definition.Name, simulators = result.Value.Simulators.Length };
        CliOutput.WriteSuccess(invocation, $"Valid workspace '{result.Value.Definition.Name}' ({result.Value.Simulators.Length} simulators).", details);
        return 0;
    }
}
