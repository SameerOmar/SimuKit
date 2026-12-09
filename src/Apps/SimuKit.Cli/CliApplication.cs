// -----------------------------------------------------------------------
//  <copyright file="CliApplication.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using SimuKit.Engine;
using SimuKit.Testing;

namespace SimuKit.Cli;

internal sealed class CliApplication
{
    public async Task<int> RunAsync(string[] args)
    {
        List<string> arguments = args.ToList();
        bool jsonOutput = arguments.Remove("--json");
        bool stdinCancellation = arguments.Remove("--stdin-cancel");
        using CancellationTokenSource cancellation = new();
        ConsoleCancelEventHandler cancelHandler = (_, eventArgs) =>
        {
            eventArgs.Cancel = true;
            cancellation.Cancel();
        };
        Console.CancelKeyPress += cancelHandler;
        CliInvocation invocation = new(arguments, jsonOutput, stdinCancellation, cancellation.Token, cancellation.Cancel);
        bool supportsStdinCancellation = arguments.FirstOrDefault() is "run" or "record";
        Task? stdinTask = stdinCancellation && supportsStdinCancellation && Console.IsInputRedirected
            ? ReadStdinCancellationAsync(invocation)
            : null;
        try
        {
            return await DispatchAsync(invocation).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            CliOutput.WriteError(invocation, "CLI_INTERRUPTED", "Operation interrupted; acquired resources were stopped and disposed.");
            return 130;
        }
        catch (CliCommandException exception)
        {
            CliOutput.WriteError(invocation, exception.Code, exception.Message, exception.Details);
            return exception.ExitCode;
        }
        catch (SimuKitConfigurationException exception)
        {
            CliOutput.WriteError(invocation, "CFG_INVALID", "Configuration validation failed.", exception.Diagnostics);
            return 2;
        }
        catch (SimulationEngineException exception)
        {
            CliOutput.WriteError(invocation, exception.Code, "Simulation startup or runtime failed.", exception.Diagnostics);
            return 4;
        }
        catch (Exception)
        {
            CliOutput.WriteError(invocation, "CLI_FAILURE", "The command could not complete. Check the command inputs and local diagnostics.");
            return 4;
        }
        finally
        {
            Console.CancelKeyPress -= cancelHandler;
            if (stdinTask is not null)
            {
                _ = stdinTask;
            }
        }
    }

    private static async Task<int> DispatchAsync(CliInvocation invocation)
    {
        List<string> arguments = invocation.Arguments;
        if (arguments.Count == 0 || arguments[0] is "--help" or "-h" or "help")
        {
            Console.Out.WriteLine(CliHelp.Text);
            return 0;
        }

        string command = arguments[0];
        arguments.RemoveAt(0);
        return command switch
        {
            "validate" => await new ValidateCommand().ExecuteAsync(invocation).ConfigureAwait(false),
            "run" => await new RunCommand().ExecuteAsync(invocation).ConfigureAwait(false),
            "plugins" => await new PluginsCommand().ExecuteAsync(invocation).ConfigureAwait(false),
            "providers" => await new ProvidersCommand().ExecuteAsync(invocation).ConfigureAwait(false),
            "scenario" => await new ScenarioCommand().ExecuteAsync(invocation).ConfigureAwait(false),
            "record" => await new RecordCommand().ExecuteAsync(invocation).ConfigureAwait(false),
            "replay" => await new ReplayCommand().ExecuteAsync(invocation).ConfigureAwait(false),
            _ => throw new CliCommandException(4, "CLI_USAGE", $"Unknown command '{command}'.")
        };
    }

    private static async Task ReadStdinCancellationAsync(CliInvocation invocation)
    {
        Stream input = Console.OpenStandardInput();
        byte[] buffer = new byte[64];
        while (!invocation.CancellationToken.IsCancellationRequested)
        {
            int count;
            try
            {
                count = await input.ReadAsync(buffer, invocation.CancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (IOException)
            {
                return;
            }

            if (count == 0 || buffer.AsSpan(0, count).Contains((byte)0x03))
            {
                if (count > 0) invocation.Cancel();
                return;
            }
        }
    }
}
