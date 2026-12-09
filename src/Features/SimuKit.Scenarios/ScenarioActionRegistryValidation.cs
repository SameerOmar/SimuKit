// -----------------------------------------------------------------------
//  <copyright file="ScenarioActionRegistryValidation.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Text.Json;

namespace SimuKit.Scenarios;

internal static class ScenarioActionRegistryValidation
{
    public static List<string> Validate(ScenarioDefinition definition, ScenarioActionRegistry registry)
    {
        List<string> errors = [];
        HashSet<string> ids = new HashSet<string>(StringComparer.Ordinal);
        foreach ((ScenarioStep step, string path) in Enumerate(definition.Steps, "steps"))
        {
            if (!ids.Add(step.Id))
            {
                errors.Add($"{path}: duplicate step ID '{step.Id}'");
            }

            if (!registry.TryGet(step.ActionId, out IScenarioAction? action))
            {
                errors.Add($"{path}: unknown action '{step.ActionId}'");
                continue;
            }

            if (step.ActionId is not ScenarioActionIds.Parallel and not ScenarioActionIds.Loop)
            {
                errors.AddRange(action!.Validate(step.Settings).Select(error => $"{path}: {error}"));
            }
            else if (step.ActionId == ScenarioActionIds.Parallel)
            {
                if (!step.Settings.TryGetProperty("branches", out JsonElement branches) || branches.ValueKind != JsonValueKind.Array)
                {
                    errors.Add($"{path}: settings.branches must be an array");
                }
                else if (branches.GetArrayLength() is < 1 or > 32)
                {
                    errors.Add($"{path}: settings.branches must contain between 1 and 32 branches");
                }

                if (step.Settings.TryGetProperty("merge", out JsonElement merge) &&
                    (merge.ValueKind != JsonValueKind.String || merge.GetString() is not ("none" or "lastWriterWins")))
                {
                    errors.Add($"{path}: settings.merge must be none or lastWriterWins");
                }
            }
            else if (!step.Settings.TryGetProperty("steps", out JsonElement nested) || nested.ValueKind != JsonValueKind.Array || nested.GetArrayLength() is < 1 or > 1000)
            {
                errors.Add($"{path}: settings.steps must contain between 1 and 1000 steps");
            }

            if (step.ActionId == ScenarioActionIds.Loop && (!step.Settings.TryGetProperty("iterations", out JsonElement iterations) ||
                iterations.ValueKind != JsonValueKind.Number || !iterations.TryGetInt32(out int count) || count is < 1 or > 100))
            {
                errors.Add($"{path}: settings.iterations must be between 1 and 100");
            }
        }

        return errors;
    }

    private static IEnumerable<(ScenarioStep Step, string Path)> Enumerate(IEnumerable<ScenarioStep> steps, string prefix)
    {
        foreach (ScenarioStep step in steps)
        {
            string path = prefix + "/" + step.Id;
            yield return (step, path);
            if (step.ActionId == ScenarioActionIds.Loop && step.Settings.TryGetProperty("steps", out JsonElement loop) && loop.ValueKind == JsonValueKind.Array)
            {
                foreach ((ScenarioStep child, string childPath) in Enumerate(ScenarioStepParser.ParseArray(loop), path + "/steps"))
                {
                    yield return (child, childPath);
                }
            }
            else if (step.ActionId == ScenarioActionIds.Parallel && step.Settings.TryGetProperty("branches", out JsonElement branches) && branches.ValueKind == JsonValueKind.Array)
            {
                int index = 0;
                foreach (JsonElement branch in branches.EnumerateArray())
                {
                    foreach ((ScenarioStep child, string childPath) in Enumerate(ScenarioStepParser.ParseArray(branch), path + "/branches/" + index))
                    {
                        yield return (child, childPath);
                    }

                    index++;
                }
            }
        }
    }
}
