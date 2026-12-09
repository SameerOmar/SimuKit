// -----------------------------------------------------------------------
//  <copyright file="DockerContainerSmokeTests.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Diagnostics;
using System.ComponentModel;
using Xunit;

namespace SimuKit.Server.IntegrationTests;

/// <summary>Builds and exercises the server image when a Docker daemon is available.</summary>
public sealed class DockerContainerSmokeTests
{
    /// <summary>Builds the Docker image and starts a session through its authenticated TLS control plane.</summary>
    [DockerFact]
    public async Task PublishedContainerServesAuthenticatedManagementApi()
    {
        string root = FindRepositoryRoot();
        int port = GetAvailablePort();
        (int ExitCode, string Output) result = await RunAsync("pwsh", ["-NoProfile", "-File", Path.Combine(root, "eng", "test-server-container.ps1"), "-Port", port.ToString(System.Globalization.CultureInfo.InvariantCulture)], root, TimeSpan.FromMinutes(5)).ConfigureAwait(true);
        Assert.Equal(0, result.ExitCode);
        Assert.Contains("container API smoke passed", result.Output, StringComparison.OrdinalIgnoreCase);
    }

    private static async Task<(int ExitCode, string Output)> RunAsync(string fileName, IReadOnlyList<string> arguments, string workingDirectory, TimeSpan timeout)
    {
        ProcessStartInfo startInfo = new(fileName) { WorkingDirectory = workingDirectory, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
        foreach (string argument in arguments) startInfo.ArgumentList.Add(argument);
        using Process process = new() { StartInfo = startInfo };
        if (!process.Start()) throw new InvalidOperationException($"Could not start {fileName}.");
        Task<string> output = process.StandardOutput.ReadToEndAsync();
        Task<string> error = process.StandardError.ReadToEndAsync();
        using CancellationTokenSource cancellation = new(timeout);
        await process.WaitForExitAsync(cancellation.Token).ConfigureAwait(false);
        return (process.ExitCode, (await output.ConfigureAwait(false)) + (await error.ConfigureAwait(false)));
    }

    private static string FindRepositoryRoot()
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "SimuKit.sln"))) directory = directory.Parent;
        return directory?.FullName ?? throw new DirectoryNotFoundException("SimuKit repository root was not found from the integration test output directory.");
    }

    private static int GetAvailablePort()
    {
        using System.Net.Sockets.TcpListener listener = new(System.Net.IPAddress.Loopback, 0);
        listener.Start();
        return ((System.Net.IPEndPoint)listener.LocalEndpoint).Port;
    }
}
