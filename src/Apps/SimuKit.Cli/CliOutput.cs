// -----------------------------------------------------------------------
//  <copyright file="CliOutput.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Text.Json;

namespace SimuKit.Cli;

internal static class CliOutput
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) { WriteIndented = true };
    private static readonly JsonSerializerOptions CompactJsonOptions = new(JsonSerializerDefaults.Web);

    public static void WriteJson(object value, TextWriter? writer = null)
    {
        (writer ?? Console.Out).WriteLine(JsonSerializer.Serialize(value, JsonOptions));
    }

    public static void WriteSuccess(CliInvocation invocation, string message, object value)
    {
        if (invocation.JsonOutput)
        {
            WriteJson(value);
        }
        else
        {
            Console.Out.WriteLine(message);
        }
    }

    public static void WriteError(CliInvocation invocation, string code, string message, object? details = null)
    {
        if (invocation.JsonOutput)
        {
            WriteJson(new { status = "error", code, message, details }, Console.Error);
        }
        else
        {
            Console.Error.WriteLine($"ERROR {code}: {message}");
        }
    }

    public static void WriteReadiness(CliInvocation invocation, object value, string summary)
    {
        if (invocation.JsonOutput)
        {
            Console.Out.WriteLine(JsonSerializer.Serialize(new { @event = "ready", readiness = value }, CompactJsonOptions));
        }
        else
        {
            Console.Out.WriteLine($"SIMUKIT_READY {JsonSerializer.Serialize(value, CompactJsonOptions)}");
            Console.Out.WriteLine(summary);
        }
        Console.Out.Flush();
    }
}
