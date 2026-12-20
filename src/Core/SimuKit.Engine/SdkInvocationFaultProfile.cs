// -----------------------------------------------------------------------
//  <copyright file="SdkInvocationFaultProfile.cs" company="Excerya">
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Collections.Immutable;
using System.Text.Json;
using SimuKit.Abstractions.Models;
using SimuKit.Abstractions.Plugins;

namespace SimuKit.Engine;

/// <summary>Parses bounded declarative SDK invocation fault rules into trusted built-in strategies.</summary>
public static class SdkInvocationFaultProfile
{
    /// <summary>Creates strategies from a JSON object containing at most 16 unique function rules.</summary>
    public static ImmutableArray<ISdkInvocationFaultStrategy> CreateStrategies(JsonElement profile)
    {
        if (profile.ValueKind != JsonValueKind.Object)
            throw new ArgumentException("SDK invocation fault profile must be a JSON object.", nameof(profile));
        HashSet<string> profileProperties = new(StringComparer.Ordinal);
        foreach (JsonProperty property in profile.EnumerateObject())
        {
            if (!profileProperties.Add(property.Name))
                throw new ArgumentException($"SDK invocation fault profile repeats property '{property.Name}'.", nameof(profile));
            if (!StringComparer.Ordinal.Equals(property.Name, "faults"))
                throw new ArgumentException($"Unsupported SDK invocation fault profile property '{property.Name}'.", nameof(profile));
        }
        if (!profile.TryGetProperty("faults", out JsonElement faults) || faults.ValueKind != JsonValueKind.Array || faults.GetArrayLength() > 16)
            throw new ArgumentException("SDK invocation fault profile requires a faults array containing at most 16 rules.", nameof(profile));

        ImmutableArray<ISdkInvocationFaultStrategy>.Builder strategies = ImmutableArray.CreateBuilder<ISdkInvocationFaultStrategy>();
        HashSet<string> functionIds = new(StringComparer.Ordinal);
        foreach (JsonElement fault in faults.EnumerateArray())
        {
            if (fault.ValueKind != JsonValueKind.Object)
                throw new ArgumentException("Each SDK invocation fault rule must be an object.", nameof(profile));
            HashSet<string> faultProperties = new(StringComparer.Ordinal);
            foreach (JsonProperty property in fault.EnumerateObject())
            {
                if (!faultProperties.Add(property.Name))
                    throw new ArgumentException($"SDK invocation fault rule repeats property '{property.Name}'.", nameof(profile));
                if (property.Name is not ("functionId" or "action" or "delayMs" or "errorCode"))
                    throw new ArgumentException($"Unsupported SDK invocation fault rule property '{property.Name}'.", nameof(profile));
            }

            string functionId = ReadRequiredString(fault, "functionId", 128);
            if (!functionIds.Add(functionId))
                throw new ArgumentException($"SDK invocation fault profile repeats functionId '{functionId}'.", nameof(profile));
            string actionText = ReadRequiredString(fault, "action", 16);
            SdkInvocationFaultDecision decision = actionText switch
            {
                "continue" when !fault.TryGetProperty("delayMs", out _) && !fault.TryGetProperty("errorCode", out _) => SdkInvocationFaultDecision.Continue(),
                "delay" when !fault.TryGetProperty("errorCode", out _) => SdkInvocationFaultDecision.DelayFor(TimeSpan.FromMilliseconds(ReadRequiredInt(fault, "delayMs", 1, 600_000))),
                "fail" when !fault.TryGetProperty("delayMs", out _) => SdkInvocationFaultDecision.Fail(ReadRequiredString(fault, "errorCode", 128)),
                _ => throw new ArgumentException($"SDK invocation fault rule for '{functionId}' has an invalid action or action fields.", nameof(profile))
            };
            strategies.Add(new FunctionFaultStrategy(functionId, decision));
        }
        return strategies.ToImmutable();
    }

    private static string ReadRequiredString(JsonElement element, string propertyName, int maximumLength)
    {
        if (!element.TryGetProperty(propertyName, out JsonElement value) || value.ValueKind != JsonValueKind.String
            || string.IsNullOrWhiteSpace(value.GetString()) || value.GetString()!.Length > maximumLength)
            throw new ArgumentException($"SDK invocation fault rule requires '{propertyName}' as a non-empty string of at most {maximumLength} characters.");
        return value.GetString()!;
    }

    private static int ReadRequiredInt(JsonElement element, string propertyName, int minimum, int maximum)
    {
        if (!element.TryGetProperty(propertyName, out JsonElement value) || value.ValueKind != JsonValueKind.Number
            || !value.TryGetInt32(out int result) || result < minimum || result > maximum)
            throw new ArgumentException($"SDK invocation fault rule requires '{propertyName}' between {minimum} and {maximum}.");
        return result;
    }

    private sealed class FunctionFaultStrategy(string functionId, SdkInvocationFaultDecision decision) : ISdkInvocationFaultStrategy
    {
        public SdkInvocationFaultDecision Evaluate(SdkFunctionInvocation invocation)
            => StringComparer.Ordinal.Equals(invocation.FunctionId, functionId) ? decision : SdkInvocationFaultDecision.Continue();
    }
}
