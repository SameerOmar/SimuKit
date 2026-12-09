// -----------------------------------------------------------------------
//  <copyright file="CliArguments.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

namespace SimuKit.Cli;

internal static class CliArguments
{
    public static string RequirePositional(List<string> arguments, string name)
    {
        if (arguments.Count == 0 || arguments[0].StartsWith("--", StringComparison.Ordinal))
        {
            throw new CliCommandException(4, "CLI_USAGE", $"A {name} argument is required.");
        }

        string value = arguments[0];
        arguments.RemoveAt(0);
        return value;
    }

    public static string? RequireOptionalPositional(List<string> arguments)
    {
        if (arguments.Count == 0 || arguments[0].StartsWith("--", StringComparison.Ordinal)) return null;
        string value = arguments[0];
        arguments.RemoveAt(0);
        return value;
    }

    public static string? TakeOption(List<string> arguments, string name)
    {
        int index = arguments.IndexOf(name);
        if (index < 0) return null;
        if (index + 1 >= arguments.Count || arguments[index + 1].StartsWith("--", StringComparison.Ordinal))
        {
            throw new CliCommandException(4, "CLI_USAGE", $"Option {name} requires a value.");
        }

        string value = arguments[index + 1];
        arguments.RemoveRange(index, 2);
        return value;
    }

    public static bool TakeFlag(List<string> arguments, string name)
    {
        return arguments.Remove(name);
    }

    public static void RequireNoArguments(List<string> arguments)
    {
        if (arguments.Count > 0)
        {
            throw new CliCommandException(4, "CLI_USAGE", $"Unexpected argument '{arguments[0]}'.");
        }
    }
}
