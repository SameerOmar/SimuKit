#pragma warning disable CA2007 // xUnit continuations preserve the test synchronization context.

using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using SimuKit.Abstractions.Models;
using SimuKit.Abstractions.Plugins;
using SimuKit.Defaults;
using SimuKit.Engine;

namespace SimuKit.Http.IntegrationTests;

/// <summary>Verifies native post-commit webhook actions against a real local receiver for every supplied gateway profile.</summary>
public sealed class WebhookPluginIntegrationTests
{
    /// <summary>Exercises each profile against an ephemeral loopback receiver and verifies its signature locally.</summary>
    [Fact]
    public async Task AllTenGatewayProfilesDeliverLocallyAndProduceVerifiableProviderSignatures()
    {
        string root = FindPackRoot();
        ConcurrentDictionary<string, ConcurrentQueue<ReceivedWebhook>> received = new(StringComparer.Ordinal);
        WebApplicationBuilder receiverBuilder = WebApplication.CreateSlimBuilder();
        receiverBuilder.WebHost.ConfigureKestrel(options => options.Listen(IPAddress.Loopback, 0));
        WebApplication receiver = receiverBuilder.Build();
        receiver.MapPost("/webhooks/{provider}", async context =>
        {
            using MemoryStream body = new MemoryStream();
            await context.Request.Body.CopyToAsync(body, context.RequestAborted).ConfigureAwait(true);
            Dictionary<string, string> headers = context.Request.Headers.ToDictionary(item => item.Key, item => item.Value.ToString(), StringComparer.OrdinalIgnoreCase);
            received.GetOrAdd(context.Request.RouteValues["provider"]!.ToString()!, _ => new ConcurrentQueue<ReceivedWebhook>())
                .Enqueue(new ReceivedWebhook(body.ToArray(), headers, new Uri($"http://127.0.0.1:{context.Connection.LocalPort}{context.Request.Path}{context.Request.QueryString}")));
            context.Response.StatusCode = StatusCodes.Status204NoContent;
        });
        await receiver.StartAsync().ConfigureAwait(true);
        try
        {
            string address = receiver.Services.GetRequiredService<Microsoft.AspNetCore.Hosting.Server.IServer>()
                .Features.Get<Microsoft.AspNetCore.Hosting.Server.Features.IServerAddressesFeature>()!.Addresses.Single();
            using DefaultPluginSet plugins = DefaultPluginSet.Create();
            foreach (string fixturePath in Directory.EnumerateFiles(Path.Combine(root, "tests"), "*.json").OrderBy(path => path, StringComparer.Ordinal))
            {
                string id = Path.GetFileNameWithoutExtension(fixturePath);
                string callback = new Uri(new Uri(address), $"webhooks/{id}").AbsoluteUri;
                JsonObject profileNode = JsonNode.Parse(await File.ReadAllBytesAsync(Path.Combine(root, "profiles", id + ".json")).ConfigureAwait(true))!.AsObject();
                profileNode["webhooks"]!["callbackUrl"] = callback;
                using JsonDocument profile = JsonDocument.Parse(profileNode.ToJsonString());
                using JsonDocument fixture = JsonDocument.Parse(await File.ReadAllBytesAsync(fixturePath).ConfigureAwait(true));
                (SimulationDefinition definition, string simulatorId) = CreateDefinition(profile.RootElement);
                await using SimulationSession session = await new SimulationBuilder(definition, plugins.Catalog)
                    .WithSimulatorProfile(simulatorId, profile.RootElement)
                    .StartAsync()
                    .ConfigureAwait(true);
                using HttpClient api = new HttpClient { BaseAddress = new Uri(session.GetSimulator(simulatorId).Endpoint.Address), Timeout = TimeSpan.FromSeconds(10) };

                if (fixture.RootElement.TryGetProperty("setupEvent", out JsonElement setupEvent))
                    await session.GetSimulator(simulatorId).TriggerEventAsync(new SimulatorEvent(setupEvent.GetString()!)).ConfigureAwait(true);
                foreach (JsonElement step in fixture.RootElement.GetProperty("steps").EnumerateArray())
                {
                    if (step.TryGetProperty("triggerEvent", out JsonElement eventName))
                    {
                        await session.GetSimulator(simulatorId).TriggerEventAsync(new SimulatorEvent(eventName.GetString()!)).ConfigureAwait(true);
                        continue;
                    }

                    using HttpRequestMessage request = PaymentGatewayPackTests.CreateRequest(step);
                    using HttpResponseMessage response = await api.SendAsync(request).ConfigureAwait(true);
                    Assert.Equal(step.GetProperty("expectedStatus").GetInt32(), (int)response.StatusCode);
                }

                if (id == "braintree")
                    await session.GetSimulator(simulatorId).TriggerEventAsync(new SimulatorEvent("SettleTransaction")).ConfigureAwait(true);

                ReceivedWebhook notification = await WaitForWebhookAsync(received, id, TimeSpan.FromSeconds(5)).ConfigureAwait(true);
                VerifySignature(id, callback, notification, profile.RootElement.GetProperty("webhooks"));
                ImmutableArray<PluginActionHistoryEntry> history = await WaitForDeliveredHistoryAsync(session.GetSimulator(simulatorId), TimeSpan.FromSeconds(5)).ConfigureAwait(true);
                Assert.Contains(history, entry => entry.Status is "Delivered" or "DuplicateDelivered");
            }
        }
        finally
        {
            await receiver.StopAsync().ConfigureAwait(true);
            await receiver.DisposeAsync().ConfigureAwait(true);
        }
    }

    /// <summary>Checks asynchronous retry and deterministic fault behavior against a loopback-only Kestrel receiver.</summary>
    [Fact]
    public async Task DeliveryRetriesAndConfiguredFaultModesAreObservableInHistory()
    {
        string root = FindPackRoot();
        ConcurrentDictionary<string, ConcurrentQueue<ReceivedWebhook>> received = new(StringComparer.Ordinal);
        ConcurrentDictionary<string, int> attempts = new(StringComparer.Ordinal);
        WebApplicationBuilder builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.ConfigureKestrel(options => options.Listen(IPAddress.Loopback, 0));
        WebApplication receiver = builder.Build();
        receiver.MapPost("/webhooks/{mode}", async context =>
        {
            using MemoryStream body = new MemoryStream();
            await context.Request.Body.CopyToAsync(body, context.RequestAborted).ConfigureAwait(true);
            string mode = context.Request.RouteValues["mode"]!.ToString()!;
            Dictionary<string, string> headers = context.Request.Headers.ToDictionary(item => item.Key, item => item.Value.ToString(), StringComparer.OrdinalIgnoreCase);
            received.GetOrAdd(mode, _ => new ConcurrentQueue<ReceivedWebhook>()).Enqueue(new ReceivedWebhook(body.ToArray(), headers,
                new Uri($"http://127.0.0.1:{context.Connection.LocalPort}{context.Request.Path}{context.Request.QueryString}")));
            int attempt = attempts.AddOrUpdate(mode, 1, (_, previous) => previous + 1);
            context.Response.StatusCode = mode == "retry" && attempt == 1 ? StatusCodes.Status503ServiceUnavailable : StatusCodes.Status204NoContent;
        });
        await receiver.StartAsync().ConfigureAwait(true);
        try
        {
            string address = receiver.Services.GetRequiredService<Microsoft.AspNetCore.Hosting.Server.IServer>()
                .Features.Get<Microsoft.AspNetCore.Hosting.Server.Features.IServerAddressesFeature>()!.Addresses.Single();
            using DefaultPluginSet plugins = DefaultPluginSet.Create();
            using JsonDocument baseProfile = JsonDocument.Parse(await File.ReadAllBytesAsync(Path.Combine(root, "profiles", "stripe.json")).ConfigureAwait(true));
            using JsonDocument fixture = JsonDocument.Parse(await File.ReadAllBytesAsync(Path.Combine(root, "tests", "stripe.json")).ConfigureAwait(true));
            JsonElement createIntent = fixture.RootElement.GetProperty("steps")[0];

            foreach (string mode in new[] { "retry", "duplicate", "drop", "malformed", "invalid-signature" })
            {
                JsonObject profileNode = JsonNode.Parse(baseProfile.RootElement.GetRawText())!.AsObject();
                profileNode["webhooks"]!["callbackUrl"] = new Uri(new Uri(address), $"webhooks/{mode}").AbsoluteUri;
                profileNode["webhooks"]!["faultMode"] = mode == "retry" ? "normal" : mode;
                profileNode["webhooks"]!["maxAttempts"] = 3;
                profileNode["webhooks"]!["retryDelaysMs"] = new JsonArray(0, 0);
                using JsonDocument profile = JsonDocument.Parse(profileNode.ToJsonString());
                (SimulationDefinition definition, string simulatorId) = CreateDefinition(profile.RootElement);
                await using SimulationSession session = await new SimulationBuilder(definition, plugins.Catalog)
                    .WithSimulatorProfile(simulatorId, profile.RootElement).StartAsync().ConfigureAwait(true);
                using HttpClient api = new HttpClient { BaseAddress = new Uri(session.GetSimulator(simulatorId).Endpoint.Address), Timeout = TimeSpan.FromSeconds(10) };
                await session.GetSimulator(simulatorId).TriggerEventAsync(new SimulatorEvent("ResetFixture")).ConfigureAwait(true);
                using HttpRequestMessage request = PaymentGatewayPackTests.CreateRequest(createIntent);
                using HttpResponseMessage response = await api.SendAsync(request).ConfigureAwait(true);
                Assert.Equal(HttpStatusCode.OK, response.StatusCode);

                string finalStatus = mode switch { "drop" => "Dropped", "duplicate" => "DuplicateDelivered", "retry" or "malformed" or "invalid-signature" => "Delivered", _ => "Failed" };
                ImmutableArray<PluginActionHistoryEntry> history = await WaitForHistoryStatusAsync(session.GetSimulator(simulatorId), finalStatus, TimeSpan.FromSeconds(5)).ConfigureAwait(true);
                PluginActionHistoryEntry[] deliveryHistory = history.Where(entry => entry.Status is "Retrying" or "Dropped" or "Delivered" or "DuplicateDelivered").ToArray();

                if (mode == "retry")
                {
                    Assert.Equal(2, attempts[mode]);
                    Assert.Contains(deliveryHistory, entry => entry.Status == "Retrying" && entry.ResponseStatusCode == 503);
                    Assert.Contains(deliveryHistory, entry => entry.Status == "Delivered" && entry.Attempt == 2);
                }
                else if (mode == "duplicate")
                {
                    Assert.Equal(2, attempts[mode]);
                    Assert.Contains(deliveryHistory, entry => entry.Status == "DuplicateDelivered");
                }
                else if (mode == "drop")
                {
                    Assert.False(attempts.ContainsKey(mode));
                    Assert.Contains(deliveryHistory, entry => entry.Status == "Dropped");
                }
                else
                {
                    Assert.Equal(1, attempts[mode]);
                    Assert.Single(received[mode]);
                    Assert.True(received[mode].TryPeek(out ReceivedWebhook? notification));
                    Assert.NotNull(notification);
                    if (mode == "malformed") Assert.ThrowsAny<JsonException>(() => JsonDocument.Parse(notification.Body));
                    if (mode == "invalid-signature") Assert.Equal("invalid-signature", notification.Headers["Stripe-Signature"]);
                }
            }
        }
        finally
        {
            await receiver.StopAsync().ConfigureAwait(true);
            await receiver.DisposeAsync().ConfigureAwait(true);
        }
    }

    private static void VerifySignature(string gateway, string callbackUrl, ReceivedWebhook received, JsonElement configuration)
    {
        byte[] key = Encoding.UTF8.GetBytes(configuration.GetProperty("secret").GetString()!);
        switch (gateway)
        {
            case "stripe":
            {
                string[] parts = received.Headers["Stripe-Signature"].Split(',');
                string timestamp = parts[0][2..];
                string signature = parts.Single(item => item.StartsWith("v1=", StringComparison.Ordinal))[3..];
                byte[] signed = Encoding.UTF8.GetBytes(timestamp + ".").Concat(received.Body).ToArray();
                Assert.Equal(Convert.ToHexString(HMACSHA256.HashData(key, signed)).ToLowerInvariant(), signature);
                Stripe.Event parsed = Stripe.EventUtility.ConstructEvent(Encoding.UTF8.GetString(received.Body), received.Headers["Stripe-Signature"],
                    configuration.GetProperty("secret").GetString()!, 300,
                    long.Parse(timestamp, NumberStyles.None, CultureInfo.InvariantCulture), throwOnApiVersionMismatch: false);
                Assert.False(string.IsNullOrWhiteSpace(parsed.Type));
                break;
            }
            case "paypal":
            {
                using JsonDocument body = JsonDocument.Parse(received.Body);
                string transmission = received.Headers["PAYPAL-TRANSMISSION-ID"];
                string time = received.Headers["PAYPAL-TRANSMISSION-TIME"];
                string webhookId = configuration.TryGetProperty("webhookId", out JsonElement webhook) ? webhook.GetString()! : "SIMUKIT_WEBHOOK_ID";
                uint crc = Crc32(received.Body);
                string canonical = $"{transmission}|{time}|{webhookId}|{crc}";
                byte[] publicKey = Convert.FromBase64String(received.Headers["X-SimuKit-Test-Public-Key"]);
                using RSA rsa = RSA.Create();
                rsa.ImportSubjectPublicKeyInfo(publicKey, out _);
                Assert.True(rsa.VerifyData(Encoding.UTF8.GetBytes(canonical), Convert.FromBase64String(received.Headers["PAYPAL-TRANSMISSION-SIG"]), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));
                Assert.False(string.IsNullOrWhiteSpace(body.RootElement.GetProperty("event_type").GetString()));
                break;
            }
            case "adyen":
            {
                using JsonDocument body = JsonDocument.Parse(received.Body);
                JsonElement item = body.RootElement.GetProperty("notificationItems")[0].GetProperty("NotificationRequestItem");
                JsonElement amount = item.GetProperty("amount");
                string[] fields = [item.GetProperty("pspReference").GetString()!, item.GetProperty("originalReference").GetString()!, item.GetProperty("merchantAccountCode").GetString()!, item.GetProperty("merchantReference").GetString()!, amount.GetProperty("value").GetRawText(), amount.GetProperty("currency").GetString()!, item.GetProperty("eventCode").GetString()!, item.GetProperty("success").GetString()!];
                string canonical = string.Join(':', fields.Select(value => value.Replace("\\", "\\\\", StringComparison.Ordinal).Replace(":", "\\:", StringComparison.Ordinal)));
                byte[] hmacKey = Convert.FromHexString(configuration.GetProperty("secret").GetString()!);
                string signature = Convert.ToBase64String(HMACSHA256.HashData(hmacKey, Encoding.UTF8.GetBytes(canonical)));
                Assert.Equal(signature, item.GetProperty("additionalData").GetProperty("hmacSignature").GetString());
                break;
            }
            case "square":
            {
                byte[] prefix = Encoding.UTF8.GetBytes(callbackUrl);
                byte[] data = prefix.Concat(received.Body).ToArray();
                Assert.Equal(Convert.ToBase64String(HMACSHA256.HashData(key, data)), received.Headers["x-square-hmacsha256-signature"]);
                break;
            }
            case "braintree":
            {
                Dictionary<string, string> form = ParseForm(received.Body);
                string payload = form["bt_payload"];
                string signature = form["bt_signature"];
                byte[] derived = SHA1.HashData(key);
                string expected = "simukit_public|" + Convert.ToHexString(HMACSHA1.HashData(derived, Encoding.UTF8.GetBytes(payload))).ToLowerInvariant();
                Assert.Equal(expected, signature);
                Assert.Contains("<notification>", Encoding.UTF8.GetString(Convert.FromBase64String(payload.TrimEnd('\n'))), StringComparison.Ordinal);
                break;
            }
            case "authorize-net":
                Assert.Equal("sha512=" + Convert.ToHexString(HMACSHA512.HashData(Convert.FromHexString(configuration.GetProperty("secret").GetString()!), received.Body)).ToLowerInvariant(), received.Headers["X-ANET-Signature"]);
                break;
            case "checkout-com":
                Assert.Equal(Convert.ToHexString(HMACSHA256.HashData(key, received.Body)).ToLowerInvariant(), received.Headers["Cko-Signature"]);
                break;
            case "razorpay":
                Assert.Equal(Convert.ToHexString(HMACSHA256.HashData(key, received.Body)).ToLowerInvariant(), received.Headers["X-Razorpay-Signature"]);
                break;
            case "mollie":
                Assert.Equal("id=tr_simukit001", Encoding.UTF8.GetString(received.Body));
                break;
            case "paymob":
            {
                using JsonDocument body = JsonDocument.Parse(received.Body);
                JsonElement obj = body.RootElement.GetProperty("obj");
                string[] fields = ["amount_cents", "created_at", "currency", "error_occured", "has_parent_transaction", "id", "integration_id", "is_3d_secure", "is_auth", "is_capture", "is_refunded", "is_standalone_payment", "is_voided", "order.id", "owner", "pending", "source_data.pan", "source_data.sub_type", "source_data.type", "success"];
                string canonical = string.Concat(fields.Select(path => ReadPath(obj, path)));
                string expected = Convert.ToHexString(HMACSHA512.HashData(key, Encoding.UTF8.GetBytes(canonical))).ToLowerInvariant();
                Assert.Equal(expected, ParseQuery(received.RequestUri.Query)["hmac"]);
                break;
            }
            default:
                throw new InvalidOperationException($"No signature assertion is defined for '{gateway}'.");
        }
    }

    private static async Task<ReceivedWebhook> WaitForWebhookAsync(ConcurrentDictionary<string, ConcurrentQueue<ReceivedWebhook>> received, string gateway, TimeSpan timeout)
    {
        using CancellationTokenSource cancellation = new CancellationTokenSource(timeout);
        while (!cancellation.IsCancellationRequested)
        {
            if (received.TryGetValue(gateway, out ConcurrentQueue<ReceivedWebhook>? queue) && queue.TryDequeue(out ReceivedWebhook? item)) return item;
            await Task.Delay(10, cancellation.Token).ConfigureAwait(true);
        }
        throw new TimeoutException($"No local webhook was delivered for {gateway}.");
    }

    private static async Task<ImmutableArray<PluginActionHistoryEntry>> WaitForDeliveredHistoryAsync(SimulatorInstance Simulator, TimeSpan timeout)
    {
        using CancellationTokenSource cancellation = new CancellationTokenSource(timeout);
        long sequence = 0;
        while (true)
        {
            ImmutableArray<PluginActionHistoryEntry> history = Simulator.GetPluginActionHistory("action.webhook.enqueue");
            if (history.Any(entry => entry.Status is "Delivered" or "DuplicateDelivered")) return history;
            if (!history.IsDefaultOrEmpty) sequence = history[^1].Sequence;
            await Simulator.WaitForPluginActionHistoryChangeAsync("action.webhook.enqueue", sequence, cancellation.Token).ConfigureAwait(true);
        }
    }

    private static async Task<ImmutableArray<PluginActionHistoryEntry>> WaitForHistoryStatusAsync(SimulatorInstance Simulator, string status, TimeSpan timeout)
    {
        using CancellationTokenSource cancellation = new CancellationTokenSource(timeout);
        long sequence = 0;
        while (true)
        {
            ImmutableArray<PluginActionHistoryEntry> history = Simulator.GetPluginActionHistory("action.webhook.enqueue");
            if (history.Any(entry => entry.Status == status)) return history;
            if (!history.IsDefaultOrEmpty) sequence = history[^1].Sequence;
            await Simulator.WaitForPluginActionHistoryChangeAsync("action.webhook.enqueue", sequence, cancellation.Token).ConfigureAwait(true);
        }
    }

    private static (SimulationDefinition Definition, string Id) CreateDefinition(JsonElement profile)
    {
        using JsonDocument empty = JsonDocument.Parse("{}");
        JsonElement transport = profile.GetProperty("transport");
        SimulatorDefinition Simulator = new SimulatorDefinition(profile.GetProperty("id").GetString()!, profile.GetProperty("name").GetString()!,
            new PluginSelection(transport.GetProperty("plugin").GetString()!, transport.GetProperty("settings")),
            new PluginSelection(profile.GetProperty("protocol").GetProperty("plugin").GetString()!, empty.RootElement),
            new PluginSelection(profile.GetProperty("behavior").GetProperty("plugin").GetString()!, empty.RootElement));
        return (new SimulationDefinition("1.0", "payment-webhook-fixtures", ImmutableArray.Create(Simulator)), Simulator.Id);
    }

    private static Dictionary<string, string> ParseForm(byte[] body) => ParseQuery(Encoding.UTF8.GetString(body));
    private static Dictionary<string, string> ParseQuery(string query) => query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries)
        .Select(pair => pair.Split('=', 2)).ToDictionary(pair => Uri.UnescapeDataString(pair[0].Replace('+', ' ')), pair => Uri.UnescapeDataString((pair.Length == 2 ? pair[1] : string.Empty).Replace('+', ' ')), StringComparer.Ordinal);
    private static string ReadPath(JsonElement source, string path)
    {
        JsonElement current = source;
        foreach (string part in path.Split('.')) current = current.GetProperty(part);
        return current.ValueKind is JsonValueKind.True or JsonValueKind.False ? current.GetBoolean() ? "true" : "false" : current.ValueKind == JsonValueKind.String ? current.GetString()! : current.GetRawText();
    }
    private static uint Crc32(ReadOnlySpan<byte> data)
    {
        uint crc = uint.MaxValue;
        foreach (byte item in data)
        {
            crc ^= item;
            for (int bit = 0; bit < 8; bit++) crc = (crc & 1) == 0 ? crc >> 1 : 0xEDB88320 ^ (crc >> 1);
        }
        return ~crc;
    }
    private static string FindPackRoot()
    {
        DirectoryInfo? directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            string candidate = Path.Combine(directory.FullName, "examples", "Simulators", "PaymentGateways");
            if (Directory.Exists(Path.Combine(candidate, "profiles")) && Directory.Exists(Path.Combine(candidate, "tests"))) return candidate;
            directory = directory.Parent;
        }
        throw new DirectoryNotFoundException("Could not locate examples/Simulators/PaymentGateways.");
    }

    private sealed record ReceivedWebhook(byte[] Body, Dictionary<string, string> Headers, Uri RequestUri);
}
