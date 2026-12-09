// -----------------------------------------------------------------------
//  <copyright file="ScenarioStepParser.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Collections.Immutable;
using System.Text.Json;

namespace SimuKit.Scenarios;

internal static class ScenarioStepParser
{
    public static ImmutableArray<ScenarioStep> ParseArray(JsonElement array)
    {
        ImmutableArray<ScenarioStep>.Builder steps = ImmutableArray.CreateBuilder<ScenarioStep>();
        foreach (JsonElement element in array.EnumerateArray())
        {
            string id = element.GetProperty("id").GetString()!;
            string action = element.GetProperty("action").GetString()!;
            JsonElement settings = element.GetProperty("settings");
            TimeSpan? timeout = element.TryGetProperty("timeoutMs", out JsonElement timeoutMs)
                ? TimeSpan.FromMilliseconds(timeoutMs.GetInt32())
                : null;
            JsonElement? condition = element.TryGetProperty("condition", out JsonElement conditionValue)
                ? conditionValue.Clone()
                : null;
            steps.Add(new ScenarioStep(id, action, settings, timeout, condition));
        }

        return steps.ToImmutable();
    }
}
