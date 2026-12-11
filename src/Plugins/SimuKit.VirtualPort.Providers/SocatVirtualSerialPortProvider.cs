// -----------------------------------------------------------------------
//  <copyright file="SocatVirtualSerialPortProvider.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text;
using SimuKit.Abstractions.Diagnostics;
using SimuKit.Abstractions.Plugins;

namespace SimuKit.VirtualPort.Providers;

internal sealed class SocatVirtualSerialPortProvider : IVirtualSerialPortProvider, IVirtualSerialPortManagementCapability
{
    private readonly ProviderProcessSettings _settings;
    private readonly TimeProvider _timeProvider;
    private readonly Action<Diagnostic> _reportDiagnostic;

    public SocatVirtualSerialPortProvider(ProviderProcessSettings settings, TimeProvider timeProvider, Action<Diagnostic> reportDiagnostic)
    {
        _settings = settings;
        _timeProvider = timeProvider;
        _reportDiagnostic = reportDiagnostic;
    }

    public string Id => "virtualport.socat";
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
        if (!OperatingSystem.IsLinux() && !OperatingSystem.IsMacOS())
        {
            return ValueTask.FromResult(new ProviderAvailability(false, "socat PTY providers support Linux and macOS only."));
        }

        return ValueTask.FromResult(File.Exists(_settings.ExecutablePath)
            ? new ProviderAvailability(true)
            : new ProviderAvailability(false, "socat executable was not found at its configured absolute path."));
    }

    public async ValueTask<IVirtualSerialPortLease> AcquireAsync(VirtualSerialPortOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);
        cancellationToken.ThrowIfCancellationRequested();
        if (!OperatingSystem.IsLinux() && !OperatingSystem.IsMacOS())
        {
            throw new PlatformNotSupportedException("socat PTY providers support Linux and macOS only.");
        }

        if (!StringComparer.OrdinalIgnoreCase.Equals(options.ClientPort, "auto") || !StringComparer.OrdinalIgnoreCase.Equals(options.SimulatorPort, "auto"))
        {
            throw new ArgumentException("socat allocates unique PTYs and requires both endpoint names to be 'auto'.", nameof(options));
        }

        if (!options.DeleteOnDispose)
        {
            throw new ArgumentException("socat PTYs exist only while the owned socat process is running; deleteOnDispose must be true.", nameof(options));
        }

        string directory = CreatePrivateLeaseDirectory();
        string clientLink = Path.Combine(directory, "client");
        string simulatorLink = Path.Combine(directory, "simulator");
        ManagedChildProcess? child = null;
        try
        {
            child = ManagedProcess.Start(_settings.ExecutablePath,
                ["-d", "-d", $"pty,raw,echo=0,link={clientLink}", $"pty,raw,echo=0,link={simulatorLink}"]);
            (string? clientTarget, string? simulatorTarget) = await WaitForLinksAsync(child, clientLink, simulatorLink, cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            return new SocatLease(directory, clientLink, simulatorLink, clientTarget, simulatorTarget, child, _settings.OperationTimeoutMilliseconds, _reportDiagnostic);
        }
        catch (Exception acquisitionError)
        {
            List<Exception> cleanupFailures = new List<Exception>();
            if (child is not null)
            {
                try
                {
                    await child.DisposeAsync().ConfigureAwait(false);
                }
                catch (Exception error) { cleanupFailures.Add(error); }
            }

            DeleteOwnedLink(clientLink, GetLinkTarget(clientLink), directory, _reportDiagnostic);
            DeleteOwnedLink(simulatorLink, GetLinkTarget(simulatorLink), directory, _reportDiagnostic);
            TryDeleteOwnedDirectory(directory, _reportDiagnostic);
            if (cleanupFailures.Count > 0)
            {
                ProviderDiagnostics.Report(_reportDiagnostic, "VPORT_CLEANUP_FAILED", "socat allocation failed and process rollback also reported an error; inspect the owned temporary directory.", DiagnosticSeverity.Error);
                throw new AggregateException("socat acquisition and rollback both failed.", new[] { acquisitionError }.Concat(cleanupFailures));
            }

            throw;
        }
    }

    private async Task<(string ClientTarget, string SimulatorTarget)> WaitForLinksAsync(ManagedChildProcess child,
        string clientLink, string simulatorLink, CancellationToken cancellationToken)
    {
        using CancellationTokenSource timeout = new CancellationTokenSource(_settings.OperationTimeoutMilliseconds);
        using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
        try
        {
            while (true)
            {
                linked.Token.ThrowIfCancellationRequested();
                string? clientTarget = GetLinkTarget(clientLink);
                string? simulatorTarget = GetLinkTarget(simulatorLink);
                if (clientTarget is not null && simulatorTarget is not null && File.Exists(clientLink) && File.Exists(simulatorLink))
                {
                    return (clientTarget, simulatorTarget);
                }

                if (child.HasExited)
                {
                    ProcessResult result = await child.GetResultAsync().ConfigureAwait(false);
                    throw new InvalidOperationException($"socat exited with code {result.ExitCode} before creating both PTY links: {SafeOutput(result.StandardError)}");
                }

                await Task.Delay(TimeSpan.FromMilliseconds(25), _timeProvider, linked.Token).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException error) when (!cancellationToken.IsCancellationRequested)
        {
            throw new TimeoutException("socat did not create both PTY links before the configured deadline.", error);
        }
    }

    private static string CreatePrivateLeaseDirectory()
    {
        string userKey = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Environment.UserName)))[..16].ToLowerInvariant();
        string parent = Path.Combine(Path.GetTempPath(), $"simukit-virtualports-{userKey}");
        Directory.CreateDirectory(parent);
        if ((File.GetAttributes(parent) & FileAttributes.ReparsePoint) != 0)
        {
            throw new IOException("The socat provider private directory must not be a symbolic link or reparse point.");
        }

        if (OperatingSystem.IsLinux() || OperatingSystem.IsMacOS())
        {
            File.SetUnixFileMode(parent, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        string directory = Path.Combine(parent, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        if (OperatingSystem.IsLinux() || OperatingSystem.IsMacOS())
        {
            File.SetUnixFileMode(directory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        return directory;
    }

    private static string? GetLinkTarget(string path)
    {
        try
        {
            return new FileInfo(path).LinkTarget;
        }
        catch (FileNotFoundException) { return null; }
        catch (DirectoryNotFoundException) { return null; }
    }

    private static void DeleteOwnedLink(string path, string? expectedTarget, string ownedDirectory, Action<Diagnostic> report)
    {
        if (expectedTarget is null)
        {
            return;
        }

        try
        {
            string fullDirectory = Path.GetFullPath(ownedDirectory) + Path.DirectorySeparatorChar;
            string fullPath = Path.GetFullPath(path);
            string? currentTarget = GetLinkTarget(fullPath);
            if (!fullPath.StartsWith(fullDirectory, StringComparison.Ordinal) || !StringComparer.Ordinal.Equals(currentTarget, expectedTarget))
            {
                ProviderDiagnostics.Report(report, "VPORT_CLEANUP_OWNERSHIP_UNCERTAIN", "A socat endpoint link changed after allocation; the provider left it untouched for manual inspection.", DiagnosticSeverity.Error);
                return;
            }

            File.Delete(fullPath);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            ProviderDiagnostics.Report(report, "VPORT_CLEANUP_FAILED", "A socat-owned endpoint link could not be removed; inspect the private provider directory.", DiagnosticSeverity.Error);
        }
    }

    private static void TryDeleteOwnedDirectory(string directory, Action<Diagnostic> report)
    {
        try
        {
            if (Directory.Exists(directory) && !Directory.EnumerateFileSystemEntries(directory).Any())
            {
                Directory.Delete(directory);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            ProviderDiagnostics.Report(report, "VPORT_CLEANUP_FAILED", "The empty socat lease directory could not be removed.", DiagnosticSeverity.Warning);
        }
    }

    private static string SafeOutput(string output)
    {
        string safe = new string(output.Where(character => !char.IsControl(character) || character is '\r' or '\n' or '\t').ToArray()).Trim();
        return safe.Length <= 1000 ? safe : safe[..1000] + " [truncated]";
    }

    private sealed class SocatLease(string directory, string clientLink, string simulatorLink, string clientTarget,
        string simulatorTarget, ManagedChildProcess child, int shutdownTimeout, Action<Diagnostic> reportDiagnostic) : IVirtualSerialPortLease
    {
        private int _disposed;
        public string Id { get; } = Guid.NewGuid().ToString("N");
        public string ProviderId => "virtualport.socat";
        public string ClientPort { get; } = clientLink;
        public string SimulatorPort { get; } = simulatorLink;
        public bool IsOwned => true;

        public async ValueTask DisposeAsync()
        {
            if (Interlocked.CompareExchange(ref _disposed, 1, 0) != 0)
            {
                return;
            }

            List<Exception> failures = new List<Exception>();
            try
            {
                if (!child.HasExited)
                {
                    await child.KillAsync().ConfigureAwait(false);
                    using CancellationTokenSource timeout = new CancellationTokenSource(shutdownTimeout);
                    await child.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
                }
            }
            catch (Exception error) { failures.Add(error); }

            try
            {
                await child.DisposeAsync().ConfigureAwait(false);
            }
            catch (Exception error) { failures.Add(error); }

            DeleteOwnedLink(ClientPort, clientTarget, directory, reportDiagnostic);
            DeleteOwnedLink(SimulatorPort, simulatorTarget, directory, reportDiagnostic);
            TryDeleteOwnedDirectory(directory, reportDiagnostic);
            if (failures.Count > 0)
            {
                Interlocked.Exchange(ref _disposed, 0);
                ProviderDiagnostics.Report(reportDiagnostic, "VPORT_CLEANUP_FAILED", "socat could not be stopped cleanly; owned path cleanup was attempted and process state should be checked.", DiagnosticSeverity.Error);
                throw new AggregateException("socat process cleanup failed.", failures);
            }
        }
    }
}
