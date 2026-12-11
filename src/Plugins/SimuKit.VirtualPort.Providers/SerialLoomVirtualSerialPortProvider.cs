// -----------------------------------------------------------------------
//  <copyright file="SerialLoomVirtualSerialPortProvider.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Collections.Immutable;
using System.IO.Ports;
using System.Text.RegularExpressions;
using SimuKit.Abstractions.Diagnostics;
using SimuKit.Abstractions.Plugins;

namespace SimuKit.VirtualPort.Providers;

internal sealed class SerialLoomVirtualSerialPortProvider : IVirtualSerialPortProvider, IVirtualSerialPortManagementCapability
{
    private static readonly Regex PortToken = new(@"\bCOM[0-9]+\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));
    private readonly ProviderProcessSettings _settings;
    private readonly TimeProvider _timeProvider;
    private readonly Action<Diagnostic> _reportDiagnostic;
    private readonly Func<string[]> _getPortNames;

    public SerialLoomVirtualSerialPortProvider(ProviderProcessSettings settings, TimeProvider timeProvider, Action<Diagnostic> reportDiagnostic, Func<string[]>? getPortNames = null)
    {
        _settings = settings;
        _timeProvider = timeProvider;
        _reportDiagnostic = reportDiagnostic;
        _getPortNames = getPortNames ?? SerialPort.GetPortNames;
    }

    public string Id => "virtualport.serialloom";
    public VirtualPortCapabilities Capabilities { get; } = new(ImmutableHashSet.Create(StringComparer.Ordinal, "dynamicAllocation", "osVisible", "binaryStream", "parallelSessions"));
    public VirtualPortManagementCapabilities ManagementCapabilities { get; } = new(false, true, false, true, false);

    public ValueTask<IReadOnlyList<ManagedVirtualSerialPair>> ListManagedPairsAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return ValueTask.FromResult<IReadOnlyList<ManagedVirtualSerialPair>>([]);
    }

    public ValueTask<ProviderAvailability> CheckAvailabilityAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!OperatingSystem.IsWindows())
        {
            return ValueTask.FromResult(new ProviderAvailability(false, "SerialLoom supports Windows only."));
        }

        return ValueTask.FromResult(File.Exists(_settings.ExecutablePath)
            ? new ProviderAvailability(true, "CLI is installed; automation/account readiness is checked during allocation.")
            : new ProviderAvailability(false, "SerialLoom CLI was not found at its configured absolute path."));
    }

    public async ValueTask<IVirtualSerialPortLease> AcquireAsync(VirtualSerialPortOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);
        cancellationToken.ThrowIfCancellationRequested();
        if (!OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException("SerialLoom virtual ports are available only on Windows.");
        }

        (string ClientPort, string SimulatorPort)? requested = ValidateRequestedPorts(options);
        HashSet<string> existing = _getPortNames().ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (requested is { } fixedPair && (existing.Contains(fixedPair.ClientPort) || existing.Contains(fixedPair.SimulatorPort)))
        {
            ProviderDiagnostics.Report(_reportDiagnostic, "VPORT_ENDPOINT_CONFLICT", "A requested SerialLoom port number is already present; no endpoint was changed.");
            throw new InvalidOperationException("A requested SerialLoom endpoint already exists or conflicts with an existing OS serial port.");
        }

        // Pair creation is a bounded external transaction. Once launched, wait for its result so a successful
        // allocation can be identified and rolled back before honoring caller cancellation.
        List<string> arguments = new List<string> { "pair" };
        if (requested is { } ports)
        {
            arguments.Add(ports.ClientPort);
            arguments.Add(ports.SimulatorPort);
        }

        ProcessResult result;
        try
        {
            result = await ManagedProcess.RunAsync(_settings.ExecutablePath, arguments, _settings.OperationTimeoutMilliseconds, CancellationToken.None).ConfigureAwait(false);
        }
        catch (TimeoutException error)
        {
            ProviderDiagnostics.Report(_reportDiagnostic, "VPORT_ALLOCATION_UNCERTAIN", "SerialLoom pair creation timed out; inspect its endpoint list before manual cleanup because the CLI result was not available.", DiagnosticSeverity.Error);
            throw new InvalidOperationException("SerialLoom pair creation timed out with allocation state uncertain.", error);
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            ProviderDiagnostics.Report(_reportDiagnostic, "VPORT_SERIALLOOM_START_FAILED", "SerialLoom could not create the requested virtual serial pair. Check CLI automation status and provider diagnostics.", DiagnosticSeverity.Error);
            throw new InvalidOperationException("SerialLoom pair creation failed.", error);
        }

        if (result.ExitCode != 0)
        {
            bool conflict = requested is { } pair && _getPortNames().Any(name => StringComparer.OrdinalIgnoreCase.Equals(name, pair.ClientPort) || StringComparer.OrdinalIgnoreCase.Equals(name, pair.SimulatorPort));
            ProviderDiagnostics.Report(_reportDiagnostic, conflict ? "VPORT_ENDPOINT_CONFLICT" : "VPORT_SERIALLOOM_COMMAND_FAILED",
                conflict ? "SerialLoom refused a pair because a requested endpoint is occupied." : "SerialLoom CLI returned an error while creating a pair.", DiagnosticSeverity.Error);
            if (!conflict)
            {
                ProviderDiagnostics.Report(_reportDiagnostic, "VPORT_ALLOCATION_UNCERTAIN", "SerialLoom returned an error; no endpoint was deleted because ownership could not be confirmed.", DiagnosticSeverity.Warning);
            }

            throw new InvalidOperationException($"SerialLoom pair creation returned exit code {result.ExitCode}: {SafeOutput(result.StandardError)}");
        }

        string[] tokens = PortToken.Matches(result.StandardOutput).Select(match => match.Value.ToUpperInvariant()).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        string? clientPort = requested?.ClientPort ?? (tokens.Length == 2 ? tokens[0] : null);
        string? simulatorPort = requested?.SimulatorPort ?? (tokens.Length == 2 ? tokens[1] : null);
        if (clientPort is null || simulatorPort is null || StringComparer.OrdinalIgnoreCase.Equals(clientPort, simulatorPort) ||
            existing.Contains(clientPort) || existing.Contains(simulatorPort))
        {
            ProviderDiagnostics.Report(_reportDiagnostic, "VPORT_SERIALLOOM_RESULT_INVALID", "SerialLoom reported an ambiguous or pre-existing pair; inspect SerialLoom before manual cleanup.", DiagnosticSeverity.Error);
            throw new InvalidOperationException("SerialLoom did not report exactly two new, distinct COM endpoints; refusing to delete an endpoint whose ownership is uncertain.");
        }

        SerialLoomLease lease = new SerialLoomLease(clientPort, simulatorPort, options.DeleteOnDispose, _settings, _reportDiagnostic);
        try
        {
            await WaitForPortsAsync(clientPort, simulatorPort, cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            return lease;
        }
        catch
        {
            try
            {
                await lease.DisposeAsync().ConfigureAwait(false);
            }
            catch { /* Preserve the acquisition error; cleanup failure is separately reported by the lease. */ }

            throw;
        }
    }

    private async Task WaitForPortsAsync(string clientPort, string simulatorPort, CancellationToken cancellationToken)
    {
        using CancellationTokenSource timeout = new CancellationTokenSource(_settings.OperationTimeoutMilliseconds);
        using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
        try
        {
            while (true)
            {
                linked.Token.ThrowIfCancellationRequested();
                HashSet<string> ports = _getPortNames().ToHashSet(StringComparer.OrdinalIgnoreCase);
                if (ports.Contains(clientPort) && ports.Contains(simulatorPort))
                {
                    return;
                }

                await Task.Delay(TimeSpan.FromMilliseconds(50), _timeProvider, linked.Token).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException error) when (!cancellationToken.IsCancellationRequested)
        {
            throw new TimeoutException("SerialLoom created a pair that did not become visible to the OS before the configured deadline.", error);
        }
    }

    private static (string ClientPort, string SimulatorPort)? ValidateRequestedPorts(VirtualSerialPortOptions options)
    {
        bool clientAuto = StringComparer.OrdinalIgnoreCase.Equals(options.ClientPort, "auto");
        bool simulatorAuto = StringComparer.OrdinalIgnoreCase.Equals(options.SimulatorPort, "auto");
        if (clientAuto && simulatorAuto)
        {
            return null;
        }

        if (clientAuto || simulatorAuto)
        {
            throw new ArgumentException("SerialLoom requires both endpoints to be 'auto' or both to be explicit COM names.", nameof(options));
        }

        if (!PortToken.IsMatch(options.ClientPort) || !StringComparer.OrdinalIgnoreCase.Equals(PortToken.Match(options.ClientPort).Value, options.ClientPort) ||
            !PortToken.IsMatch(options.SimulatorPort) || !StringComparer.OrdinalIgnoreCase.Equals(PortToken.Match(options.SimulatorPort).Value, options.SimulatorPort) ||
            StringComparer.OrdinalIgnoreCase.Equals(options.ClientPort, options.SimulatorPort))
        {
            throw new ArgumentException("SerialLoom endpoint names must be distinct COMn identifiers.", nameof(options));
        }

        return (options.ClientPort.ToUpperInvariant(), options.SimulatorPort.ToUpperInvariant());
    }

    private static string SafeOutput(string output)
    {
        string safe = new string(output.Where(character => !char.IsControl(character) || character is '\r' or '\n' or '\t').ToArray()).Trim();
        return safe.Length <= 1000 ? safe : safe[..1000] + " [truncated]";
    }

    private sealed class SerialLoomLease(string clientPort, string simulatorPort, bool deleteOnDispose,
        ProviderProcessSettings settings, Action<Diagnostic> reportDiagnostic) : IVirtualSerialPortLease
    {
        private int _disposed;
        public string Id { get; } = Guid.NewGuid().ToString("N");
        public string ProviderId => "virtualport.serialloom";
        public string ClientPort { get; } = clientPort;
        public string SimulatorPort { get; } = simulatorPort;
        public bool IsOwned => deleteOnDispose;

        public async ValueTask DisposeAsync()
        {
            if (!deleteOnDispose || Interlocked.CompareExchange(ref _disposed, 1, 0) != 0)
            {
                return;
            }

            try
            {
                ProcessResult result = await ManagedProcess.RunAsync(settings.ExecutablePath, ["delete", ClientPort], settings.OperationTimeoutMilliseconds, CancellationToken.None).ConfigureAwait(false);
                if (result.ExitCode != 0)
                {
                    throw new InvalidOperationException($"SerialLoom delete returned exit code {result.ExitCode}.");
                }
            }
            catch (Exception error)
            {
                Volatile.Write(ref _disposed, 0);
                ProviderDiagnostics.Report(reportDiagnostic, "VPORT_CLEANUP_FAILED", "SerialLoom did not confirm deletion of its owned pair; inspect the provider and remove it manually if it remains.", DiagnosticSeverity.Error);
                throw new InvalidOperationException("SerialLoom-owned virtual pair cleanup failed.", error);
            }
        }
    }
}
