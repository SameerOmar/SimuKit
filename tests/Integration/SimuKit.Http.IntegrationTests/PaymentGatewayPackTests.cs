#pragma warning disable CA2007 // xUnit continuations preserve the test synchronization context.

using System.Collections.Immutable;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using SimuKit.Abstractions.Models;
using SimuKit.Abstractions.Plugins;
using SimuKit.Defaults;
using SimuKit.Engine;

namespace SimuKit.Http.IntegrationTests;

/// <summary>Runs the supplied gateway request fixtures against isolated loopback SimuKit sessions.</summary>
public sealed class PaymentGatewayPackTests
{
    /// <summary>Executes all ten supplied ordered request fixtures using ephemeral loopback Kestrel endpoints.</summary>
    [Fact]
    public async Task SuppliedGatewayFixturesRunAgainstLocalSimuKitSessions()
    {
        string root = FindPackRoot();
        foreach (string fixturePath in Directory.EnumerateFiles(Path.Combine(root, "tests"), "*.json").OrderBy(path => path, StringComparer.Ordinal))
        {
            string name = Path.GetFileNameWithoutExtension(fixturePath);
            string profilePath = Path.Combine(root, "profiles", name + ".json");
            using JsonDocument profile = JsonDocument.Parse(await File.ReadAllBytesAsync(profilePath).ConfigureAwait(true));
            using JsonDocument fixture = JsonDocument.Parse(await File.ReadAllBytesAsync(fixturePath).ConfigureAwait(true));
            HashSet<string> configuredRules = profile.RootElement.GetProperty("rules").EnumerateArray()
                .Select(rule => rule.GetProperty("id").GetString()!)
                .ToHashSet(StringComparer.Ordinal);
            using DefaultPluginSet plugins = DefaultPluginSet.Create();
            (SimulationDefinition definition, string id) = CreateDefinition(profile.RootElement);
            await using SimulationSession session = await new SimulationBuilder(definition, plugins.Catalog)
                .WithSimulatorProfile(id, profile.RootElement)
                .StartAsync()
                .ConfigureAwait(true);

            using HttpClient client = new HttpClient
            {
                BaseAddress = new Uri(session.GetSimulator(id).Endpoint.Address),
                Timeout = TimeSpan.FromSeconds(15)
            };
            if (fixture.RootElement.TryGetProperty("setupEvent", out JsonElement setupEvent))
            {
                await session.GetSimulator(id).TriggerEventAsync(new SimulatorEvent(setupEvent.GetString()!)).ConfigureAwait(true);
            }

            foreach (JsonElement step in fixture.RootElement.GetProperty("steps").EnumerateArray())
            {
                if (step.TryGetProperty("triggerEvent", out JsonElement eventName))
                {
                    await session.GetSimulator(id).TriggerEventAsync(new SimulatorEvent(eventName.GetString()!)).ConfigureAwait(true);
                    continue;
                }

                using HttpRequestMessage request = CreateRequest(step);
                using HttpResponseMessage response = await client.SendAsync(request).ConfigureAwait(true);
                Assert.True((int)response.StatusCode == step.GetProperty("expectedStatus").GetInt32(),
                    $"{name}/{step.GetProperty("name").GetString()} returned {(int)response.StatusCode}: {await response.Content.ReadAsStringAsync().ConfigureAwait(true)}");

                if ((int)response.StatusCode is >= 200 and < 300)
                {
                    using JsonDocument responseBody = JsonDocument.Parse(await response.Content.ReadAsStringAsync().ConfigureAwait(true));
                    Assert.Equal(JsonValueKind.Object, responseBody.RootElement.ValueKind);
                }

                if (step.TryGetProperty("matchedRuleId", out JsonElement expectedRule))
                {
                    Assert.Contains(expectedRule.GetString()!, configuredRules);
                }

                if (step.TryGetProperty("expectedFixtureStatus", out JsonElement expectedState)
                    && session.GetSimulator(id).Snapshot.Variables.TryGetValue("status", out JsonElement actualState))
                {
                    Assert.Equal(expectedState.GetString(), actualState.GetString());
                }

            }
        }
    }

    /// <summary>Covers decline, pending, synthetic upstream error, invalid transition, and configured delay outcomes.</summary>
    [Fact]
    public async Task StripeSimulatorSupportsNegativeOutcomesInvalidTransitionsAndDelay()
    {
        string root = FindPackRoot();
        using JsonDocument profile = JsonDocument.Parse(await File.ReadAllBytesAsync(Path.Combine(root, "profiles", "stripe.json")).ConfigureAwait(true));
        using DefaultPluginSet plugins = DefaultPluginSet.Create();
        (SimulationDefinition definition, string id) = CreateDefinition(profile.RootElement);
        await using SimulationSession session = await new SimulationBuilder(definition, plugins.Catalog)
            .WithSimulatorProfile(id, profile.RootElement)
            .StartAsync()
            .ConfigureAwait(true);
        using HttpClient client = new HttpClient
        {
            BaseAddress = new Uri(session.GetSimulator(id).Endpoint.Address),
            Timeout = TimeSpan.FromSeconds(10)
        };

        const string createPath = "/v1/payment_intents";
        const string confirmPath = "/v1/payment_intents/pi_simukit_001/confirm";
        const string capturePath = "/v1/payment_intents/pi_simukit_001/capture";
        using (HttpResponseMessage invalidCapture = await client.PostAsync(capturePath, new StringContent(string.Empty)).ConfigureAwait(true))
        {
            Assert.Equal(HttpStatusCode.Conflict, invalidCapture.StatusCode);
        }

        await ResetAndCreateAsync(session, id, client, createPath).ConfigureAwait(true);
        await session.GetSimulator(id).TriggerEventAsync(new SimulatorEvent("DeclinePayments")).ConfigureAwait(true);
        using (HttpResponseMessage declined = await client.PostAsync(confirmPath, new StringContent(string.Empty)).ConfigureAwait(true))
        {
            Assert.Equal(HttpStatusCode.PaymentRequired, declined.StatusCode);
            using JsonDocument body = JsonDocument.Parse(await declined.Content.ReadAsStringAsync().ConfigureAwait(true));
            Assert.Equal("card_declined", body.RootElement.GetProperty("error").GetProperty("code").GetString());
        }

        await ResetAndCreateAsync(session, id, client, createPath).ConfigureAwait(true);
        await session.GetSimulator(id).TriggerEventAsync(new SimulatorEvent("PendingPayments")).ConfigureAwait(true);
        using (HttpResponseMessage pending = await client.PostAsync(confirmPath, new StringContent(string.Empty)).ConfigureAwait(true))
        {
            Assert.Equal(HttpStatusCode.OK, pending.StatusCode);
            using JsonDocument body = JsonDocument.Parse(await pending.Content.ReadAsStringAsync().ConfigureAwait(true));
            Assert.Equal("requires_action", body.RootElement.GetProperty("status").GetString());
        }

        await ResetAndCreateAsync(session, id, client, createPath).ConfigureAwait(true);
        await session.GetSimulator(id).TriggerEventAsync(new SimulatorEvent("ErrorPayments")).ConfigureAwait(true);
        using (HttpResponseMessage upstreamError = await client.PostAsync(confirmPath, new StringContent(string.Empty)).ConfigureAwait(true))
        {
            Assert.Equal(HttpStatusCode.ServiceUnavailable, upstreamError.StatusCode);
        }

        using JsonDocument delayedProfile = AddShortDelayFault(profile);
        (SimulationDefinition delayedDefinition, string delayedId) = CreateDefinition(delayedProfile.RootElement);
        await using SimulationSession delayedSession = await new SimulationBuilder(delayedDefinition, plugins.Catalog)
            .WithSimulatorProfile(delayedId, delayedProfile.RootElement)
            .StartAsync()
            .ConfigureAwait(true);
        using HttpClient delayedClient = new HttpClient
        {
            BaseAddress = new Uri(delayedSession.GetSimulator(delayedId).Endpoint.Address),
            Timeout = TimeSpan.FromSeconds(10)
        };
        await ResetAndCreateAsync(delayedSession, delayedId, delayedClient, createPath).ConfigureAwait(true);
        long start = System.Diagnostics.Stopwatch.GetTimestamp();
        using HttpResponseMessage delayed = await delayedClient.PostAsync(confirmPath, new StringContent(string.Empty)).ConfigureAwait(true);
        TimeSpan elapsed = System.Diagnostics.Stopwatch.GetElapsedTime(start);
        Assert.Equal(HttpStatusCode.OK, delayed.StatusCode);
        Assert.True(elapsed >= TimeSpan.FromMilliseconds(150), $"Configured delay elapsed only {elapsed.TotalMilliseconds} ms.");
    }

    private static async Task ResetAndCreateAsync(SimulationSession session, string id, HttpClient client, string createPath)
    {
        await session.GetSimulator(id).TriggerEventAsync(new SimulatorEvent("ResetFixture")).ConfigureAwait(true);
        using HttpResponseMessage created = await client.PostAsync(createPath, new StringContent(string.Empty)).ConfigureAwait(true);
        Assert.Equal(HttpStatusCode.OK, created.StatusCode);
    }

    private static JsonDocument AddShortDelayFault(JsonDocument profile)
    {
        System.Text.Json.Nodes.JsonObject json = System.Text.Json.Nodes.JsonNode.Parse(profile.RootElement.GetRawText())!.AsObject();
        foreach (System.Text.Json.Nodes.JsonNode? fault in json["faults"]!.AsArray())
        {
            if (fault!["id"]!.GetValue<string>() == "confirm-slow")
            {
                fault["enabled"] = true;
                fault["action"]!["settings"]!["durationMs"] = 200;
            }
        }

        return JsonDocument.Parse(json.ToJsonString());
    }

    internal static HttpRequestMessage CreateRequest(JsonElement step)
    {
        HttpMethod method = new HttpMethod(step.GetProperty("method").GetString()!);
        string path = step.GetProperty("path").GetString()!;
        HttpRequestMessage request = new HttpRequestMessage(method, path);
        if (step.TryGetProperty("encodedBody", out JsonElement encodedBody))
        {
            request.Content = new StringContent(encodedBody.GetString()!, System.Text.Encoding.UTF8,
                step.TryGetProperty("contentType", out JsonElement encodedContentType) ? encodedContentType.GetString()! : "application/x-www-form-urlencoded");
        }
        else if (step.TryGetProperty("body", out JsonElement body) && method != HttpMethod.Get)
        {
            request.Content = JsonContent.Create(body);
            if (step.TryGetProperty("contentType", out JsonElement contentType))
            {
                request.Content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue(contentType.GetString()!);
            }
        }

        return request;
    }

    private static string FindPackRoot()
    {
        DirectoryInfo? directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            string candidate = Path.Combine(directory.FullName, "examples", "Simulators", "PaymentGateways");
            if (Directory.Exists(Path.Combine(candidate, "profiles")) && Directory.Exists(Path.Combine(candidate, "tests")))
            {
                return candidate;
            }

            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("Could not locate examples/Simulators/PaymentGateways.");
    }

    private static (SimulationDefinition Definition, string Id) CreateDefinition(JsonElement profile)
    {
        using JsonDocument empty = JsonDocument.Parse("{}");
        JsonElement transport = profile.GetProperty("transport");
        SimulatorDefinition Simulator = new SimulatorDefinition(
            profile.GetProperty("id").GetString()!,
            profile.GetProperty("name").GetString()!,
            new PluginSelection(transport.GetProperty("plugin").GetString()!, transport.GetProperty("settings")),
            new PluginSelection(profile.GetProperty("protocol").GetProperty("plugin").GetString()!, empty.RootElement),
            new PluginSelection(profile.GetProperty("behavior").GetProperty("plugin").GetString()!, empty.RootElement));
        return (new SimulationDefinition("1.0", "payment-gateway-fixture", ImmutableArray.Create(Simulator)), Simulator.Id);
    }
}
