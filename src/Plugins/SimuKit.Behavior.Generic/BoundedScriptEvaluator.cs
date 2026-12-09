// -----------------------------------------------------------------------
//  <copyright file="BoundedScriptEvaluator.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Text.Json;
using System.Text.Json.Nodes;
using Jint;

namespace SimuKit.Behavior.Generic;

internal static class BoundedScriptEvaluator
{
    private const int MaximumExpressionCharacters = 4096;
    private const int MaximumContextCharacters = 65_536;
    private const int MaximumResultCharacters = 16_384;

    public static JsonNode? Evaluate(string expression, JsonObject context, BoundedScriptOptions options, CancellationToken cancellationToken)
    {
        if (expression.Length is 0 or > MaximumExpressionCharacters) throw new InvalidOperationException("Script expression exceeds its configured size limit.");
        string contextJson = context.ToJsonString();
        if (contextJson.Length > MaximumContextCharacters) throw new InvalidOperationException("Script context exceeds its configured size limit.");

        Engine engine = new(configuration =>
        {
            configuration.MaxStatements(options.MaximumStatements);
            configuration.TimeoutInterval(TimeSpan.FromMilliseconds(options.MaximumExecutionTimeMilliseconds));
            configuration.LimitMemory(options.MaximumMemoryBytes);
            configuration.CancellationToken(cancellationToken);
            configuration.Constraints.MaxRecursionDepth = 32;
            configuration.Constraints.MaxArraySize = 16_384;
        });

        try
        {
            string script = $"const simukitContext = JSON.parse({JsonSerializer.Serialize(contextJson)}); JSON.stringify(({expression}));";
            string? result = engine.Evaluate(script).AsString();
            if (result is null) throw new InvalidOperationException("Script result is not JSON serializable.");
            if (result.Length > MaximumResultCharacters) throw new InvalidOperationException("Script result exceeds its configured size limit.");
            return JsonNode.Parse(result);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception exception) when (exception is not InvalidOperationException || !exception.Message.StartsWith("Script ", StringComparison.Ordinal))
        {
            throw new InvalidOperationException("Opt-in script evaluation failed or exceeded a resource limit.");
        }
    }
}
