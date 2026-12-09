// -----------------------------------------------------------------------
//  <copyright file="ScenarioCommand.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using SimuKit.Defaults;
using SimuKit.Scenarios;
using SimuKit.Testing;

namespace SimuKit.Cli;

internal sealed class ScenarioCommand
{
    public async Task<int> ExecuteAsync(CliInvocation invocation)
    {
        List<string> arguments = invocation.Arguments;
        string action = CliArguments.RequirePositional(arguments, "scenario action");
        if (action != "run") throw new CliCommandException(4, "CLI_USAGE", "Scenario action must be run.");
        string scenarioPath = CliArguments.RequirePositional(arguments, "scenario path");
        string workspacePath = CliArguments.TakeOption(arguments, "--workspace")
            ?? throw new CliCommandException(4, "CLI_USAGE", "Scenario run requires --workspace <workspace.json>.");
        CliArguments.RequireNoArguments(arguments);

        string workspaceRoot = Path.GetDirectoryName(Path.GetFullPath(workspacePath))!;
        ScenarioLoadResult scenario = await new ScenarioDocumentLoader()
            .LoadFileAsync(scenarioPath, workspaceRoot, invocation.CancellationToken).ConfigureAwait(false);
        if (!scenario.IsValid)
        {
            throw new CliCommandException(2, "SCENARIO_INVALID", "Scenario validation failed.", scenario.Diagnostics);
        }

        using DefaultPluginSet plugins = CliRuntime.CreatePluginSet();
        SimuKitHostBuilder builder = SimuKitHost.CreateBuilder()
            .UseResolver(plugins.Catalog)
            .WithConfigurationOptions(CliRuntime.CreateConfigurationOptions(plugins.Catalog))
            .LoadWorkspace(workspacePath);
        SimuKitHost host = await builder.StartAsync(invocation.CancellationToken).ConfigureAwait(false);
        await using (host.ConfigureAwait(false))
        {
            ScenarioRunReport report = await new ScenarioRunner()
                .RunAsync(scenario.Definition!, host, invocation.CancellationToken).ConfigureAwait(false);
            CliOutput.WriteSuccess(invocation, $"Scenario {report.ScenarioId}: {report.Status} ({report.FailureCode ?? "no failure"}).", report);
            if (report.Status == ScenarioRunStatus.Succeeded) return 0;
            if (report.Status == ScenarioRunStatus.Cancelled) return 130;
            if (StringComparer.Ordinal.Equals(report.FailureCode, "SCENARIO_ASSERTION_FAILED")) return 5;
            return 4;
        }
    }
}
