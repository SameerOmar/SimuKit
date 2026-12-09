// -----------------------------------------------------------------------
//  <copyright file="CliProcessTests.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using Xunit;

namespace SimuKit.Cli.IntegrationTests;

/// <summary>Verifies command exit contracts, readiness, assertion failures, and process cancellation.</summary>
public sealed class CliProcessTests
{
    /// <summary>Returns success for a valid workspace through the built CLI executable.</summary>
    [Fact]
    public async Task ValidateCommandReturnsSuccessForValidWorkspace()
    {
        using TemporaryWorkspace workspace = new();
        using Process process = StartCli("validate", workspace.WorkspacePath, "--json");
        string output = await process.StandardOutput.ReadToEndAsync();
        await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(20));
        Assert.Equal(0, process.ExitCode);
        Assert.Contains("\"status\": \"valid\"", output, StringComparison.Ordinal);
    }

    /// <summary>Uses exit 2 and structured diagnostics for invalid configuration.</summary>
    [Fact]
    public async Task ValidateCommandReturnsConfigurationError()
    {
        using TemporaryWorkspace workspace = new(valid: false);
        using Process process = StartCli("validate", workspace.WorkspacePath, "--json");
        string error = await process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(20));
        Assert.Equal(2, process.ExitCode);
        Assert.Contains("CFG_INVALID", error, StringComparison.Ordinal);
    }

    /// <summary>Uses exit 3 when a requested provider is not registered.</summary>
    [Fact]
    public async Task ProviderDoctorReturnsMissingDependencyExitCode()
    {
        using Process process = StartCli("providers", "doctor", "virtualport.missing", "--json");
        string error = await process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(20));
        Assert.Equal(3, process.ExitCode);
        Assert.Contains("PROVIDER_MISSING", error, StringComparison.Ordinal);
    }

    /// <summary>Uses exit 5 when a validated scenario assertion fails.</summary>
    [Fact]
    public async Task ScenarioCommandReturnsAssertionFailureExitCode()
    {
        using TemporaryWorkspace workspace = new();
        string scenarioPath = workspace.WriteScenario("""
            {"schemaVersion":"1.0","id":"assertion-failure","timeoutMs":1000,"stepBudget":10,"variables":{"answer":42},"steps":[{"id":"expected-zero","action":"assert","settings":{"kind":"variable","name":"answer","expected":0}}]}
            """);
        using Process process = StartCli("scenario", "run", scenarioPath, "--workspace", workspace.WorkspacePath, "--json");
        string output = await process.StandardOutput.ReadToEndAsync();
        string error = await process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(20));
        Assert.Equal(5, process.ExitCode);
        Assert.Contains("SCENARIO_ASSERTION_FAILED", output + error, StringComparison.Ordinal);
    }

    /// <summary>Publishes readiness and maps the process cancellation input to exit 130 after cleanup.</summary>
    [Fact]
    public async Task RunCommandStopsOnProcessInterrupt()
    {
        using TemporaryWorkspace workspace = new();
        using Process process = StartCli("run", workspace.WorkspacePath, "--stdin-cancel");
        string? readiness = await process.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(20));
        Assert.NotNull(readiness);
        Assert.StartsWith("SIMUKIT_READY ", readiness, StringComparison.Ordinal);
        await process.StandardInput.WriteAsync("\u0003");
        await process.StandardInput.FlushAsync();
        await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(20));
        Assert.Equal(130, process.ExitCode);
    }

    /// <summary>Runs the TCP recording proxy and replays its captured request through a second CLI process.</summary>
    [Fact]
    public async Task RecordAndReplayCommandsCaptureAndReturnRealLoopbackBytes()
    {
        string capturePath = Path.Combine(Path.GetTempPath(), "simukit-cli-record-" + Guid.NewGuid().ToString("N") + ".jsonl");
        using TcpListener upstream = new(IPAddress.Loopback, 0);
        upstream.Start();
        IPEndPoint upstreamEndpoint = (IPEndPoint)upstream.LocalEndpoint;
        Task upstreamTask = Task.Run(async () =>
        {
            using TcpClient accepted = await upstream.AcceptTcpClientAsync().ConfigureAwait(true);
            NetworkStream network = accepted.GetStream();
            byte[] request = new byte[4];
            await network.ReadExactlyAsync(request).ConfigureAwait(true);
            await network.WriteAsync("PONG"u8.ToArray()).ConfigureAwait(true);
        });

        Process? record = null;
        try
        {
            record = StartCli("record", capturePath, "--upstream", upstreamEndpoint.ToString(), "--listen", "127.0.0.1:0", "--include-payload", "--stdin-cancel", "--json");
            string? readiness = await record.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(20)).ConfigureAwait(true);
            Assert.NotNull(readiness);
            using JsonDocument readinessDocument = JsonDocument.Parse(readiness);
            string localEndpoint = readinessDocument.RootElement.GetProperty("readiness").GetProperty("listener").GetString()!;
            using (TcpClient client = new())
            {
                await client.ConnectAsync(IPEndPoint.Parse(localEndpoint)).ConfigureAwait(true);
                NetworkStream stream = client.GetStream();
                await stream.WriteAsync("PING"u8.ToArray()).ConfigureAwait(true);
                byte[] response = new byte[4];
                await stream.ReadExactlyAsync(response).AsTask().WaitAsync(TimeSpan.FromSeconds(10)).ConfigureAwait(true);
                Assert.Equal("PONG"u8.ToArray(), response);
            }

            await upstreamTask.WaitAsync(TimeSpan.FromSeconds(10)).ConfigureAwait(true);
            await record.StandardInput.WriteAsync("\u0003").ConfigureAwait(true);
            await record.StandardInput.FlushAsync().ConfigureAwait(true);
            await record.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(20)).ConfigureAwait(true);
            Assert.Equal(130, record.ExitCode);

            using Process replay = StartCli("replay", capturePath, "--request", "50494E47", "--json");
            string output = await replay.StandardOutput.ReadToEndAsync().ConfigureAwait(true);
            await replay.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(20)).ConfigureAwait(true);
            Assert.Equal(0, replay.ExitCode);
            Assert.Contains("\"responseHex\": \"504F4E47\"", output, StringComparison.Ordinal);
        }
        finally
        {
            if (record is { HasExited: false })
            {
                record.Kill(entireProcessTree: true);
                await record.WaitForExitAsync().ConfigureAwait(true);
            }
            record?.Dispose();
            upstream.Stop();
            try
            {
                if (File.Exists(capturePath)) File.Delete(capturePath);
            }
            catch (IOException) { }
        }
    }

    private static Process StartCli(params string[] arguments)
    {
        string root = FindRepositoryRoot();
        string configuration = new DirectoryInfo(AppContext.BaseDirectory).Parent!.Name;
        string cliAssembly = Path.Combine(root, "src", "Apps", "SimuKit.Cli", "bin", configuration, "net10.0", "SimuKit.Cli.dll");
        Assert.True(File.Exists(cliAssembly), $"CLI assembly was not built at {cliAssembly}.");
        ProcessStartInfo startInfo = new("dotnet")
        {
            WorkingDirectory = root,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = true,
            CreateNoWindow = true
        };
        startInfo.ArgumentList.Add(cliAssembly);
        foreach (string argument in arguments) startInfo.ArgumentList.Add(argument);
        Process process = new() { StartInfo = startInfo };
        Assert.True(process.Start());
        return process;
    }

    private static string FindRepositoryRoot()
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "SimuKit.sln"))) directory = directory.Parent;
        return directory?.FullName ?? throw new DirectoryNotFoundException("SimuKit repository root was not found from the test output directory.");
    }
}
