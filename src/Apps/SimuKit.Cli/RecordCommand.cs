// -----------------------------------------------------------------------
//  <copyright file="RecordCommand.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Net;
using SimuKit.Recording;

namespace SimuKit.Cli;

internal sealed class RecordCommand
{
    public async Task<int> ExecuteAsync(CliInvocation invocation)
    {
        List<string> arguments = invocation.Arguments;
        string outputPath = CliArguments.RequirePositional(arguments, "capture path");
        string upstreamValue = CliArguments.TakeOption(arguments, "--upstream")
            ?? throw new CliCommandException(4, "CLI_USAGE", "Recording requires an explicit --upstream <ip:port>.");
        string listenValue = CliArguments.TakeOption(arguments, "--listen") ?? "127.0.0.1:0";
        bool includePayload = CliArguments.TakeFlag(arguments, "--include-payload");
        bool allowRemoteUpstream = CliArguments.TakeFlag(arguments, "--allow-remote-upstream");
        CliArguments.RequireNoArguments(arguments);

        IPEndPoint upstream = ParseEndpoint(upstreamValue, "upstream");
        IPEndPoint listen = ParseEndpoint(listenValue, "listener");
        FileStream capture = new(Path.GetFullPath(outputPath), FileMode.CreateNew, FileAccess.Write, FileShare.Read, 81920, FileOptions.Asynchronous);
        try
        {
            RecordingWriter writer = new(capture, new RecordingOptions(includePayload: includePayload));
            try
            {
                TcpRecordingProxy proxy = new(new TcpRecordingProxyOptions(listen.Address, listen.Port, upstream, allowRemoteUpstream), writer);
                try
                {
                    await proxy.StartAsync(invocation.CancellationToken).ConfigureAwait(false);
                    CliOutput.WriteReadiness(invocation, new
                    {
                        listener = proxy.LocalEndpoint.ToString(),
                        upstream = upstream.ToString(),
                        capture = Path.GetFullPath(outputPath),
                        payloadMode = includePayload ? "raw" : "sanitized"
                    }, $"Recording proxy listening on {proxy.LocalEndpoint}. Press Ctrl+C to finish the capture.");
                    await Task.Delay(Timeout.InfiniteTimeSpan, invocation.CancellationToken).ConfigureAwait(false);
                    return 0;
                }
                finally
                {
                    await proxy.DisposeAsync().ConfigureAwait(false);
                }
            }
            finally
            {
                await writer.DisposeAsync().ConfigureAwait(false);
            }
        }
        finally
        {
            await capture.DisposeAsync().ConfigureAwait(false);
        }
    }

    private static IPEndPoint ParseEndpoint(string value, string name)
    {
        if (!IPEndPoint.TryParse(value, out IPEndPoint? endpoint))
        {
            throw new CliCommandException(4, "CLI_ENDPOINT_INVALID", $"The {name} endpoint must be an IP address and port.");
        }

        return endpoint;
    }
}
