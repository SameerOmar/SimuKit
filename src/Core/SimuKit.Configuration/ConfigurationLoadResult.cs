// -----------------------------------------------------------------------
//  <copyright file="ConfigurationLoadResult.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Collections.Immutable;
using SimuKit.Abstractions.Diagnostics;

namespace SimuKit.Configuration;

/// <summary>Complete result of a configuration operation; invalid input never yields a partial value.</summary>
public sealed class ConfigurationLoadResult<T> where T : class
{
    internal ConfigurationLoadResult(T? value, IEnumerable<Diagnostic> diagnostics)
    {
        Value = value;
        Diagnostics = diagnostics.ToImmutableArray();
        if (value is not null && Diagnostics.Any(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error))
        {
            throw new ArgumentException("Invalid configuration results cannot contain a value.", nameof(value));
        }
    }

    /// <summary>Validated immutable configuration, or null when any errors were found.</summary>
    public T? Value
    {
        get;
    }

    /// <summary>Immutable diagnostics from the operation.</summary>
    public ImmutableArray<Diagnostic> Diagnostics
    {
        get;
    }

    /// <summary>Whether validation completed without error diagnostics.</summary>
    public bool IsValid => Value is not null && Diagnostics.All(diagnostic => diagnostic.Severity != DiagnosticSeverity.Error);
}
