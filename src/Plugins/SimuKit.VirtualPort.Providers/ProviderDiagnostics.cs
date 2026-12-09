// -----------------------------------------------------------------------
//  <copyright file="ProviderDiagnostics.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using SimuKit.Abstractions.Diagnostics;

namespace SimuKit.VirtualPort.Providers;

internal static class ProviderDiagnostics
{
    public static void Report(Action<Diagnostic> report, string code, string message, DiagnosticSeverity severity = DiagnosticSeverity.Warning)
    {
        report(new Diagnostic(code, severity, message));
    }
}
