// -----------------------------------------------------------------------
//  <copyright file="ScenarioRunner.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Collections.Immutable;
using System.Collections.Concurrent;
using SimuKit.Engine;
using SimuKit.Testing;

namespace SimuKit.Scenarios;

/// <summary>Validates and executes versioned scenarios against one ready test host.</summary>
public sealed class ScenarioRunner
{
    private readonly ScenarioActionRegistry _registry;
    private readonly TimeProvider _timeProvider;

    /// <summary>Creates a runner with built-in actions and system time.</summary>
    public ScenarioRunner() : this(ScenarioActionRegistry.CreateBuilder().Build(), TimeProvider.System)
    {
    }

    /// <summary>Creates a runner with an explicit action registry and clock.</summary>
    public ScenarioRunner(ScenarioActionRegistry registry, TimeProvider? timeProvider = null)
    {
        _registry = registry ?? throw new ArgumentNullException(nameof(registry));
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    /// <summary>Runs a previously schema-validated definition.</summary>
    public async ValueTask<ScenarioRunReport> RunAsync(ScenarioDefinition definition, SimuKitHost host, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(host);
        List<string> validation = ScenarioActionRegistryValidation.Validate(definition, _registry);
        if (validation.Count > 0)
        {
            throw new ArgumentException("Scenario preflight failed: " + string.Join("; ", validation), nameof(definition));
        }

        DateTimeOffset started = _timeProvider.GetUtcNow();
        long traceStart = host.GetTraceSnapshot().LatestSequence;
        ScenarioVariableScope variables = new ScenarioVariableScope(definition.Variables);
        ConcurrentQueue<ScenarioStepResult> results = new ConcurrentQueue<ScenarioStepResult>();
        using CancellationTokenSource deadline = new CancellationTokenSource(definition.Timeout, _timeProvider);
        using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, deadline.Token);
        ScenarioExecution execution = new ScenarioExecution(definition, _registry, host, variables, results, _timeProvider);
        ScenarioRunStatus status;
        string? failure = null;
        try
        {
            await execution.ExecuteStepsAsync(definition.Steps, "steps", variables, linked.Token).ConfigureAwait(false);
            status = ScenarioRunStatus.Succeeded;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            status = ScenarioRunStatus.Cancelled;
            failure = "SCENARIO_CANCELLED";
        }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested)
        {
            status = ScenarioRunStatus.TimedOut;
            failure = "SCENARIO_TIMEOUT";
        }
        catch (ScenarioExecutionException exception)
        {
            status = ScenarioRunStatus.Failed;
            failure = exception.Code;
        }

        EngineTraceSnapshot traceEnd = host.GetTraceSnapshot();
        return new ScenarioRunReport(definition.Id, status, started, _timeProvider.GetUtcNow(), results.OrderBy(result => result.Sequence).ToImmutableArray(), variables.Snapshot(), traceStart, traceEnd.LatestSequence, traceEnd.DroppedRecordCount, failure);
    }
}
