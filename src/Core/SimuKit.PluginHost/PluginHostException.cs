// -----------------------------------------------------------------------
//  <copyright file="PluginHostException.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using SimuKit.Abstractions.Diagnostics;

namespace SimuKit.PluginHost;

/// <summary>A typed plugin registration or loading failure.</summary>
public sealed class PluginHostException : Exception
{
    /// <summary>Creates a host exception and its safe diagnostic.</summary>
    public PluginHostException(string code, string message, string? pluginId = null, string? file = null, Exception? innerException = null)
        : base(message, innerException)
    {
        PluginId = pluginId;
        Diagnostic = new Diagnostic(code, DiagnosticSeverity.Error, message, file);
    }

    /// <summary>Structured failure diagnostic.</summary>
    public Diagnostic Diagnostic
    {
        get;
    }

    /// <summary>Plugin associated with this failure, when available.</summary>
    public string? PluginId
    {
        get;
    }
}
