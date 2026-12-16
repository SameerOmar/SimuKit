using System.Collections.Immutable;
using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace SimuKit.Webhooks;

internal abstract class PayloadFormatter : IWebhookPayloadFormatter
{
    protected static string Event(WebhookFormatContext context) => String(context.ActionSettings, "event");
    protected static string State(WebhookFormatContext context) => String(context.ActionSettings, "state", context.Action.CommittedSnapshot.State);
    protected static string EventId(WebhookFormatContext context) => context.EventId;
    protected static string IsoDate(WebhookFormatContext context) => context.Action.CommittedAt.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);
    protected static long UnixTime(WebhookFormatContext context) => context.Action.CommittedAt.ToUnixTimeSeconds();
    protected static JsonObject Fixture(WebhookFormatContext context) => context.Configuration.TryGetProperty("fixture", out JsonElement fixture)
        ? JsonNode.Parse(fixture.GetRawText())?.AsObject() ?? new JsonObject()
        : new JsonObject();
    protected static string String(JsonElement json, string name, string? fallback = null) =>
        json.ValueKind == JsonValueKind.Object && json.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()!
            : fallback ?? throw new ArgumentException($"Webhook setting '{name}' is required.");
    protected static JsonNode? FixtureValue(WebhookFormatContext context, string name, JsonNode? fallback = null)
    {
        JsonObject fixture = Fixture(context);
        return fixture.TryGetPropertyValue(name, out JsonNode? value) ? value?.DeepClone() : fallback;
    }
    protected static WebhookMessage JsonMessage(JsonObject payload, WebhookFormatContext context, string? destination = null)
    {
        Uri target = new(destination ?? String(context.Configuration, "callbackUrl"), UriKind.Absolute);
        return new WebhookMessage(target, "application/json", JsonSerializer.SerializeToUtf8Bytes(payload).ToImmutableArray(), ImmutableDictionary<string, string>.Empty);
    }
    protected static JsonObject PaymentObject(WebhookFormatContext context, string id, string objectType, string status)
    {
        return new JsonObject
        {
            ["id"] = id,
            ["object"] = objectType,
            ["status"] = status,
            ["amount"] = FixtureValue(context, "amount", JsonValue.Create(1000)),
            ["currency"] = FixtureValue(context, "currency", JsonValue.Create("USD"))
        };
    }
    public abstract WebhookMessage Format(WebhookFormatContext context);
}

internal sealed class StripeFormatter : PayloadFormatter
{
    public override WebhookMessage Format(WebhookFormatContext context)
    {
        string state = State(context);
        JsonObject obj = PaymentObject(context, state == "refunded" ? "re_simukit_001" : "pi_simukit_001", state == "refunded" ? "refund" : "payment_intent",
            state switch { "created" => "requires_confirmation", "authorized" => "requires_capture", "failed" => "requires_payment_method", "pending" => "requires_action", "captured" => "succeeded", "refunded" => "succeeded", "canceled" => "canceled", _ => state });
        JsonObject payload = new()
        {
            ["id"] = EventId(context), ["object"] = "event", ["api_version"] = "2024-06-20", ["created"] = UnixTime(context),
            ["livemode"] = false, ["pending_webhooks"] = 1, ["request"] = new JsonObject { ["id"] = "req_simukit001", ["idempotency_key"] = null },
            ["type"] = Event(context), ["data"] = new JsonObject { ["object"] = obj }
        };
        return JsonMessage(payload, context);
    }
}

internal sealed class PayPalFormatter : PayloadFormatter
{
    public override WebhookMessage Format(WebhookFormatContext context)
    {
        string state = State(context);
        string id = state switch { "authorized" or "canceled" => "SIMAUTH001", "refunded" => "SIMREF001", _ => "SIMCAP001" };
        string status = state switch { "authorized" => "CREATED", "canceled" => "VOIDED", _ => "COMPLETED" };
        string resourceType = state is "authorized" or "canceled" ? "authorization" : state == "refunded" ? "refund" : "capture";
        JsonObject resource = new() { ["id"] = id, ["status"] = status, ["amount"] = new JsonObject { ["value"] = FixtureValue(context, "amount", JsonValue.Create("10.00")), ["currency_code"] = FixtureValue(context, "currency", JsonValue.Create("USD")) } };
        JsonObject payload = new() { ["id"] = EventId(context), ["event_type"] = Event(context), ["create_time"] = IsoDate(context), ["resource_type"] = resourceType, ["resource"] = resource };
        return JsonMessage(payload, context);
    }
}

internal sealed class AdyenFormatter : PayloadFormatter
{
    public override WebhookMessage Format(WebhookFormatContext context)
    {
        string state = State(context);
        JsonObject item = new()
        {
            ["pspReference"] = "SIMUKITPSP001", ["originalReference"] = state is "captured" or "refunded" or "canceled" ? "SIMUKITPSP001" : string.Empty,
            ["merchantAccountCode"] = "SimuKitTest", ["merchantReference"] = "ORDER001",
            ["amount"] = new JsonObject { ["value"] = FixtureValue(context, "amount", JsonValue.Create(1000)), ["currency"] = FixtureValue(context, "currency", JsonValue.Create("EUR")) },
            ["eventCode"] = Event(context), ["success"] = state == "failed" ? "false" : "true", ["eventDate"] = IsoDate(context), ["additionalData"] = new JsonObject()
        };
        return JsonMessage(new JsonObject { ["live"] = "false", ["notificationItems"] = new JsonArray(new JsonObject { ["NotificationRequestItem"] = item }) }, context);
    }
}

internal sealed class SquareFormatter : PayloadFormatter
{
    public override WebhookMessage Format(WebhookFormatContext context)
    {
        string state = State(context);
        bool refund = state == "refunded";
        JsonObject obj = refund
            ? new JsonObject { ["id"] = "sim_refund_001", ["payment_id"] = "sim_payment_001", ["status"] = "COMPLETED", ["amount_money"] = new JsonObject { ["amount"] = FixtureValue(context, "amount", JsonValue.Create(1000)), ["currency"] = FixtureValue(context, "currency", JsonValue.Create("USD")) } }
            : new JsonObject { ["id"] = "sim_payment_001", ["status"] = state switch { "authorized" => "APPROVED", "pending" => "PENDING", "canceled" => "CANCELED", _ => "COMPLETED" }, ["amount_money"] = new JsonObject { ["amount"] = FixtureValue(context, "amount", JsonValue.Create(1000)), ["currency"] = FixtureValue(context, "currency", JsonValue.Create("USD")) } };
        string kind = refund ? "refund" : "payment";
        JsonObject payload = new() { ["merchant_id"] = "SIM_MERCHANT", ["type"] = Event(context), ["event_id"] = EventId(context), ["created_at"] = IsoDate(context), ["data"] = new JsonObject { ["type"] = kind, ["id"] = obj["id"]?.DeepClone(), ["object"] = new JsonObject { [kind] = obj } } };
        return JsonMessage(payload, context);
    }
}

internal sealed class BraintreeFormatter : PayloadFormatter
{
    public override WebhookMessage Format(WebhookFormatContext context)
    {
        string status = State(context) == "captured" ? "settled" : "settlement_declined";
        string amount = Fixture(context)["amount"]?.ToString() ?? "10.00";
        string currency = WebUtility.HtmlEncode(Fixture(context)["currency"]?.ToString() ?? "USD");
        string xml = $"<notification><timestamp type=\"datetime\">{WebUtility.HtmlEncode(IsoDate(context))}</timestamp><kind>{WebUtility.HtmlEncode(Event(context))}</kind><subject><transaction><id>sim_transaction_001</id><status>{status}</status><amount>{WebUtility.HtmlEncode(amount)}</amount><currency-iso-code>{currency}</currency-iso-code></transaction></subject></notification>";
        string encodedXml = Convert.ToBase64String(Encoding.UTF8.GetBytes(xml)) + "\n";
        string body = "bt_payload=" + Uri.EscapeDataString(encodedXml);
        return new WebhookMessage(new Uri(String(context.Configuration, "callbackUrl")), "application/x-www-form-urlencoded", Encoding.UTF8.GetBytes(body).ToImmutableArray(), ImmutableDictionary<string, string>.Empty);
    }
}

internal sealed class AuthorizeNetFormatter : PayloadFormatter
{
    public override WebhookMessage Format(WebhookFormatContext context)
    {
        JsonObject payload = new()
        {
            ["notificationId"] = EventId(context), ["eventType"] = Event(context), ["eventDate"] = IsoDate(context), ["webhookId"] = "simukit-webhook",
            ["payload"] = new JsonObject { ["entityName"] = "transaction", ["id"] = "900000001", ["responseCode"] = 1, ["authAmount"] = FixtureValue(context, "amount", JsonValue.Create(1000)) }
        };
        return JsonMessage(payload, context);
    }
}

internal sealed class CheckoutComFormatter : PayloadFormatter
{
    public override WebhookMessage Format(WebhookFormatContext context)
    {
        JsonObject data = new() { ["id"] = "pay_simukit001", ["amount"] = FixtureValue(context, "amount", JsonValue.Create(1000)), ["currency"] = FixtureValue(context, "currency", JsonValue.Create("USD")), ["approved"] = State(context) != "failed" };
        return JsonMessage(new JsonObject { ["id"] = EventId(context), ["type"] = Event(context), ["created_on"] = IsoDate(context), ["data"] = data }, context);
    }
}

internal sealed class RazorpayFormatter : PayloadFormatter
{
    public override WebhookMessage Format(WebhookFormatContext context)
    {
        string state = State(context);
        bool refund = state == "refunded";
        string kind = refund ? "refund" : "payment";
        JsonObject entity = refund
            ? new JsonObject { ["id"] = "rfnd_simukit001", ["entity"] = "refund", ["payment_id"] = "pay_simukit001", ["amount"] = FixtureValue(context, "amount", JsonValue.Create(1000)), ["currency"] = FixtureValue(context, "currency", JsonValue.Create("INR")), ["status"] = "processed" }
            : new JsonObject { ["id"] = "pay_simukit001", ["entity"] = "payment", ["order_id"] = "order_simukit001", ["amount"] = FixtureValue(context, "amount", JsonValue.Create(1000)), ["currency"] = FixtureValue(context, "currency", JsonValue.Create("INR")), ["status"] = state, ["captured"] = state == "captured" };
        JsonObject payload = new() { ["entity"] = "event", ["account_id"] = "acc_simukit", ["event"] = Event(context), ["contains"] = new JsonArray(kind), ["payload"] = new JsonObject { [kind] = new JsonObject { ["entity"] = entity } }, ["created_at"] = UnixTime(context) };
        return JsonMessage(payload, context);
    }
}

internal sealed class MollieFormatter : PayloadFormatter
{
    public override WebhookMessage Format(WebhookFormatContext context)
    {
        string body = "id=" + Uri.EscapeDataString(String(context.Configuration, "fixturePaymentId", "tr_simukit001"));
        return new WebhookMessage(new Uri(String(context.Configuration, "callbackUrl")), "application/x-www-form-urlencoded", Encoding.UTF8.GetBytes(body).ToImmutableArray(), ImmutableDictionary<string, string>.Empty);
    }
}

internal sealed class PaymobFormatter : PayloadFormatter
{
    public override WebhookMessage Format(WebhookFormatContext context)
    {
        string state = State(context);
        JsonObject obj = new()
        {
            ["amount_cents"] = FixtureValue(context, "amount", JsonValue.Create(1000)), ["created_at"] = IsoDate(context), ["currency"] = FixtureValue(context, "currency", JsonValue.Create("EGP")),
            ["error_occured"] = state == "failed", ["has_parent_transaction"] = state == "refunded", ["id"] = state == "refunded" ? 900003 : 900002,
            ["integration_id"] = 123, ["is_3d_secure"] = false, ["is_auth"] = false, ["is_capture"] = false, ["is_refunded"] = state == "refunded",
            ["is_standalone_payment"] = state != "refunded", ["is_voided"] = false, ["order"] = new JsonObject { ["id"] = 900001 }, ["owner"] = 123,
            ["pending"] = state == "pending", ["source_data"] = new JsonObject { ["pan"] = "4242", ["sub_type"] = "Visa", ["type"] = "card" }, ["success"] = state is "captured" or "refunded"
        };
        return JsonMessage(new JsonObject { ["type"] = "TRANSACTION", ["obj"] = obj }, context);
    }
}
