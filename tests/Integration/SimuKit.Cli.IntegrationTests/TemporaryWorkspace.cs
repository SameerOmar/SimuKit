// -----------------------------------------------------------------------
//  <copyright file="TemporaryWorkspace.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

namespace SimuKit.Cli.IntegrationTests;

internal sealed class TemporaryWorkspace : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "simukit-cli-tests-" + Guid.NewGuid().ToString("N"));

    public TemporaryWorkspace(bool valid = true)
    {
        Directory.CreateDirectory(_directory);
        WorkspacePath = Path.Combine(_directory, "workspace.json");
        File.WriteAllText(WorkspacePath, valid ? """{"schemaVersion":"1.0","name":"CLI process fixture","simulators":[]}""" : "{}");
    }

    public string WorkspacePath { get; }

    public string WriteScenario(string json)
    {
        string path = Path.Combine(_directory, "scenario.json");
        File.WriteAllText(path, json);
        return path;
    }

    public void Dispose()
    {
        try { Directory.Delete(_directory, recursive: true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
