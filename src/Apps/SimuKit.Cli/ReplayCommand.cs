// -----------------------------------------------------------------------
//  <copyright file="ReplayCommand.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using SimuKit.Recording;

namespace SimuKit.Cli;

internal sealed class ReplayCommand
{
    public async Task<int> ExecuteAsync(CliInvocation invocation)
    {
        List<string> arguments = invocation.Arguments;
        string capturePath = CliArguments.RequirePositional(arguments, "capture path");
        string requestHex = CliArguments.TakeOption(arguments, "--request")
            ?? throw new CliCommandException(4, "CLI_USAGE", "Replay requires --request <hex-bytes>.");
        string? connectionId = CliArguments.TakeOption(arguments, "--connection");
        string matchValue = CliArguments.TakeOption(arguments, "--match") ?? "exact";
        CliArguments.RequireNoArguments(arguments);
        ReplayMatchMode mode = matchValue switch
        {
            "exact" => ReplayMatchMode.ExactSequence,
            "request" => ReplayMatchMode.RequestMatched,
            _ => throw new CliCommandException(4, "CLI_USAGE", "Replay match mode must be exact or request.")
        };

        FileStream stream = new(Path.GetFullPath(capturePath), FileMode.Open, FileAccess.Read, FileShare.Read, 81920, FileOptions.Asynchronous | FileOptions.SequentialScan);
        RecordingLoadResult loaded;
        try
        {
            loaded = await RecordingReader.LoadAsync(stream, cancellationToken: invocation.CancellationToken).ConfigureAwait(false);
        }
        finally
        {
            await stream.DisposeAsync().ConfigureAwait(false);
        }
        if (!loaded.IsValid)
        {
            throw new CliCommandException(2, "CAPTURE_INVALID", "Recording validation failed.", loaded.Diagnostics);
        }

        RecordingDocument document = loaded.Document!;
        connectionId ??= document.Records.FirstOrDefault()?.ConnectionId;
        if (string.IsNullOrWhiteSpace(connectionId))
        {
            throw new CliCommandException(4, "REPLAY_EXCHANGE_MISSING", "Capture contains no replayable connections.");
        }

        byte[] request;
        try
        {
            request = Convert.FromHexString(string.Concat(requestHex.Where(character => !char.IsWhiteSpace(character))));
        }
        catch (FormatException)
        {
            throw new CliCommandException(4, "CLI_HEX_INVALID", "Replay request must contain complete hexadecimal byte pairs.");
        }

        try
        {
            ReplaySession replay = new(document, connectionId, mode);
            ReadOnlyMemory<byte> response = await replay.ExchangeAsync(request, invocation.CancellationToken).ConfigureAwait(false);
            object result = new { connectionId, requestHex = Convert.ToHexString(request), responseHex = Convert.ToHexString(response.Span), responseLength = response.Length };
            CliOutput.WriteSuccess(invocation, $"Replayed {request.Length} request bytes and returned {response.Length} response bytes.", result);
            return 0;
        }
        catch (RecordingException exception)
        {
            throw new CliCommandException(4, exception.Code, exception.Message);
        }
    }
}
