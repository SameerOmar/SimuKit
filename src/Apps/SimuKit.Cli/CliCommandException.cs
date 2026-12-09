// -----------------------------------------------------------------------
//  <copyright file="CliCommandException.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

namespace SimuKit.Cli;

internal sealed class CliCommandException : Exception
{
    public CliCommandException(int exitCode, string code, string message, object? details = null)
        : base(message)
    {
        ExitCode = exitCode;
        Code = code;
        Details = details;
    }

    public int ExitCode { get; }

    public string Code { get; }

    public object? Details { get; }
}
