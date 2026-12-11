// -----------------------------------------------------------------------
//  <copyright file="ExistingVirtualSerialPortProvider.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Collections.Immutable;
using System.IO.Ports;
using SimuKit.Abstractions.Plugins;

namespace SimuKit.VirtualPort.Providers;

internal sealed class ExistingVirtualSerialPortProvider : IVirtualSerialPortProvider, IVirtualSerialPortManagementCapability
{
    private static readonly object ReservationGate = new();
    private static readonly HashSet<string> Reservations = new(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
    private readonly Action<SimuKit.Abstractions.Diagnostics.Diagnostic> _reportDiagnostic;
    private readonly Func<string[]> _getPortNames;

    public ExistingVirtualSerialPortProvider(Action<SimuKit.Abstractions.Diagnostics.Diagnostic> reportDiagnostic, Func<string[]>? getPortNames = null)
    {
        _reportDiagnostic = reportDiagnostic;
        _getPortNames = getPortNames ?? SerialPort.GetPortNames;
    }

    public string Id => "virtualport.existing";
    public VirtualPortCapabilities Capabilities { get; } = new(ImmutableHashSet.Create(StringComparer.Ordinal, "existingEndpoints", "preservation"));
    public VirtualPortManagementCapabilities ManagementCapabilities { get; } = new(false, false, true, false, false);

    public ValueTask<IReadOnlyList<ManagedVirtualSerialPair>> ListManagedPairsAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return ValueTask.FromResult<IReadOnlyList<ManagedVirtualSerialPair>>([]);
    }

    public ValueTask<ProviderAvailability> CheckAvailabilityAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return ValueTask.FromResult(IsSupportedPlatform()
            ? new ProviderAvailability(true)
            : new ProviderAvailability(false, "Existing serial endpoints are supported on Windows, Linux, and macOS."));
    }

    public ValueTask<IVirtualSerialPortLease> AcquireAsync(VirtualSerialPortOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);
        cancellationToken.ThrowIfCancellationRequested();
        if (options.DeleteOnDispose)
        {
            throw new ArgumentException("The existing-endpoint provider never deletes ports; set deleteOnDispose to false.", nameof(options));
        }

        if (string.IsNullOrWhiteSpace(options.ClientPort) || string.IsNullOrWhiteSpace(options.SimulatorPort) ||
            StringComparerForPlatform.Equals(options.ClientPort, options.SimulatorPort))
        {
            throw new ArgumentException("Existing provider requires two distinct, explicitly named serial endpoints.", nameof(options));
        }

        HashSet<string> portNames = _getPortNames().ToHashSet(StringComparerForPlatform);
        if (!portNames.Contains(options.ClientPort) || !portNames.Contains(options.SimulatorPort))
        {
            ProviderDiagnostics.Report(_reportDiagnostic, "VPORT_ENDPOINT_MISSING",
                "The configured existing serial pair is not fully visible to the operating system. Existing endpoints were left untouched.");
            throw new InvalidOperationException("Both configured existing serial endpoints must be visible to the operating system.");
        }

        lock (ReservationGate)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (Reservations.Contains(options.ClientPort) || Reservations.Contains(options.SimulatorPort))
            {
                ProviderDiagnostics.Report(_reportDiagnostic, "VPORT_ENDPOINT_CONFLICT",
                    "One or more existing serial endpoints are already leased by another SimuKit session.");
                throw new InvalidOperationException("An existing serial endpoint is already leased by another SimuKit session.");
            }

            Reservations.Add(options.ClientPort);
            Reservations.Add(options.SimulatorPort);
        }

        return ValueTask.FromResult<IVirtualSerialPortLease>(new ExistingLease(options.ClientPort, options.SimulatorPort, Release));
    }

    private static StringComparer StringComparerForPlatform => OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
    private static bool IsSupportedPlatform()
    {
        return OperatingSystem.IsWindows() || OperatingSystem.IsLinux() || OperatingSystem.IsMacOS();
    }

    private static void Release(string clientPort, string simulatorPort)
    {
        lock (ReservationGate)
        {
            Reservations.Remove(clientPort);
            Reservations.Remove(simulatorPort);
        }
    }

    private sealed class ExistingLease(string clientPort, string simulatorPort, Action<string, string> release) : IVirtualSerialPortLease
    {
        private int _disposed;
        public string Id { get; } = Guid.NewGuid().ToString("N");
        public string ProviderId => "virtualport.existing";
        public string ClientPort { get; } = clientPort;
        public string SimulatorPort { get; } = simulatorPort;
        public bool IsOwned => false;
        public ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0)
            {
                release(ClientPort, SimulatorPort);
            }

            return ValueTask.CompletedTask;
        }
    }
}
