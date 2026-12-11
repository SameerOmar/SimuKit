// -----------------------------------------------------------------------
//  <copyright file="IStudioSerialDiagnosticsService.cs" company="Excerya">
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Text.Json;

namespace SimuKit.Studio.Core;

/// <summary>Lists physical serial endpoints and performs a temporary open/close diagnostic.</summary>
public interface IStudioSerialDiagnosticsService
{
    /// <summary>Returns operating-system serial endpoint names without opening them.</summary>
    Task<IReadOnlyList<string>> GetPhysicalPortsAsync(CancellationToken cancellationToken = default);

    /// <summary>Attempts to open and promptly close the configured physical endpoint.</summary>
    Task<SerialOpenDiagnostic> TestOpenAsync(string portName, JsonElement settings, CancellationToken cancellationToken = default);
}

/// <summary>Distinguishes OS enumeration from a successful temporary endpoint open.</summary>
public sealed record SerialOpenDiagnostic(string PortName, bool Opened, string Detail);
