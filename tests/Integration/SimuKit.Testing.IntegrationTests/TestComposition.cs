// -----------------------------------------------------------------------
//  <copyright file="TestComposition.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using SimuKit.Abstractions.Plugins;
using SimuKit.Testing.Defaults;
using SimuKit.VirtualPort.Providers;

namespace SimuKit.Testing.IntegrationTests;

internal sealed class TestComposition : IDisposable
{
    private readonly string _root;
    private readonly string _workspacePath;
    private readonly bool _includeCash;

    private TestComposition(string root, string workspacePath, bool includeCash)
    {
        _root = root;
        _workspacePath = workspacePath;
        _includeCash = includeCash;
    }

    public string WorkspacePath => _workspacePath;
    public string PaymentProfilePath => Path.Combine(_root, "profiles", "payment-terminal.json");

    public SimuKitHostBuilder CreateBuilder(bool includeSerialLoom = false, SimuKit.Engine.SimulationEngineOptions? engineOptions = null)
    {
        IEnumerable<ISimulatorPlugin> additional = includeSerialLoom ? [new SerialLoomVirtualPortPlugin()] : [];
        SimuKitHostBuilder builder = SimuKitHost.CreateBuilder()
            .AddDefaultPlugins(additional)
            .LoadWorkspace(_workspacePath)
            .WithWorkspaceRoot(_root);
        if (_includeCash)
        {
            builder.ConfigureSimulator("cash-acceptor", Simulator => Simulator.SetVirtualPortProvider("virtualport.serialloom"));
        }

        if (engineOptions is not null)
        {
            builder.WithEngineOptions(engineOptions);
        }

        return builder;
    }

    public static TestComposition Create(bool includeCash = false)
    {
        string root = Path.Combine(Path.GetTempPath(), "simukit-testing-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        string profileDirectory = Path.Combine(root, "profiles");
        Directory.CreateDirectory(profileDirectory);
        string payment = FindRepoFile("profiles", "payment-terminal.json");
        File.Copy(payment, Path.Combine(profileDirectory, "payment-terminal.json"));
        string simulators = includeCash
            ? "[{\"profile\":\"profiles/cash-acceptor.json\"},{\"profile\":\"profiles/payment-terminal.json\"}]"
            : "[{\"profile\":\"profiles/payment-terminal.json\"}]";
        if (includeCash)
        {
            File.Copy(FindRepoFile("profiles", "cash-acceptor.json"), Path.Combine(profileDirectory, "cash-acceptor.json"));
        }

        string workspace = $$"""{"schemaVersion":"1.0","name":"P11 integration","plugins":{"loadExternalPlugins":false},"simulators":{{simulators}}}""";
        string workspacePath = Path.Combine(root, "simulator.json");
        File.WriteAllText(workspacePath, workspace);
        return new TestComposition(root, workspacePath, includeCash);
    }

    private static string FindRepoFile(params string[] segments)
    {
        return Path.Combine(FindRepoDirectory(segments[0]), Path.Combine(segments.Skip(1).ToArray()));
    }

    private static string FindRepoDirectory(string name)
    {
        for (DirectoryInfo? directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (Directory.Exists(Path.Combine(directory.FullName, name)) && File.Exists(Path.Combine(directory.FullName, "SimuKit.sln")))
            {
                return Path.Combine(directory.FullName, name);
            }
        }

        throw new DirectoryNotFoundException($"Could not locate repository directory '{name}'.");
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }
}
