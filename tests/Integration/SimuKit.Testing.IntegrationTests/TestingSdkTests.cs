#pragma warning disable CA2007 // xUnit continuations preserve the test synchronization context.

using System.IO.Ports;
using System.Net;
using System.Net.Http.Json;
using SimuKit.Engine;
using SimuKit.Testing.Defaults;
using Xunit;

namespace SimuKit.Testing.IntegrationTests;

/// <summary>Integration coverage for the framework-neutral testing SDK.</summary>
public sealed class TestingSdkTests
{
    /// <summary>Verifies real HTTP execution, overlays, asynchronous waits, and assertions.</summary>
    [Fact]
    public async Task HttpWorkspaceSupportsOverridesWaitsAndAssertionsWithoutChangingSourceProfile()
    {
        using TestComposition composition = TestComposition.Create();
        string profilePath = Path.Combine(Path.GetDirectoryName(composition.WorkspacePath)!, "profiles", "payment-terminal.json");
        string original = await File.ReadAllTextAsync(profilePath).ConfigureAwait(true);
        SimuKitHostBuilder builder = composition.CreateBuilder()
            .ConfigureSimulator("payment-terminal", Simulator => Simulator.SetVariable("totalProcessed", 10));
        await using SimuKitHost host = await builder.StartAsync().ConfigureAwait(true);
        SimuKitTestSimulator terminal = host.GetSimulator("payment-terminal");
        using HttpClient client = new HttpClient { BaseAddress = new Uri(terminal.Endpoint.Address), Timeout = TimeSpan.FromSeconds(5) };
        using HttpResponseMessage response = await client.PostAsJsonAsync("api/payments", new
        {
            amount = 7,
            paymentId = "test-one"
        }).ConfigureAwait(true);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        await terminal.WaitForRuleAsync("process-payment", TimeSpan.FromSeconds(3)).ConfigureAwait(true);
        terminal.VerifyRuleMatched("process-payment", Times.Once);
        terminal.VerifyVariable("totalProcessed", 17);
        terminal.VerifyState("Approved");
        terminal.VerifySequence([new TraceExpectation("BehaviorDiagnostic"), new TraceExpectation("StateCommitted")]);
        Assert.Equal(original, await File.ReadAllTextAsync(profilePath).ConfigureAwait(true));
    }

    /// <summary>Loads a single JSON profile without requiring a hand-authored workspace file.</summary>
    [Fact]
    public async Task SingleSimulatorProfileStartsThroughTemporaryValidatedWorkspace()
    {
        using TestComposition composition = TestComposition.Create();
        SimuKitHostBuilder builder = SimuKitHost.CreateBuilder()
            .AddDefaultPlugins()
            .LoadSimulator(composition.PaymentProfilePath)
            .ConfigureSimulator("payment-terminal", Simulator => Simulator.SetVariable("totalProcessed", 5));
        await using SimuKitHost host = await builder.StartAsync().ConfigureAwait(true);
        SimuKitTestSimulator terminal = host.GetSimulator("payment-terminal");
        Assert.Equal("http", terminal.Endpoint.Kind);
        terminal.VerifyVariable("totalProcessed", 5);
    }

    /// <summary>Verifies twenty concurrent hosts bind unique HTTP endpoints and retain isolated state.</summary>
    [Fact]
    public async Task TwentyParallelHttpSessionsHaveIndependentEndpointsAndState()
    {
        using TestComposition composition = TestComposition.Create();
        SimuKitHostBuilder[] builders = Enumerable.Range(0, 20).Select(_ => composition.CreateBuilder()).ToArray();
        List<SimuKitHost> hosts = new List<SimuKitHost>();
        try
        {
            hosts.AddRange(await Task.WhenAll(builders.Select(builder => builder.StartAsync().AsTask())).ConfigureAwait(true));
            string[] addresses = hosts.Select(host => host.GetSimulator("payment-terminal").Endpoint.Address).ToArray();
            Assert.Equal(hosts.Count, addresses.Distinct(StringComparer.Ordinal).Count());
            (SimuKitHost host, SimuKitTestSimulator terminal, HttpStatusCode StatusCode)[] responses = await Task.WhenAll(hosts.Select(async (host, index) =>
            {
                SimuKitTestSimulator terminal = host.GetSimulator("payment-terminal");
                using HttpClient client = new HttpClient { BaseAddress = new Uri(terminal.Endpoint.Address), Timeout = TimeSpan.FromSeconds(10) };
                using HttpResponseMessage response = await client.PostAsJsonAsync("api/payments", new
                {
                    amount = index + 1,
                    paymentId = $"parallel-{index}"
                }).ConfigureAwait(false);
                return (host, terminal, response.StatusCode);
            })).ConfigureAwait(true);
            Assert.All(responses, value => Assert.Equal(HttpStatusCode.OK, value.StatusCode));
            Assert.All(responses, value => value.terminal.VerifyVariable("transactionCount", 1));
            Assert.Equal(hosts.Count, responses.Select(value => value.host.Id).Distinct().Count());
        }
        finally
        {
            foreach (SimuKitHost host in hosts)
            {
                await host.DisposeAsync().ConfigureAwait(true);
            }
        }
    }

    /// <summary>Ensures history truncation prevents a false exact rule-count assertion.</summary>
    [Fact]
    public async Task BoundedHistoryMakesRuleCountInconclusiveAfterTruncation()
    {
        using TestComposition composition = TestComposition.Create();
        SimulationEngineOptions options = new SimulationEngineOptions(traceCapacity: 16);
        await using SimuKitHost host = await composition.CreateBuilder(engineOptions: options).StartAsync().ConfigureAwait(true);
        SimuKitTestSimulator terminal = host.GetSimulator("payment-terminal");
        using HttpClient client = new HttpClient { BaseAddress = new Uri(terminal.Endpoint.Address), Timeout = TimeSpan.FromSeconds(5) };
        for (int index = 0; index < 8; index++)
        {
            using HttpResponseMessage response = await client.PostAsJsonAsync("api/payments", new
            {
                amount = 1,
                paymentId = $"bounded-{index}"
            }).ConfigureAwait(true);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        Assert.Throws<HistoryTruncatedException>(() => terminal.VerifyRuleMatched("process-payment", Times.Exactly(8)));
        Assert.True(host.GetTraceSnapshot().DroppedRecordCount > 0);
    }

    /// <summary>Exercises serial and HTTP endpoints together in one session using real Windows COM ports.</summary>
    [SerialLoomSdkFact]
    public async Task SerialAndHttpEndpointsRunInOneSession()
    {
        using TestComposition composition = TestComposition.Create(includeCash: true);
        await using SimuKitHost host = await composition.CreateBuilder(includeSerialLoom: true).StartAsync().ConfigureAwait(true);
        SimuKitTestSimulator cash = host.GetSimulator("cash-acceptor");
        SimuKitTestSimulator terminal = host.GetSimulator("payment-terminal");
        using SerialPort serial = new SerialPort(cash.Endpoint.Address, 9600, Parity.None, 8, StopBits.One) { ReadTimeout = 5000 };
        serial.Open();
        using CancellationTokenSource deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await serial.BaseStream.WriteAsync(new byte[] { 0x02, 0x02, 0x03 }, deadline.Token).ConfigureAwait(true);
        byte[] acknowledgement = new byte[1];
        await serial.BaseStream.ReadExactlyAsync(acknowledgement, deadline.Token).ConfigureAwait(true);
        Assert.Equal(new byte[] { 0x06 }, acknowledgement);
        await cash.WaitForStateAsync("Enabled", TimeSpan.FromSeconds(3), deadline.Token).ConfigureAwait(true);
        await cash.WaitForRuleAsync("enable", TimeSpan.FromSeconds(3), deadline.Token).ConfigureAwait(true);

        await cash.TriggerEventAsync("InsertBanknote", new
        {
            denomination = 50
        }, deadline.Token).ConfigureAwait(true);
        byte[] banknote = new byte[4];
        await serial.BaseStream.ReadExactlyAsync(banknote, deadline.Token).ConfigureAwait(true);
        Assert.Equal(new byte[] { 0x02, 0x10, 0x32, 0x03 }, banknote);
        cash.VerifyVariable("totalAccepted", 50);

        using HttpClient client = new HttpClient { BaseAddress = new Uri(terminal.Endpoint.Address), Timeout = TimeSpan.FromSeconds(5) };
        using HttpResponseMessage payment = await client.PostAsJsonAsync("api/payments", new
        {
            amount = 100,
            paymentId = "same-session"
        }, deadline.Token).ConfigureAwait(true);
        Assert.Equal(HttpStatusCode.OK, payment.StatusCode);
        await terminal.WaitForRuleAsync("process-payment", TimeSpan.FromSeconds(3), deadline.Token).ConfigureAwait(true);
        terminal.VerifyVariable("totalProcessed", 100);
    }

    private sealed class SerialLoomSdkFactAttribute : FactAttribute
    {
        public SerialLoomSdkFactAttribute()
        {
            if (!OperatingSystem.IsWindows())
            {
                Skip = "Same-session serial integration requires the Windows SerialLoom provider.";
            }
            else if (!StringComparer.Ordinal.Equals(Environment.GetEnvironmentVariable("SIMUKIT_RUN_SERIALLOOM_POC"), "1"))
            {
                Skip = "Set SIMUKIT_RUN_SERIALLOOM_POC=1 on a trusted runner with SerialLoom installed and automation enabled.";
            }
            else if (!File.Exists(Environment.GetEnvironmentVariable("SIMUKIT_SERIALLOOM_CLI")))
            {
                Skip = "SIMUKIT_SERIALLOOM_CLI must point to an installed SerialLoom CLI.";
            }
        }
    }
}
