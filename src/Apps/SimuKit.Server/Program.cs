// -----------------------------------------------------------------------
//  <copyright file="Program.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

namespace SimuKit.Server;

internal static class Program
{
    private static async Task Main(string[] args)
    {
        WebApplication application = SimuKitServerApplication.Build(args);
        await application.RunAsync().ConfigureAwait(false);
    }
}
