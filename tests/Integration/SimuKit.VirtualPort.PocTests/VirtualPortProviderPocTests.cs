// -----------------------------------------------------------------------
//  <copyright file="VirtualPortProviderPocTests.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Collections.Immutable;
using System.IO.Ports;
using System.Text.Json;
using SimuKit.Abstractions.Plugins;
using SimuKit.VirtualPort.Providers;
using Xunit;

namespace SimuKit.VirtualPort.PocTests;

/// <summary>Real OS/provider proof-of-concept tests; each requires explicit operator opt-in.</summary>
public sealed class VirtualPortProviderPocTests
{
    /// <summary>Transfers all byte values in both directions, allocates ten concurrent pairs, and checks cancellation rollback.</summary>
    [SerialLoomPocFact]
    public async Task SerialLoomCreatesParallelPairsTransfersBytesAndRollsBackCancellation()
    {
        string executable = Environment.GetEnvironmentVariable("SIMUKIT_SERIALLOOM_CLI")!;
        IVirtualSerialPortProvider provider = CreateProvider("virtualport.serialloom", new
        {
            executablePath = Path.GetFullPath(executable),
            operationTimeoutMs = 30_000
        });
        ProviderAvailability availability = await provider.CheckAvailabilityAsync(CancellationToken.None).ConfigureAwait(true);
        Assert.True(availability.IsAvailable, availability.Reason);
        HashSet<string> originalPorts = SerialPort.GetPortNames().ToHashSet(StringComparer.OrdinalIgnoreCase);
        IVirtualSerialPortLease lease = await provider.AcquireAsync(new VirtualSerialPortOptions("auto", "auto", true), CancellationToken.None).ConfigureAwait(true);
        try
        {
            await TransferAllBytesBothWaysAsync(lease.ClientPort, lease.SimulatorPort).ConfigureAwait(true);
        }
        finally { await lease.DisposeAsync().ConfigureAwait(true); }

        Assert.Contains(originalPorts, name => SerialPort.GetPortNames().Contains(name, StringComparer.OrdinalIgnoreCase));
        Assert.DoesNotContain(lease.ClientPort, SerialPort.GetPortNames(), StringComparer.OrdinalIgnoreCase);
        Assert.DoesNotContain(lease.SimulatorPort, SerialPort.GetPortNames(), StringComparer.OrdinalIgnoreCase);

        List<IVirtualSerialPortLease> leases = new List<IVirtualSerialPortLease>();
        try
        {
            for (int index = 0; index < 10; index++)
            {
                leases.Add(await provider.AcquireAsync(new VirtualSerialPortOptions("auto", "auto", true), CancellationToken.None).ConfigureAwait(true));
            }

            Assert.Equal(20, leases.SelectMany(value => new[] { value.ClientPort, value.SimulatorPort }).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        }
        finally
        {
            foreach (IVirtualSerialPortLease? item in leases.AsEnumerable().Reverse())
            {
                await item.DisposeAsync().ConfigureAwait(true);
            }
        }

        HashSet<string> cancellationPorts = SerialPort.GetPortNames().ToHashSet(StringComparer.OrdinalIgnoreCase);
        using CancellationTokenSource cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(10));
        IVirtualSerialPortLease? cancelledLease = null;
        try
        {
            cancelledLease = await provider.AcquireAsync(new VirtualSerialPortOptions("auto", "auto", true), cancellation.Token).ConfigureAwait(true);
        }
        catch (OperationCanceledException) { }
        finally
        {
            if (cancelledLease is not null)
            {
                await cancelledLease.DisposeAsync().ConfigureAwait(true);
            }
        }

        Assert.All(cancellationPorts, name => Assert.Contains(name, SerialPort.GetPortNames(), StringComparer.OrdinalIgnoreCase));
        Assert.Empty(SerialPort.GetPortNames().Except(cancellationPorts, StringComparer.OrdinalIgnoreCase));
    }

    /// <summary>Checks a preconfigured endpoint pair transfers bytes and remains present after non-owned lease disposal.</summary>
    [ExistingPairPocFact]
    public async Task ExistingProviderPreservesConfiguredPair()
    {
        string client = Environment.GetEnvironmentVariable("SIMUKIT_EXISTING_SERIAL_CLIENT")!;
        string simulator = Environment.GetEnvironmentVariable("SIMUKIT_EXISTING_SERIAL_SIMULATOR")!;
        IVirtualSerialPortProvider provider = CreateProvider("virtualport.existing", new
        {
        });
        IVirtualSerialPortLease lease = await provider.AcquireAsync(new VirtualSerialPortOptions(client, simulator, false), CancellationToken.None).ConfigureAwait(true);
        try
        {
            await TransferAllBytesBothWaysAsync(lease.ClientPort, lease.SimulatorPort).ConfigureAwait(true);
        }
        finally { await lease.DisposeAsync().ConfigureAwait(true); }

        Assert.Contains(client, SerialPort.GetPortNames(), OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        Assert.Contains(simulator, SerialPort.GetPortNames(), OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
    }

    /// <summary>Runs socat endpoint creation, binary transfer, concurrent-pair allocation, cancellation and path cleanup.</summary>
    [SocatPocFact]
    public async Task SocatCreatesParallelPtysTransfersBytesAndCleansOwnedLinks()
    {
        string executable = Environment.GetEnvironmentVariable("SIMUKIT_SOCAT_PATH")!;
        IVirtualSerialPortProvider provider = CreateProvider("virtualport.socat", new
        {
            executablePath = Path.GetFullPath(executable),
            operationTimeoutMs = 10_000
        });
        IVirtualSerialPortLease lease = await provider.AcquireAsync(new VirtualSerialPortOptions("auto", "auto", true), CancellationToken.None).ConfigureAwait(true);
        string clientLink = lease.ClientPort;
        string simulatorLink = lease.SimulatorPort;
        try
        {
            await TransferAllBytesBothWaysAsync(clientLink, simulatorLink).ConfigureAwait(true);
        }
        finally { await lease.DisposeAsync().ConfigureAwait(true); }

        Assert.False(File.Exists(clientLink));
        Assert.False(File.Exists(simulatorLink));

        List<IVirtualSerialPortLease> leases = new List<IVirtualSerialPortLease>();
        try
        {
            for (int index = 0; index < 10; index++)
            {
                leases.Add(await provider.AcquireAsync(new VirtualSerialPortOptions("auto", "auto", true), CancellationToken.None).ConfigureAwait(true));
            }

            Assert.Equal(20, leases.SelectMany(value => new[] { value.ClientPort, value.SimulatorPort }).Distinct(StringComparer.Ordinal).Count());
        }
        finally
        {
            foreach (IVirtualSerialPortLease? item in leases.AsEnumerable().Reverse())
            {
                await item.DisposeAsync().ConfigureAwait(true);
            }
        }

        using CancellationTokenSource cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(10));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await provider.AcquireAsync(new VirtualSerialPortOptions("auto", "auto", true), cancellation.Token).ConfigureAwait(true)).ConfigureAwait(true);
    }

    private static IVirtualSerialPortProvider CreateProvider(string id, object settings)
    {
        CapturingRegistry registry = new CapturingRegistry();
        new VirtualPortProvidersPlugin().Register(registry);
        using JsonDocument json = JsonDocument.Parse(JsonSerializer.Serialize(settings));
        ExtensionContext context = new ExtensionContext(new EmptyResolver(), TimeProvider.System, _ => { });
        return registry.Factories[id].Create(context, json.RootElement);
    }

    private static async Task TransferAllBytesBothWaysAsync(string clientName, string simulatorName)
    {
        using SerialPort client = new SerialPort(clientName, 115200, Parity.None, 8, StopBits.One);
        using SerialPort simulator = new SerialPort(simulatorName, 115200, Parity.None, 8, StopBits.One);
        client.ReadTimeout = 5000;
        simulator.ReadTimeout = 5000;
        client.Open();
        simulator.Open();
        byte[] bytes = Enumerable.Range(0, 256).Select(value => (byte)value).ToArray();
        using CancellationTokenSource deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await client.BaseStream.WriteAsync(bytes, deadline.Token).ConfigureAwait(true);
        byte[] received = new byte[bytes.Length];
        await simulator.BaseStream.ReadExactlyAsync(received, deadline.Token).ConfigureAwait(true);
        Assert.Equal(bytes, received);
        await simulator.BaseStream.WriteAsync(bytes, deadline.Token).ConfigureAwait(true);
        Array.Clear(received);
        await client.BaseStream.ReadExactlyAsync(received, deadline.Token).ConfigureAwait(true);
        Assert.Equal(bytes, received);
    }

    private sealed class CapturingRegistry : IPluginRegistry
    {
        public Dictionary<string, IVirtualSerialPortProviderFactory> Factories { get; } = new(StringComparer.Ordinal);
        public void Register<TContract>(string id, IExtensionFactory<TContract> factory, ExtensionDescriptor descriptor) where TContract : class
        {
            if (typeof(TContract) == typeof(IVirtualSerialPortProvider))
            {
                Factories.Add(id, (IVirtualSerialPortProviderFactory)factory);
            }
        }
    }

    private sealed class EmptyResolver : IExtensionResolver
    {
        public TContract Create<TContract>(string id, JsonElement settings, ExtensionContext context) where TContract : class
        {
            throw new NotSupportedException();
        }

        public IReadOnlyList<ExtensionDescriptor> Describe<TContract>() where TContract : class
        {
            return ImmutableArray<ExtensionDescriptor>.Empty;
        }
    }

    private sealed class SerialLoomPocFactAttribute : FactAttribute
    {
        public SerialLoomPocFactAttribute()
        {
            string? executable = Environment.GetEnvironmentVariable("SIMUKIT_SERIALLOOM_CLI");
            if (!OperatingSystem.IsWindows())
            {
                Skip = "SerialLoom proof of concept requires a Windows runner.";
            }
            else if (!StringComparer.Ordinal.Equals(Environment.GetEnvironmentVariable("SIMUKIT_RUN_SERIALLOOM_POC"), "1"))
            {
                Skip = "Set SIMUKIT_RUN_SERIALLOOM_POC=1 on a trusted, preconfigured runner to execute the SerialLoom driver proof of concept.";
            }
            else if (string.IsNullOrWhiteSpace(executable) || !File.Exists(executable))
            {
                Skip = "SIMUKIT_SERIALLOOM_CLI must name an installed serialloom-cli.exe; SimuKit never installs drivers.";
            }
        }
    }

    private sealed class ExistingPairPocFactAttribute : FactAttribute
    {
        public ExistingPairPocFactAttribute()
        {
            string? client = Environment.GetEnvironmentVariable("SIMUKIT_EXISTING_SERIAL_CLIENT");
            string? simulator = Environment.GetEnvironmentVariable("SIMUKIT_EXISTING_SERIAL_SIMULATOR");
            if (string.IsNullOrWhiteSpace(client) || string.IsNullOrWhiteSpace(simulator))
            {
                Skip = "Set SIMUKIT_EXISTING_SERIAL_CLIENT and SIMUKIT_EXISTING_SERIAL_SIMULATOR to a real preconfigured OS-visible pair.";
                return;
            }

            StringComparer comparer = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
            HashSet<string> ports = SerialPort.GetPortNames().ToHashSet(comparer);
            if (!ports.Contains(client) || !ports.Contains(simulator))
            {
                Skip = "The configured existing pair is not visible to this operating system.";
            }
        }
    }

    private sealed class SocatPocFactAttribute : FactAttribute
    {
        public SocatPocFactAttribute()
        {
            string? executable = Environment.GetEnvironmentVariable("SIMUKIT_SOCAT_PATH");
            if (!OperatingSystem.IsLinux() && !OperatingSystem.IsMacOS())
            {
                Skip = "socat proof of concept requires a Linux or macOS runner.";
            }
            else if (!StringComparer.Ordinal.Equals(Environment.GetEnvironmentVariable("SIMUKIT_RUN_SOCAT_POC"), "1"))
            {
                Skip = "Set SIMUKIT_RUN_SOCAT_POC=1 on a trusted runner with socat installed to execute the PTY proof of concept.";
            }
            else if (string.IsNullOrWhiteSpace(executable) || !File.Exists(executable))
            {
                Skip = "SIMUKIT_SOCAT_PATH must name an installed socat executable; SimuKit never installs external tools.";
            }
        }
    }
}
