// -----------------------------------------------------------------------
//  <copyright file="StudioSimulationController.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Collections.Immutable;
using System.Text.Json;
using SimuKit.Abstractions.Models;
using SimuKit.Abstractions.Plugins;
using SimuKit.Configuration;
using SimuKit.Engine;
using SimuKit.Testing;
using SimuKit.Scenarios;

namespace SimuKit.Studio.Core;

/// <summary>Runs real SimuKit sessions and projects their immutable snapshots for the UI.</summary>
public sealed class StudioSimulationController(IExtensionResolver resolver, IReadOnlyDictionary<Uri, JsonElement>? pluginSchemas = null)
    : IStudioSimulationController
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private SimuKitHost? _host;
    private ImmutableDictionary<string, ImmutableArray<string>> _eventsBySimulator = ImmutableDictionary<string, ImmutableArray<string>>.Empty;
    private ImmutableDictionary<string, ImmutableArray<StudioFaultSnapshot>> _declaredFaultsBySimulator = ImmutableDictionary<string, ImmutableArray<StudioFaultSnapshot>>.Empty;
    private ImmutableDictionary<string, ImmutableArray<StudioFaultSnapshot>> _faultsBySimulator = ImmutableDictionary<string, ImmutableArray<StudioFaultSnapshot>>.Empty;

    /// <inheritdoc />
    public Task<StudioSessionSnapshot> StartAsync(string workspacePath, CancellationToken cancellationToken = default) =>
        StartCoreAsync(workspacePath, null, cancellationToken);

    /// <inheritdoc />
    public Task<StudioSessionSnapshot> StartSimulatorSessionAsync(string workspacePath, string simulatorId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(simulatorId);
        return StartCoreAsync(workspacePath, [simulatorId], cancellationToken);
    }

    private async Task<StudioSessionSnapshot> StartCoreAsync(string workspacePath, IEnumerable<string>? initiallyStartedSimulatorIds, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(workspacePath);
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_host is not null) throw new InvalidOperationException("Stop the current session before starting another workspace.");
            ConfigurationLoadOptions options = new(Path.GetDirectoryName(Path.GetFullPath(workspacePath)),
                extensionResolver: resolver, pluginSettingsSchemas: pluginSchemas);
            ConfigurationLoadResult<WorkspaceConfiguration> validated = await new SimulationConfigurationLoader()
                .LoadWorkspaceAsync(workspacePath, options, cancellationToken).ConfigureAwait(false);
            if (!validated.IsValid) throw new SimuKitConfigurationException(validated.Diagnostics);
            _eventsBySimulator = validated.Value!.Simulators.ToImmutableDictionary(profile => profile.Definition.Id,
                profile => ReadIds(profile.SourceDocument, "events"), StringComparer.Ordinal);
            _faultsBySimulator = validated.Value.Simulators.ToImmutableDictionary(profile => profile.Definition.Id,
                profile => ReadFaults(profile.SourceDocument), StringComparer.Ordinal);
            _declaredFaultsBySimulator = _faultsBySimulator;

            SimuKitHostBuilder builder = SimuKitHost.CreateBuilder().UseResolver(resolver)
                .WithConfigurationOptions(options).LoadWorkspace(workspacePath);
            _host = await builder.StartAsync(initiallyStartedSimulatorIds, cancellationToken).ConfigureAwait(false);
            return CreateSnapshot(_host);
        }
        catch
        {
            _eventsBySimulator = ImmutableDictionary<string, ImmutableArray<string>>.Empty;
            _declaredFaultsBySimulator = ImmutableDictionary<string, ImmutableArray<StudioFaultSnapshot>>.Empty;
            _faultsBySimulator = ImmutableDictionary<string, ImmutableArray<StudioFaultSnapshot>>.Empty;
            throw;
        }
        finally { _gate.Release(); }
    }

    /// <inheritdoc />
    public async Task StopAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            SimuKitHost? host = _host;
            _host = null;
            if (host is not null) await host.DisposeAsync().ConfigureAwait(false);
            _eventsBySimulator = ImmutableDictionary<string, ImmutableArray<string>>.Empty;
            _declaredFaultsBySimulator = ImmutableDictionary<string, ImmutableArray<StudioFaultSnapshot>>.Empty;
            _faultsBySimulator = ImmutableDictionary<string, ImmutableArray<StudioFaultSnapshot>>.Empty;
        }
        finally { _gate.Release(); }
    }

    /// <inheritdoc />
    public StudioSessionSnapshot? GetSnapshot() => _host is null ? null : CreateSnapshot(_host);

    /// <inheritdoc />
    public async Task StartSimulatorAsync(string simulatorId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(simulatorId);
        SimuKitHost host = _host ?? throw new InvalidOperationException("Start the workspace session before starting an individual simulator.");
        await host.EngineSession.StartSimulatorAsync(simulatorId, cancellationToken).ConfigureAwait(false);
        _faultsBySimulator = _faultsBySimulator.SetItem(simulatorId, _declaredFaultsBySimulator.GetValueOrDefault(simulatorId, []));
    }

    /// <inheritdoc />
    public async Task StopSimulatorAsync(string simulatorId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(simulatorId);
        SimuKitHost host = _host ?? throw new InvalidOperationException("Start the workspace session before stopping an individual simulator.");
        await host.EngineSession.StopSimulatorAsync(simulatorId, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public bool ClearTraceHistory()
    {
        SimuKitHost? host = _host;
        if (host is null) return false;
        host.EngineSession.ClearTraceHistory();
        return true;
    }

    /// <inheritdoc />
    public async Task TriggerEventAsync(string simulatorId, string eventId, string parametersJson, CancellationToken cancellationToken = default)
    {
        using JsonDocument parameters = JsonDocument.Parse(parametersJson);
        if (parameters.RootElement.ValueKind != JsonValueKind.Object) throw new ArgumentException("Event parameters must be a JSON object.", nameof(parametersJson));
        await GetSimulator(simulatorId).TriggerEventAsync(eventId, parameters.RootElement, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task SetVariableAsync(string simulatorId, string name, string valueJson, CancellationToken cancellationToken = default)
    {
        using JsonDocument value = JsonDocument.Parse(valueJson);
        await GetSimulator(simulatorId).SetVariableAsync(name, value.RootElement, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task SetFaultAsync(string simulatorId, string faultId, bool enabled, CancellationToken cancellationToken = default)
    {
        await GetSimulator(simulatorId).SetFaultEnabledAsync(faultId, enabled, cancellationToken).ConfigureAwait(false);
        if (!_faultsBySimulator.TryGetValue(simulatorId, out ImmutableArray<StudioFaultSnapshot> faults))
            throw new InvalidOperationException($"Runtime fault snapshot for simulator '{simulatorId}' is unavailable.");
        int index = -1;
        for (int candidate = 0; candidate < faults.Length; candidate++)
            if (StringComparer.Ordinal.Equals(faults[candidate].Id, faultId)) { index = candidate; break; }
        if (index < 0) throw new InvalidOperationException($"Runtime fault '{faultId}' is not declared for simulator '{simulatorId}'.");
        ImmutableArray<StudioFaultSnapshot> updatedFaults = faults.SetItem(index, faults[index] with { Enabled = enabled });
        _faultsBySimulator = _faultsBySimulator.SetItem(simulatorId, updatedFaults);
        StudioSessionSnapshot snapshot = CreateSnapshot(_host!);
        bool projectedState = snapshot.Simulators.First(simulator => StringComparer.Ordinal.Equals(simulator.Id, simulatorId))
            .Faults.Any(fault => StringComparer.Ordinal.Equals(fault.Id, faultId) && fault.Enabled == enabled);
        if (!projectedState) throw new InvalidOperationException($"Runtime fault '{faultId}' state did not update in the session snapshot.");
    }

    /// <inheritdoc />
    public async Task ResetSimulatorAsync(string simulatorId, CancellationToken cancellationToken = default)
    {
        await GetSimulator(simulatorId).ResetAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<string> RunScenarioAsync(string scenarioPath, string workspaceRoot, CancellationToken cancellationToken = default)
    {
        SimuKitHost host = _host ?? throw new InvalidOperationException("Start a workspace before running a scenario.");
        ScenarioLoadResult loaded = await new ScenarioDocumentLoader().LoadFileAsync(scenarioPath, workspaceRoot, cancellationToken).ConfigureAwait(false);
        if (!loaded.IsValid) throw new InvalidDataException(string.Join(Environment.NewLine, loaded.Diagnostics.Select(item => $"{item.Code}: {item.Message}")));
        ScenarioRunReport report = await new ScenarioRunner().RunAsync(loaded.Definition!, host, cancellationToken).ConfigureAwait(false);
        return JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true });
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        await StopAsync().ConfigureAwait(false);
        _gate.Dispose();
    }

    private SimuKitTestSimulator GetSimulator(string simulatorId) =>
        (_host ?? throw new InvalidOperationException("Start a workspace before controlling simulators.")).GetSimulator(simulatorId);

    private StudioSessionSnapshot CreateSnapshot(SimuKitHost host)
    {
        StudioSimulatorSnapshot[] simulators = host.EngineSession.Simulators.Select(simulator =>
        {
            SimulatorSnapshot snapshot = simulator.Snapshot;
            SimulatorDefinition definition = host.EngineSession.Definition.Simulators.First(item => item.Id == simulator.Id);
            return new StudioSimulatorSnapshot(simulator.Id, definition.Name, simulator.IsRunning ? snapshot.State : "Stopped",
                simulator.IsRunning ? simulator.Endpoint.Address : string.Empty, snapshot.Variables,
                _eventsBySimulator.GetValueOrDefault(simulator.Id, []), _faultsBySimulator.GetValueOrDefault(simulator.Id, []), simulator.IsRunning);
        }).ToArray();
        EngineTraceSnapshot traceSnapshot = host.GetTraceSnapshot();
        StudioTraceSnapshot[] trace = traceSnapshot.Records.Select(record => new StudioTraceSnapshot(record.Sequence, record.Timestamp,
            record.SimulatorId, record.Kind, record.CorrelationId, record.PayloadLength ?? 0, record.Diagnostic?.Code)).ToArray();
        return new StudioSessionSnapshot(host.Id, host.EngineSession.Lifecycle.ToString(), simulators.ToImmutableArray(), trace.ToImmutableArray(),
            traceSnapshot.DroppedRecordCount > int.MaxValue ? int.MaxValue : (int)traceSnapshot.DroppedRecordCount);
    }

    private static ImmutableArray<string> ReadIds(JsonElement profile, string propertyName)
    {
        if (!profile.TryGetProperty(propertyName, out JsonElement values) || values.ValueKind != JsonValueKind.Array) return [];
        return values.EnumerateArray().Where(value => value.TryGetProperty("id", out _))
            .Select(value => value.GetProperty("id").GetString()!).ToImmutableArray();
    }

    private static ImmutableArray<StudioFaultSnapshot> ReadFaults(JsonElement profile)
    {
        if (!profile.TryGetProperty("faults", out JsonElement values) || values.ValueKind != JsonValueKind.Array) return [];
        return values.EnumerateArray().Where(value => value.TryGetProperty("id", out _))
            .Select(value => new StudioFaultSnapshot(value.GetProperty("id").GetString()!,
                value.TryGetProperty("enabled", out JsonElement enabled) && enabled.ValueKind == JsonValueKind.True)).ToImmutableArray();
    }
}
