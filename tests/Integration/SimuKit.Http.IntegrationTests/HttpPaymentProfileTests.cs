#pragma warning disable CA2007 // xUnit continuations preserve the test synchronization context.

using System.Collections.Immutable;
using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using SimuKit.Abstractions.Models;
using SimuKit.Abstractions.Plugins;
using SimuKit.Defaults;
using SimuKit.Engine;

namespace SimuKit.Http.IntegrationTests;

/// <summary>Exercises the shipped payment profile through real loopback Kestrel and HttpClient.</summary>
public sealed class HttpPaymentProfileTests
{
    /// <summary>Routes real JSON requests, serializes behavior, correlates concurrent responses, and honors events.</summary>
    [Fact]
    public async Task PaymentProfileServesStatusPaymentsAndConcurrentRequests()
    {
        using JsonDocument profile = await LoadPaymentProfileAsync().ConfigureAwait(true);
        using DefaultPluginSet plugins = DefaultPluginSet.Create();
        (SimulationDefinition? definition, string? id) = CreateDefinition(profile.RootElement);
        await using SimulationSession session = await new SimulationBuilder(definition, plugins.Catalog)
            .WithSimulatorProfile(id, profile.RootElement).StartAsync().ConfigureAwait(true);
        string endpoint = session.GetSimulator(id).Endpoint.Address;
        using HttpClient client = new HttpClient { BaseAddress = new Uri(endpoint), Timeout = TimeSpan.FromSeconds(15) };

        using HttpResponseMessage status = await client.GetAsync("api/status").ConfigureAwait(true);
        Assert.Equal(HttpStatusCode.OK, status.StatusCode);
        using JsonDocument statusBody = JsonDocument.Parse(await status.Content.ReadAsStringAsync().ConfigureAwait(true));
        Assert.Equal("Ready", statusBody.RootElement.GetProperty("status").GetString());

        using HttpResponseMessage invalid = await client.PostAsJsonAsync("api/payments", new
        {
            amount = 0
        }).ConfigureAwait(true);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);

        Task<HttpResponseMessage>[] requests = Enumerable.Range(1, 16).Select(index => client.PostAsJsonAsync(
            "api/payments", new
            {
                amount = index * 2,
                paymentId = $"test-{index}"
            })).ToArray();
        HttpResponseMessage[] responses = await Task.WhenAll(requests).ConfigureAwait(true);
        try
        {
            Assert.All(responses, response => Assert.Equal(HttpStatusCode.OK, response.StatusCode));
            JsonDocument?[] bodies = await Task.WhenAll(responses.Select(response => response.Content.ReadFromJsonAsync<JsonDocument>())).ConfigureAwait(true);
            try
            {
                Assert.Equal(16, bodies.Select(body => body!.RootElement.GetProperty("transactionId").GetString()).Distinct().Count());
                Assert.Equal(16, session.GetSimulator(id).Snapshot.Variables["transactionCount"].GetInt32());
                Assert.Equal(272, session.GetSimulator(id).Snapshot.Variables["totalProcessed"].GetInt32());
            }
            finally
            {
                foreach (JsonDocument? body in bodies)
                {
                    body?.Dispose();
                }
            }
        }
        finally
        {
            foreach (HttpResponseMessage? response in responses)
            {
                response.Dispose();
            }
        }

        await session.GetSimulator(id).TriggerEventAsync(new SimulatorEvent("DeclinePayments")).ConfigureAwait(true);
        using HttpResponseMessage declined = await client.PostAsJsonAsync("api/payments", new
        {
            amount = 75
        }).ConfigureAwait(true);
        using JsonDocument declinedBody = JsonDocument.Parse(await declined.Content.ReadAsStringAsync().ConfigureAwait(true));
        Assert.Equal("Declined", declinedBody.RootElement.GetProperty("status").GetString());
    }

    /// <summary>Rejects malformed requests through configured behavior, enforces body limits and releases the bound port.</summary>
    [Fact]
    public async Task InvalidPaymentAndOversizedBodyAreHandledAndSessionCleansUp()
    {
        using JsonDocument profile = await LoadPaymentProfileAsync().ConfigureAwait(true);
        using JsonDocument edited = JsonDocument.Parse("""{"schemaVersion":"1.0","enabled":true,"id":"payment-terminal","name":"Payment","transport":{"plugin":"transport.http","settings":{"host":"127.0.0.1","port":0,"maximumRequestBodyBytes":256}},"protocol":{"plugin":"protocol.http"},"behavior":{"plugin":"behavior.generic","initialState":"Ready","states":["Ready","Approved","Declined"],"variables":{"transactionCount":0,"totalProcessed":0,"paymentApproved":true,"lastTransactionId":null}},"rules":[{"id":"invalid","match":{"method":"POST","path":"/api/payments"},"response":{"statusCode":400,"body":{"error":"Invalid amount"}}}],"defaultResponse":{"statusCode":404,"body":{"error":"No matching rule"}}}""");
        using DefaultPluginSet plugins = DefaultPluginSet.Create();
        (SimulationDefinition? definition, string? id) = CreateDefinition(edited.RootElement);
        SimulationSession session = await new SimulationBuilder(definition, plugins.Catalog).WithSimulatorProfile(id, edited.RootElement).StartAsync().ConfigureAwait(true);
        string endpoint = session.GetSimulator(id).Endpoint.Address;
        using HttpClient client = new HttpClient { BaseAddress = new Uri(endpoint), Timeout = TimeSpan.FromSeconds(5) };
        using HttpResponseMessage bad = await client.PostAsync("api/payments", new StringContent("not-json")).ConfigureAwait(true);
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        using HttpResponseMessage oversized = await client.PostAsync("api/payments", new StringContent(new string('x', 512))).ConfigureAwait(true);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, oversized.StatusCode);

        await session.DisposeAsync().ConfigureAwait(true);
        using TcpClient socket = new TcpClient();
        await Assert.ThrowsAsync<SocketException>(() => socket.ConnectAsync(IPAddress.Loopback, new Uri(endpoint).Port)).ConfigureAwait(true);
    }

    /// <summary>Client cancellation removes a pending correlation and does not prevent later requests from completing.</summary>
    [Fact]
    public async Task CancelledRequestDoesNotConsumeLaterCorrelation()
    {
        using JsonDocument profile = JsonDocument.Parse("""{"schemaVersion":"1.0","enabled":true,"id":"payment-terminal","name":"Payment","transport":{"plugin":"transport.http","settings":{"host":"127.0.0.1","port":0,"requestTimeoutMs":10000}},"protocol":{"plugin":"protocol.http"},"behavior":{"plugin":"behavior.generic","initialState":"Ready","states":["Ready"],"variables":{}},"rules":[{"id":"slow","match":{"method":"GET","path":"/slow"},"response":{"statusCode":200,"body":{"ok":true},"delayMs":2000}},{"id":"ok","match":{"method":"GET","path":"/ok"},"response":{"statusCode":202,"body":{"ok":true}}}]}""");
        using DefaultPluginSet plugins = DefaultPluginSet.Create();
        (SimulationDefinition? definition, string? id) = CreateDefinition(profile.RootElement);
        await using SimulationSession session = await new SimulationBuilder(definition, plugins.Catalog).WithSimulatorProfile(id, profile.RootElement).StartAsync().ConfigureAwait(true);
        using HttpClient client = new HttpClient { BaseAddress = new Uri(session.GetSimulator(id).Endpoint.Address), Timeout = TimeSpan.FromSeconds(5) };
        using CancellationTokenSource cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await client.GetAsync("slow", cancellation.Token).ConfigureAwait(true)).ConfigureAwait(true);
        using HttpResponseMessage response = await client.GetAsync("ok").ConfigureAwait(true);
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
    }

    /// <summary>Captures route/query/header values and delivers callbacks only to an explicit target ID allowlist.</summary>
    [Fact]
    public async Task HttpRouteMetadataAndControlledCallbackAreSupported()
    {
        WebApplicationBuilder receiver = WebApplication.CreateSlimBuilder();
        receiver.WebHost.ConfigureKestrel(options => options.Listen(IPAddress.Loopback, 0));
        TaskCompletionSource<string> receivedCallback = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        int redirectHits = 0;
        WebApplication callbackServer = receiver.Build();
        callbackServer.MapPost("/notify", async context =>
        {
            using StreamReader body = new StreamReader(context.Request.Body);
            receivedCallback.TrySetResult(await body.ReadToEndAsync(context.RequestAborted).ConfigureAwait(false));
            context.Response.StatusCode = StatusCodes.Status302Found;
            context.Response.Headers.Location = "/redirect";
        });
        callbackServer.MapPost("/redirect", (HttpContext context) =>
        {
            Interlocked.Increment(ref redirectHits);
            context.Response.StatusCode = StatusCodes.Status204NoContent;
            return Task.CompletedTask;
        });
        await callbackServer.StartAsync().ConfigureAwait(true);
        try
        {
            string address = callbackServer.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single();
            Uri callbackTarget = new Uri(new Uri(address), "notify");
            string source = """{"schemaVersion":"1.0","enabled":true,"id":"http-test","name":"HTTP","transport":{"plugin":"transport.http","settings":{"port":0,"callbackAllowlist":{"receipt":"@target@"},"allowPrivateCallbackTargets":true}},"protocol":{"plugin":"protocol.http"},"behavior":{"plugin":"behavior.generic","initialState":"Ready","states":["Ready"],"variables":{}},"rules":[{"id":"receipt","match":{"method":"POST","path":"/items/{id}","query":{"mode":"test"},"headers":{"x-device":"sim"},"contentType":"application/json"},"actions":[{"type":"callback","target":"receipt","body":{"itemId":"@route@","mode":"@query@"}}],"response":{"statusCode":202,"headers":{"X-Device":"simukit"},"body":{"itemId":"@route@","mode":"@query@","device":"@header@"}}},{"id":"denied","priority":-1,"match":{"method":"GET","path":"/denied"},"actions":[{"type":"callback","target":"not-allowlisted","body":{"secret":"must-not-leave"}}],"response":{"statusCode":200,"body":{"ok":true}}}]}"""
                    .Replace("@target@", callbackTarget.ToString(), StringComparison.Ordinal)
                    .Replace("@route@", "$" + "{request.route.id}", StringComparison.Ordinal)
                    .Replace("@query@", "$" + "{request.query.mode}", StringComparison.Ordinal)
                    .Replace("@header@", "$" + "{request.header.x-device}", StringComparison.Ordinal);
            using JsonDocument profile = JsonDocument.Parse(source);
            using DefaultPluginSet plugins = DefaultPluginSet.Create();
            (SimulationDefinition? definition, string? id) = CreateDefinition(profile.RootElement);
            await using SimulationSession session = await new SimulationBuilder(definition, plugins.Catalog).WithSimulatorProfile(id, profile.RootElement).StartAsync().ConfigureAwait(true);
            using HttpClient client = new HttpClient { BaseAddress = new Uri(session.GetSimulator(id).Endpoint.Address), Timeout = TimeSpan.FromSeconds(5) };
            using HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Post, "items/42?mode=test") { Content = JsonContent.Create(new { itemId = "body-value" }) };
            request.Headers.Add("x-device", "sim");
            using HttpResponseMessage response = await client.SendAsync(request).ConfigureAwait(true);
            Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
            Assert.Equal("simukit", response.Headers.GetValues("X-Device").Single());
            using JsonDocument responseBody = JsonDocument.Parse(await response.Content.ReadAsStringAsync().ConfigureAwait(true));
            Assert.Equal("42", responseBody.RootElement.GetProperty("itemId").GetString());
            Assert.Equal("test", responseBody.RootElement.GetProperty("mode").GetString());
            Assert.Equal("sim", responseBody.RootElement.GetProperty("device").GetString());
            using HttpResponseMessage denied = await client.GetAsync("denied").ConfigureAwait(true);
            Assert.Equal(HttpStatusCode.OK, denied.StatusCode);
            using CancellationTokenSource callbackDeadline = new CancellationTokenSource(TimeSpan.FromSeconds(3));
            Assert.Equal("""{"itemId":"42","mode":"test"}""", await receivedCallback.Task.WaitAsync(callbackDeadline.Token).ConfigureAwait(true));
            await WaitForDiagnosticAsync(session, "HTTP_CALLBACK_COMPLETED", callbackDeadline.Token).ConfigureAwait(true);
            Assert.Contains(session.Diagnostics, diagnostic => diagnostic.Code == "HTTP_CALLBACK_COMPLETED" && diagnostic.Message.Contains("status 302", StringComparison.Ordinal));
            Assert.Equal(0, Volatile.Read(ref redirectHits));
            Assert.Contains(session.Diagnostics, diagnostic => diagnostic.Code == "HTTP_CALLBACK_DENIED");
        }
        finally { await callbackServer.StopAsync().ConfigureAwait(true); await callbackServer.DisposeAsync().ConfigureAwait(true); }
    }

    private static async Task WaitForDiagnosticAsync(SimulationSession session, string code, CancellationToken cancellationToken)
    {
        while (!session.Diagnostics.Any(diagnostic => diagnostic.Code == code))
        {
            await Task.Delay(TimeSpan.FromMilliseconds(10), cancellationToken).ConfigureAwait(true);
        }
    }

    private static async Task<JsonDocument> LoadPaymentProfileAsync()
    {
        DirectoryInfo? directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            string path = Path.Combine(directory.FullName, "profiles", "payment-terminal.json");
            if (File.Exists(path))
            {
                return JsonDocument.Parse(await File.ReadAllTextAsync(path).ConfigureAwait(true));
            }

            directory = directory.Parent;
        }

        throw new FileNotFoundException("Could not locate profiles/payment-terminal.json.");
    }

    private static (SimulationDefinition Definition, string Id) CreateDefinition(JsonElement profile)
    {
        using JsonDocument empty = JsonDocument.Parse("{}");
        JsonElement transport = profile.GetProperty("transport");
        SimulatorDefinition Simulator = new SimulatorDefinition(profile.GetProperty("id").GetString()!, profile.GetProperty("name").GetString()!,
            new PluginSelection(transport.GetProperty("plugin").GetString()!, transport.TryGetProperty("settings", out JsonElement transportSettings) ? transportSettings : empty.RootElement),
            new PluginSelection(profile.GetProperty("protocol").GetProperty("plugin").GetString()!, empty.RootElement),
            new PluginSelection(profile.GetProperty("behavior").GetProperty("plugin").GetString()!, empty.RootElement));
        return (new SimulationDefinition("1.0", "payment-http", ImmutableArray.Create(Simulator)), Simulator.Id);
    }
}
