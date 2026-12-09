// -----------------------------------------------------------------------
//  <copyright file="SimulationEngineException.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Collections.Immutable;
using SimuKit.Abstractions.Diagnostics;

namespace SimuKit.Engine;

/// <summary>Typed engine failure with safe diagnostics.</summary>
public sealed class SimulationEngineException : Exception
{
    /// <summary>Creates an engine failure.</summary>
    public SimulationEngineException(string code, string message, IEnumerable<Diagnostic>? diagnostics = null, Exception? innerException = null)
        : base(message, innerException)
    {
        Code = code;
        Diagnostics = (diagnostics ?? []).ToImmutableArray();
    }

    /// <summary>Stable extensible failure code.</summary>
    public string Code
    {
        get;
    }

    /// <summary>Safe structured diagnostics associated with the failure.</summary>
    public ImmutableArray<Diagnostic> Diagnostics
    {
        get;
    }
}
