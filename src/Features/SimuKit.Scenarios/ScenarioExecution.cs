// -----------------------------------------------------------------------
//  <copyright file="ScenarioExecution.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Text.Json;
using System.Collections.Concurrent;
using SimuKit.Testing;

namespace SimuKit.Scenarios;

internal sealed class ScenarioExecution
{
    private readonly ScenarioDefinition _definition;
    private readonly ScenarioActionRegistry _registry;
    private readonly ScenarioActionContext _context;
    private readonly ConcurrentQueue<ScenarioStepResult> _results;
    private readonly TimeProvider _timeProvider;
    private int _stepCount;
    private int _sequence;

    public ScenarioExecution(ScenarioDefinition definition, ScenarioActionRegistry registry, SimuKitHost host, ScenarioVariableScope variables, ConcurrentQueue<ScenarioStepResult> results, TimeProvider timeProvider)
    {
        _definition = definition;
        _registry = registry;
        _context = new ScenarioActionContext(host, definition.Id, variables, timeProvider);
        _results = results;
        _timeProvider = timeProvider;
    }

    public async Task ExecuteStepsAsync(IReadOnlyList<ScenarioStep> steps, string prefix, ScenarioVariableScope variables, CancellationToken cancellationToken)
    {
        foreach (ScenarioStep step in steps)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await ExecuteStepAsync(step, prefix + "/" + step.Id, variables, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task ExecuteStepAsync(ScenarioStep step, string path, ScenarioVariableScope variables, CancellationToken cancellationToken)
    {
        int sequence = Interlocked.Increment(ref _sequence);
        if (Interlocked.Increment(ref _stepCount) > _definition.StepBudget)
        {
            throw new ScenarioExecutionException("SCENARIO_STEP_BUDGET_EXCEEDED");
        }

        DateTimeOffset started = _timeProvider.GetUtcNow();
        ScenarioStepStatus status = ScenarioStepStatus.Succeeded;
        string? failure = null;
        try
        {
            if (!ConditionMatches(step.Condition, variables))
            {
                status = ScenarioStepStatus.Skipped;
                return;
            }

            using CancellationTokenSource? timeout = step.Timeout is TimeSpan duration ? new CancellationTokenSource(duration, _timeProvider) : null;
            using CancellationTokenSource? linked = timeout is null ? null : CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
            CancellationToken stepToken = linked?.Token ?? cancellationToken;
            if (step.ActionId == ScenarioActionIds.Loop)
            {
                int iterations = step.Settings.GetProperty("iterations").GetInt32();
                IReadOnlyList<ScenarioStep> nested = ScenarioStepParser.ParseArray(step.Settings.GetProperty("steps"));
                for (int index = 0; index < iterations; index++)
                {
                    await ExecuteStepsAsync(nested, path + "/iteration/" + index, variables, stepToken).ConfigureAwait(false);
                }
            }
            else if (step.ActionId == ScenarioActionIds.Parallel)
            {
                await ExecuteParallelAsync(step, path, variables, stepToken).ConfigureAwait(false);
            }
            else
            {
                if (!_registry.TryGet(step.ActionId, out IScenarioAction? action))
                {
                    throw new ScenarioExecutionException("SCENARIO_ACTION_UNKNOWN");
                }

                ScenarioActionContext actionContext = ReferenceEquals(variables, _context.Variables)
                    ? _context
                    : new ScenarioActionContext(_context.Host, _context.ScenarioId, variables, _timeProvider);
                await action!.ExecuteAsync(actionContext, step.Settings, stepToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            status = ScenarioStepStatus.TimedOut;
            failure = "SCENARIO_STEP_TIMEOUT";
            throw new ScenarioExecutionException(failure);
        }
        catch (OperationCanceledException)
        {
            status = ScenarioStepStatus.Cancelled;
            failure = "SCENARIO_INTERRUPTED";
            throw;
        }
        catch (ScenarioActionFailedException exception)
        {
            status = ScenarioStepStatus.Failed;
            failure = exception.Code;
            throw new ScenarioExecutionException(failure);
        }
        catch (ScenarioExecutionException exception)
        {
            status = ScenarioStepStatus.Failed;
            failure = exception.Code;
            throw;
        }
        catch (Exception exception) when (exception is not OperationCanceledException and not ScenarioExecutionException)
        {
            status = ScenarioStepStatus.Failed;
            failure = "SCENARIO_ACTION_FAILED";
            throw new ScenarioExecutionException(failure);
        }
        finally
        {
            _results.Enqueue(new ScenarioStepResult(sequence, path, step.Id, step.ActionId, status, started, _timeProvider.GetUtcNow(), failure));
        }
    }

    private async Task ExecuteParallelAsync(ScenarioStep step, string path, ScenarioVariableScope parent, CancellationToken cancellationToken)
    {
        JsonElement branches = step.Settings.GetProperty("branches");
        using CancellationTokenSource failFast = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        List<ScenarioVariableScope> scopes = [];
        List<Task> tasks = [];
        int branchIndex = 0;
        foreach (JsonElement branch in branches.EnumerateArray())
        {
            ScenarioVariableScope scope = parent.Clone();
            scopes.Add(scope);
            IReadOnlyList<ScenarioStep> steps = ScenarioStepParser.ParseArray(branch);
            int capturedIndex = branchIndex++;
            tasks.Add(Task.Run(async () =>
            {
                try
                {
                    foreach (ScenarioStep child in steps)
                    {
                        await ExecuteStepAsync(child, path + "/branch/" + capturedIndex + "/" + child.Id, scope, failFast.Token).ConfigureAwait(false);
                    }
                }
                catch
                {
                    failFast.Cancel();
                    throw;
                }
            }, CancellationToken.None));
        }

        await Task.WhenAll(tasks).ConfigureAwait(false);
        if (step.Settings.TryGetProperty("merge", out JsonElement merge) && merge.GetString() == "lastWriterWins")
        {
            IReadOnlyDictionary<string, JsonElement> originalValues = parent.Snapshot();
            foreach (ScenarioVariableScope scope in scopes)
            {
                foreach ((string key, JsonElement value) in scope.Snapshot())
                {
                    if (!originalValues.TryGetValue(key, out JsonElement original) || !JsonElement.DeepEquals(original, value))
                    {
                        parent.Set(key, value);
                    }
                }
            }
        }
    }

    private bool ConditionMatches(JsonElement? condition, ScenarioVariableScope variables)
    {
        if (condition is not JsonElement value)
        {
            return true;
        }

        if (value.TryGetProperty("state", out JsonElement state) && value.TryGetProperty("simulatorId", out JsonElement simulator))
        {
            return StringComparer.Ordinal.Equals(_context.Host.GetSimulator(simulator.GetString()!).Snapshot.State, state.GetString());
        }

        if (value.TryGetProperty("variable", out JsonElement variable) && value.TryGetProperty("equals", out JsonElement expected))
        {
            return variables.TryGet(variable.GetString()!, out JsonElement actual) && JsonElement.DeepEquals(actual, expected);
        }

        return false;
    }
}
