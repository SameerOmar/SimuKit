// -----------------------------------------------------------------------
//  <copyright file="BoundedScriptOptions.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Text.Json.Nodes;
using SimuKit.Abstractions.Diagnostics;

namespace SimuKit.Behavior.Generic;

internal sealed record BoundedScriptOptions(int MaximumStatements, int MaximumExecutionTimeMilliseconds, long MaximumMemoryBytes)
{
    public static BoundedScriptOptions? Parse(JsonObject? settings, List<Diagnostic> diagnostics)
    {
        if (settings is null) return null;
        if (settings["enabled"]?.GetValue<bool>() != true)
        {
            diagnostics.Add(new Diagnostic("BEHAVIOR_SCRIPT_OPT_IN", DiagnosticSeverity.Error, "Scripting settings must explicitly set enabled to true.", JsonPointer: "/behavior/scripting/enabled"));
            return null;
        }

        int statements = ReadInteger(settings, "maximumStatements", 1, 100_000, 10_000, diagnostics);
        int milliseconds = ReadInteger(settings, "maximumExecutionTimeMilliseconds", 1, 250, 50, diagnostics);
        int memory = ReadInteger(settings, "maximumMemoryBytes", 256_000, 16_000_000, 1_000_000, diagnostics);
        return new BoundedScriptOptions(statements, milliseconds, memory);
    }

    private static int ReadInteger(JsonObject settings, string name, int minimum, int maximum, int fallback, List<Diagnostic> diagnostics)
    {
        if (settings[name] is null) return fallback;
        if (settings[name] is JsonValue value && value.TryGetValue<int>(out int parsed) && parsed >= minimum && parsed <= maximum) return parsed;
        diagnostics.Add(new Diagnostic("BEHAVIOR_SCRIPT_LIMIT_INVALID", DiagnosticSeverity.Error, $"{name} must be between {minimum} and {maximum}.", JsonPointer: $"/behavior/scripting/{name}"));
        return fallback;
    }
}
