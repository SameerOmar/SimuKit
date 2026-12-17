// -----------------------------------------------------------------------
//  <copyright file="RunCommand.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using SimuKit.Engine;
using SimuKit.Testing;

namespace SimuKit.Cli;

internal sealed class RunCommand
{
    public async Task<int> ExecuteAsync(CliInvocation invocation)
    {
        List<string> arguments = invocation.Arguments;
        string workspacePath = CliArguments.RequirePositional(arguments, "workspace path");
        CliArguments.RequireNoArguments(arguments);
        using SimuKit.Defaults.DefaultPluginSet plugins = CliRuntime.CreatePluginSet();
        SimuKitHostBuilder builder = SimuKitHost.CreateBuilder()
            .UseResolver(plugins.Catalog)
            .WithConfigurationOptions(CliRuntime.CreateConfigurationOptions(plugins.Catalog))
            .LoadWorkspace(workspacePath);
        SimuKitHost host = await builder.StartAsync(invocation.CancellationToken).ConfigureAwait(false);
        await using (host.ConfigureAwait(false))
        {
            object endpoints = host.EngineSession.Simulators.Select(simulator => new
            {
                simulatorId = simulator.Id,
                kind = simulator.Endpoint.Kind,
                address = simulator.Endpoint.Address,
                metadata = simulator.Endpoint.Metadata
            }).ToArray();
            CliOutput.WriteReadiness(invocation,
                new { sessionId = host.Id, lifecycle = host.EngineSession.Lifecycle.ToString(), endpoints },
                $"Session {host.Id} is ready. Press Ctrl+C to stop.");
            await WaitForSessionAsync(host, invocation.CancellationToken).ConfigureAwait(false);
        }

        return 0;
    }

    private static async Task WaitForSessionAsync(SimuKitHost host, CancellationToken cancellationToken)
    {
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (host.EngineSession.Lifecycle == SimulationLifecycle.Faulted)
            {
                throw new SimulationEngineException("SESSION_FAULTED", "Simulation session entered the faulted lifecycle.", host.Diagnostics);
            }

            await Task.Delay(TimeSpan.FromMilliseconds(250), cancellationToken).ConfigureAwait(false);
        }
    }
}
