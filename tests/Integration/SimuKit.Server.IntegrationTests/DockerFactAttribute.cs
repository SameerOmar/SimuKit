// -----------------------------------------------------------------------
//  <copyright file="DockerFactAttribute.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Diagnostics;
using Xunit;

namespace SimuKit.Server.IntegrationTests;

/// <summary>Runs a test only when the local Docker CLI can reach a Linux container daemon.</summary>
public sealed class DockerFactAttribute : FactAttribute
{
    /// <summary>Checks daemon availability during discovery and records a concrete skip reason when absent.</summary>
    public DockerFactAttribute()
    {
        if (!HasDockerDaemon())
            Skip = "Docker Linux container engine is unavailable; run the P18 container smoke on a Docker-enabled runner.";
    }

    private static bool HasDockerDaemon()
    {
        try
        {
            ProcessStartInfo startInfo = new("docker", ["info", "--format", "{{.ServerVersion}}"])
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
            using Process process = new() { StartInfo = startInfo };
            if (!process.Start()) return false;
            if (!process.WaitForExit(5000))
            {
                process.Kill(entireProcessTree: true);
                return false;
            }

            _ = process.StandardOutput.ReadToEnd();
            _ = process.StandardError.ReadToEnd();
            return process.ExitCode == 0;
        }
        catch (Exception exception) when (exception is System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
        {
            return false;
        }
    }
}
