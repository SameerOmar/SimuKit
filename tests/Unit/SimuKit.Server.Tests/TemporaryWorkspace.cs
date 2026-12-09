// -----------------------------------------------------------------------
//  <copyright file="TemporaryWorkspace.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

namespace SimuKit.Server.Tests;

internal sealed class TemporaryWorkspace : IDisposable
{
    public TemporaryWorkspace()
    {
        Root = Path.Combine(Path.GetTempPath(), "simukit-server-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Root);
        WorkspacePath = Path.Combine(Root, "workspace.json");
        File.WriteAllText(WorkspacePath, "{}");
    }

    public string Root { get; }

    public string WorkspacePath { get; }

    public void Dispose()
    {
        if (Directory.Exists(Root)) Directory.Delete(Root, recursive: true);
    }
}
