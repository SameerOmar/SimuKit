// -----------------------------------------------------------------------
//  <copyright file="ScenarioBuiltinAction.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Text.Json;

namespace SimuKit.Scenarios;

internal sealed class ScenarioBuiltinAction : IScenarioAction
{
    public ScenarioBuiltinAction(string id) => Id = id;

    public string Id { get; }

    public IReadOnlyList<string> Validate(JsonElement settings)
    {
        List<string> errors = [];
        if (settings.ValueKind != JsonValueKind.Object)
        {
            return ["settings must be an object"];
        }

        IEnumerable<string> requiredProperties = Id switch
        {
            ScenarioActionIds.WaitForState => ["simulatorId", "state"],
            ScenarioActionIds.WaitForRule => ["simulatorId", "ruleId"],
            ScenarioActionIds.TriggerEvent => ["simulatorId", "eventId"],
            ScenarioActionIds.SetVariable => ["name", "value"],
            ScenarioActionIds.SetFault or ScenarioActionIds.ClearFault => ["simulatorId", "faultId"],
            ScenarioActionIds.Delay => ["delayMs"],
            ScenarioActionIds.Assert => ["kind", "expected"],
            ScenarioActionIds.Parallel => ["branches"],
            ScenarioActionIds.Loop => ["iterations", "steps"],
            _ => Array.Empty<string>()
        };
        foreach (string required in requiredProperties)
        {
            if (!settings.TryGetProperty(required, out _))
            {
                errors.Add($"settings.{required} is required");
            }
        }

        foreach (string property in Id switch
        {
            ScenarioActionIds.WaitForState => ["simulatorId", "state"],
            ScenarioActionIds.WaitForRule => ["simulatorId", "ruleId"],
            ScenarioActionIds.TriggerEvent => ["simulatorId", "eventId"],
            ScenarioActionIds.SetVariable => ["name"],
            ScenarioActionIds.SetFault or ScenarioActionIds.ClearFault => ["simulatorId", "faultId"],
            _ => Array.Empty<string>()
        })
        {
            if (settings.TryGetProperty(property, out JsonElement value) && value.ValueKind != JsonValueKind.String)
            {
                errors.Add($"settings.{property} must be a string");
            }
        }

        if (Id == ScenarioActionIds.Assert && settings.TryGetProperty("kind", out JsonElement kind))
        {
            if (kind.ValueKind != JsonValueKind.String || kind.GetString() is not ("state" or "variable"))
            {
                errors.Add("settings.kind must be state or variable");
            }
            else if (kind.GetString() == "state")
            {
                foreach (string property in new[] { "simulatorId", "expected" })
                {
                    if (!settings.TryGetProperty(property, out JsonElement value) || value.ValueKind != JsonValueKind.String)
                    {
                        errors.Add($"settings.{property} must be a string for state assertions");
                    }
                }
            }
            else if (!settings.TryGetProperty("name", out JsonElement name) || name.ValueKind != JsonValueKind.String)
            {
                errors.Add("settings.name must be a string for variable assertions");
            }
        }

        if (Id == ScenarioActionIds.TriggerEvent && settings.TryGetProperty("parameters", out JsonElement eventParameters) && eventParameters.ValueKind != JsonValueKind.Object)
        {
            errors.Add("settings.parameters must be an object");
        }

        if (Id == ScenarioActionIds.Delay && settings.TryGetProperty("delayMs", out JsonElement delay) &&
            (delay.ValueKind != JsonValueKind.Number || !delay.TryGetInt32(out int milliseconds) || milliseconds < 0 || milliseconds > 600000))
        {
            errors.Add("settings.delayMs must be between 0 and 600000");
        }

        if (Id == ScenarioActionIds.Loop && settings.TryGetProperty("iterations", out JsonElement iterations) &&
            (iterations.ValueKind != JsonValueKind.Number || !iterations.TryGetInt32(out int count) || count is < 1 or > 100))
        {
            errors.Add("settings.iterations must be between 1 and 100");
        }

        return errors;
    }

    public async ValueTask ExecuteAsync(ScenarioActionContext context, JsonElement settings, CancellationToken cancellationToken)
    {
        switch (Id)
        {
            case ScenarioActionIds.WaitForState:
                await context.Host.GetSimulator(GetString(settings, "simulatorId")).WaitForStateAsync(GetString(settings, "state"), TimeSpan.FromMilliseconds(GetOptionalInt(settings, "timeoutMs", 30000)), context.TimeProvider, cancellationToken).ConfigureAwait(false);
                break;
            case ScenarioActionIds.WaitForRule:
                await context.Host.GetSimulator(GetString(settings, "simulatorId")).WaitForRuleAsync(GetString(settings, "ruleId"), TimeSpan.FromMilliseconds(GetOptionalInt(settings, "timeoutMs", 30000)), context.TimeProvider, cancellationToken).ConfigureAwait(false);
                break;
            case ScenarioActionIds.TriggerEvent:
                string eventSimulatorId = GetString(settings, "simulatorId");
                string eventId = GetString(settings, "eventId");
                if (settings.TryGetProperty("parameters", out JsonElement parameters))
                {
                    await context.Host.GetSimulator(eventSimulatorId).TriggerEventAsync(eventId, parameters, cancellationToken).ConfigureAwait(false);
                }
                else
                {
                    await context.Host.GetSimulator(eventSimulatorId).TriggerEventAsync(eventId, cancellationToken).ConfigureAwait(false);
                }
                break;
            case ScenarioActionIds.SetVariable:
                string name = GetString(settings, "name");
                JsonElement value = settings.GetProperty("value");
                if (settings.TryGetProperty("simulatorId", out JsonElement simulatorId))
                {
                    await context.Host.GetSimulator(simulatorId.GetString()!).SetVariableAsync(name, value, cancellationToken).ConfigureAwait(false);
                }
                else
                {
                    context.SetVariable(name, value);
                }
                break;
            case ScenarioActionIds.SetFault:
            case ScenarioActionIds.ClearFault:
                await context.Host.GetSimulator(GetString(settings, "simulatorId")).SetFaultEnabledAsync(GetString(settings, "faultId"), Id == ScenarioActionIds.SetFault, cancellationToken).ConfigureAwait(false);
                break;
            case ScenarioActionIds.Delay:
                await Task.Delay(TimeSpan.FromMilliseconds(GetOptionalInt(settings, "delayMs", 0)), context.TimeProvider, cancellationToken).ConfigureAwait(false);
                break;
            case ScenarioActionIds.Assert:
                Assert(context, settings);
                break;
            case ScenarioActionIds.Parallel:
            case ScenarioActionIds.Loop:
                throw new InvalidOperationException("Composite actions are executed by the scenario scheduler.");
            default:
                throw new InvalidOperationException("Unknown built-in scenario action.");
        }
    }

    private static void Assert(ScenarioActionContext context, JsonElement settings)
    {
        string kind = GetString(settings, "kind");
        JsonElement expected = settings.GetProperty("expected");
        if (kind == "state")
        {
            bool matches = StringComparer.Ordinal.Equals(context.Host.GetSimulator(GetString(settings, "simulatorId")).Snapshot.State, expected.GetString());
            if (!matches)
            {
                throw new ScenarioActionFailedException("SCENARIO_ASSERTION_FAILED");
            }
        }
        else if (kind == "variable")
        {
            string name = GetString(settings, "name");
            JsonElement actual;
            if (settings.TryGetProperty("simulatorId", out JsonElement simulatorId))
            {
                if (!context.Host.GetSimulator(simulatorId.GetString()!).Snapshot.Variables.TryGetValue(name, out actual))
                {
                    throw new ScenarioActionFailedException("SCENARIO_VARIABLE_MISSING");
                }
            }
            else if (!context.TryGetVariable(name, out actual))
            {
                throw new ScenarioActionFailedException("SCENARIO_VARIABLE_MISSING");
            }

            if (!JsonElement.DeepEquals(actual, expected))
            {
                throw new ScenarioActionFailedException("SCENARIO_ASSERTION_FAILED");
            }
        }
        else
        {
            throw new ScenarioActionFailedException("SCENARIO_ASSERTION_KIND_INVALID");
        }
    }

    private static string GetString(JsonElement settings, string property) => settings.GetProperty(property).GetString()!;

    private static int GetOptionalInt(JsonElement settings, string property, int defaultValue) =>
        settings.TryGetProperty(property, out JsonElement value) && value.TryGetInt32(out int result) ? result : defaultValue;
}
