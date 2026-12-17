// -----------------------------------------------------------------------
//  <copyright file="RuntimeFaultCommandTests.cs" company="Excerya">
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Collections.Immutable;
using SimuKit.Studio.Core;
using SimuKit.Studio.ViewModels;
using SimuKit.Defaults;
using Xunit;

namespace SimuKit.Studio.Tests;

/// <summary>Verifies Studio runtime fault commands do not mutate persistent definitions.</summary>
public sealed class RuntimeFaultCommandTests
{
    /// <summary>Clear disables the active fault, keeps the saved definition, and shows only fault trace records.</summary>
    [Fact]
    public async Task ActivateAndClearRuntimeFaultPreserveDefinitionAndFilterHistory()
    {
        StudioFaultSnapshot declared = new("slow-payment", false);
        StudioTraceSnapshot faultRecord = new(1, DateTimeOffset.UtcNow, "payment-terminal", "FaultDelayed", null, 0, null);
        StudioTraceSnapshot ordinaryRecord = new(2, DateTimeOffset.UtcNow, "payment-terminal", "ResponseSent", null, 10, null);
        FakeSimulationController simulation = new(CreateSnapshot(declared, faultRecord, ordinaryRecord));
        using DefaultPluginSet plugins = DefaultPluginSet.Create();
        WorkspaceViewModel viewModel = new(null!, null!, simulation, null!, null!, new StudioProtocolPreviewService(plugins.Catalog, TimeProvider.System));
        WorkspaceProfileDocument profile = new("payment-terminal.json", "payment-terminal.json", """
            {"id":"payment-terminal","faults":[{"id":"slow-payment","enabled":false,"trigger":{"ruleId":"process-payment"},"action":{"plugin":"fault.delay","settings":{"durationMs":5000}}}]}
            """);
        viewModel.Profiles.Add(profile);
        viewModel.SelectedProfile = profile;
        StudioFaultDefinitionViewModel editableFault = Assert.Single(viewModel.FaultDefinitions);
        viewModel.Session = simulation.Snapshot;
        viewModel.SelectedSimulator = simulation.Snapshot.Simulators[0];
        viewModel.SelectedDashboardFaultDefinition = editableFault;
        string savedDefinition = viewModel.ProfileJson;

        Assert.True(viewModel.CanActivateSelectedDashboardFault);
        Assert.False(viewModel.CanClearSelectedDashboardFault);

        await viewModel.ActivateRuntimeFaultCommand.ExecuteAsync(editableFault);

        Assert.True(simulation.LastEnabled);
        Assert.False(viewModel.CanActivateSelectedDashboardFault);
        Assert.True(viewModel.CanClearSelectedDashboardFault);
        Assert.Equal(savedDefinition, viewModel.ProfileJson);
        Assert.Contains("saved profile definition was not changed", viewModel.Status, StringComparison.OrdinalIgnoreCase);

        await viewModel.ClearRuntimeFaultCommand.ExecuteAsync(editableFault);

        Assert.Equal(false, simulation.LastEnabled);
        Assert.True(viewModel.CanActivateSelectedDashboardFault);
        Assert.False(viewModel.CanClearSelectedDashboardFault);
        Assert.Equal("slow-payment", simulation.LastFaultId);
        Assert.Equal(savedDefinition, viewModel.ProfileJson);
        Assert.Contains("profile definition was retained", viewModel.Status, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("FaultDelayed", Assert.Single(viewModel.RuntimeFaultHistory).Kind);
        Assert.False(viewModel.SelectedSimulator!.Faults.Single().Enabled);
    }

    private static StudioSessionSnapshot CreateSnapshot(StudioFaultSnapshot fault, params StudioTraceSnapshot[] trace) =>
        new(Guid.NewGuid(), "Running",
            [new StudioSimulatorSnapshot("payment-terminal", "Payment Terminal", "Ready", "http://127.0.0.1:5000/",
                ImmutableDictionary<string, System.Text.Json.JsonElement>.Empty, [], [fault])], trace.ToImmutableArray(), 0);

    private sealed class FakeSimulationController(StudioSessionSnapshot snapshot) : IStudioSimulationController
    {
        public StudioSessionSnapshot Snapshot { get; private set; } = snapshot;
        public string? LastFaultId { get; private set; }
        public bool? LastEnabled { get; private set; }
        public bool ClearTraceHistory() => true;
        public Task<StudioSessionSnapshot> StartAsync(string workspacePath, CancellationToken cancellationToken = default) => Task.FromResult(Snapshot);
        public Task<StudioSessionSnapshot> StartSimulatorSessionAsync(string workspacePath, string simulatorId, CancellationToken cancellationToken = default) => Task.FromResult(Snapshot);
        public Task StopAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task StartSimulatorAsync(string simulatorId, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task StopSimulatorAsync(string simulatorId, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public StudioSessionSnapshot? GetSnapshot() => Snapshot;
        public Task TriggerEventAsync(string simulatorId, string eventId, string parametersJson, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task SetVariableAsync(string simulatorId, string name, string valueJson, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task SetFaultAsync(string simulatorId, string faultId, bool enabled, CancellationToken cancellationToken = default)
        {
            LastFaultId = faultId;
            LastEnabled = enabled;
            StudioSimulatorSnapshot Simulator = Snapshot.Simulators.Single(item => item.Id == simulatorId);
            ImmutableArray<StudioFaultSnapshot> updated = [.. Simulator.Faults.Select(item => item.Id == faultId ? item with { Enabled = enabled } : item)];
            Snapshot = Snapshot with { Simulators = [Simulator with { Faults = updated }] };
            return Task.CompletedTask;
        }
        public Task ResetSimulatorAsync(string simulatorId, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task<string> RunScenarioAsync(string scenarioPath, string workspaceRoot, CancellationToken cancellationToken = default) => Task.FromResult("{}");
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
