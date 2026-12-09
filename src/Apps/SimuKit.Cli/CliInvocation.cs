// -----------------------------------------------------------------------
//  <copyright file="CliInvocation.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

namespace SimuKit.Cli;

internal sealed class CliInvocation
{
    public CliInvocation(List<string> arguments, bool jsonOutput, bool stdinCancellation, CancellationToken cancellationToken, Action cancel)
    {
        Arguments = arguments;
        JsonOutput = jsonOutput;
        StdinCancellation = stdinCancellation;
        CancellationToken = cancellationToken;
        Cancel = cancel;
    }

    public List<string> Arguments { get; }

    public bool JsonOutput { get; }

    public bool StdinCancellation { get; }

    public CancellationToken CancellationToken { get; }

    public Action Cancel { get; }
}
