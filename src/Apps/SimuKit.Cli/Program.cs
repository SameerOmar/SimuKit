// -----------------------------------------------------------------------
//  <copyright file="Program.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

namespace SimuKit.Cli;

internal static class Program
{
    private static async Task<int> Main(string[] args)
    {
        return await new CliApplication().RunAsync(args).ConfigureAwait(false);
    }
}
