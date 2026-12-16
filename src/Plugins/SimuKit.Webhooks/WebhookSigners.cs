using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;

namespace SimuKit.Webhooks;

internal abstract class SignatureProvider : IWebhookSignatureProvider
{
    protected static WebhookMessage WithHeader(WebhookMessage message, string name, string value) =>
        message with { Headers = message.Headers.SetItem(name, value) };
#pragma warning disable CA5350 // HMAC-SHA1 is required by the legacy Braintree webhook parser.
    protected static byte[] Hmac(string algorithm, byte[] key, ReadOnlySpan<byte> bytes) => algorithm switch
    {
        "SHA256" => HMACSHA256.HashData(key, bytes),
        "SHA512" => HMACSHA512.HashData(key, bytes),
        "SHA1" => HMACSHA1.HashData(key, bytes),
        _ => throw new ArgumentOutOfRangeException(nameof(algorithm))
    };
#pragma warning restore CA5350
    protected static byte[] SecretBytes(string secret) => Encoding.UTF8.GetBytes(secret);
    protected static string Hex(byte[] value) => Convert.ToHexString(value).ToLowerInvariant();
    protected static string Base64(byte[] value) => Convert.ToBase64String(value);
    public abstract WebhookMessage Sign(WebhookMessage message, WebhookSigningContext context);
}

internal sealed class StripeSigner : SignatureProvider
{
    public override WebhookMessage Sign(WebhookMessage message, WebhookSigningContext context)
    {
        long timestamp = context.Timestamp.ToUnixTimeSeconds();
        byte[] prefix = Encoding.UTF8.GetBytes(timestamp.ToString(System.Globalization.CultureInfo.InvariantCulture) + ".");
        byte[] signed = new byte[prefix.Length + message.Body.Length];
        prefix.CopyTo(signed, 0);
        message.Body.AsSpan().CopyTo(signed.AsSpan(prefix.Length));
        string signature = Hex(Hmac("SHA256", SecretBytes(context.Secret), signed));
        return WithHeader(message, "Stripe-Signature", $"t={timestamp},v1={signature}");
    }
}

internal sealed class PayPalSigner : SignatureProvider
{
    public override WebhookMessage Sign(WebhookMessage message, WebhookSigningContext context)
    {
        using RSA rsa = RSA.Create();
        if (string.IsNullOrWhiteSpace(context.PrivateKeyPem)) throw new InvalidOperationException("PayPal RSA-SHA256 requires the local synthetic private key.");
        rsa.ImportFromPem(context.PrivateKeyPem);
        string transmissionId = context.EventId;
        string transmissionTime = context.Timestamp.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", System.Globalization.CultureInfo.InvariantCulture);
        uint crc = Crc32(message.Body.AsSpan());
        string canonical = $"{transmissionId}|{transmissionTime}|{context.WebhookId ?? "SIMUKIT_WEBHOOK_ID"}|{crc}";
        string signature = Base64(rsa.SignData(Encoding.UTF8.GetBytes(canonical), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));
        ImmutableDictionary<string, string> headers = message.Headers
            .SetItem("PAYPAL-TRANSMISSION-ID", transmissionId)
            .SetItem("PAYPAL-TRANSMISSION-TIME", transmissionTime)
            .SetItem("PAYPAL-AUTH-ALGO", "SHA256withRSA")
            .SetItem("PAYPAL-TRANSMISSION-SIG", signature)
            .SetItem("X-SimuKit-Test-Public-Key", Base64(rsa.ExportSubjectPublicKeyInfo()));
        return message with { Headers = headers };
    }

    private static uint Crc32(ReadOnlySpan<byte> data)
    {
        uint crc = 0xFFFFFFFF;
        foreach (byte item in data)
        {
            crc ^= item;
            for (int bit = 0; bit < 8; bit++) crc = (crc & 1) == 0 ? crc >> 1 : 0xEDB88320 ^ (crc >> 1);
        }
        return ~crc;
    }
}

internal sealed class AdyenSigner : SignatureProvider
{
    public override WebhookMessage Sign(WebhookMessage message, WebhookSigningContext context)
    {
        JsonObject payload = JsonNode.Parse(message.Body.ToArray())?.AsObject() ?? throw new InvalidOperationException("Adyen webhook payload must be JSON.");
        JsonObject item = payload["notificationItems"]?[0]?["NotificationRequestItem"]?.AsObject() ?? throw new InvalidOperationException("Adyen NotificationRequestItem is missing.");
        JsonObject amount = item["amount"]?.AsObject() ?? new JsonObject();
        string[] values = new[] { "pspReference", "originalReference", "merchantAccountCode", "merchantReference" }
            .Select(name => item[name]?.GetValue<string>() ?? string.Empty)
            .Concat(new[] { amount["value"]?.ToString() ?? string.Empty, amount["currency"]?.GetValue<string>() ?? string.Empty,
                item["eventCode"]?.GetValue<string>() ?? string.Empty, item["success"]?.GetValue<string>() ?? string.Empty })
            .ToArray();
        string canonical = string.Join(':', values.Select(EscapeAdyen));
        byte[] key = Convert.FromHexString(context.Secret);
        item["additionalData"]!["hmacSignature"] = Base64(Hmac("SHA256", key, Encoding.UTF8.GetBytes(canonical)));
        return message with { Body = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(payload).ToImmutableArray() };
    }

    private static string EscapeAdyen(string value) => value.Replace("\\", "\\\\", StringComparison.Ordinal).Replace(":", "\\:", StringComparison.Ordinal);
}

internal sealed class SquareSigner : SignatureProvider
{
    public override WebhookMessage Sign(WebhookMessage message, WebhookSigningContext context)
    {
        byte[] destination = Encoding.UTF8.GetBytes(message.Destination.AbsoluteUri);
        byte[] input = new byte[destination.Length + message.Body.Length];
        destination.CopyTo(input, 0);
        message.Body.AsSpan().CopyTo(input.AsSpan(destination.Length));
        return WithHeader(message, "x-square-hmacsha256-signature", Base64(Hmac("SHA256", SecretBytes(context.Secret), input)));
    }
}

#pragma warning disable CA5350 // Braintree's documented legacy notification parser requires HMAC-SHA1.
internal sealed class BraintreeSigner : SignatureProvider
{
    public override WebhookMessage Sign(WebhookMessage message, WebhookSigningContext context)
    {
        string encoded = Encoding.UTF8.GetString(message.Body.AsSpan());
        string payload = Uri.UnescapeDataString(encoded[(encoded.IndexOf('=') + 1)..]);
        byte[] derivedKey = SHA1.HashData(SecretBytes(context.Secret));
        string signature = context.PublicKey + "|" + Hex(Hmac("SHA1", derivedKey, Encoding.UTF8.GetBytes(payload)));
        string form = "bt_signature=" + Uri.EscapeDataString(signature) + "&bt_payload=" + Uri.EscapeDataString(payload);
        return message with { Body = Encoding.UTF8.GetBytes(form).ToImmutableArray() };
    }
}
#pragma warning restore CA5350

internal sealed class AuthorizeNetSigner : SignatureProvider
{
    public override WebhookMessage Sign(WebhookMessage message, WebhookSigningContext context)
    {
        byte[] key = Convert.FromHexString(context.Secret);
        return WithHeader(message, "X-ANET-Signature", "sha512=" + Hex(Hmac("SHA512", key, message.Body.AsSpan())));
    }
}

internal sealed class CheckoutComSigner : SignatureProvider
{
    public override WebhookMessage Sign(WebhookMessage message, WebhookSigningContext context) =>
        WithHeader(message, "Cko-Signature", Hex(Hmac("SHA256", SecretBytes(context.Secret), message.Body.AsSpan())));
}

internal sealed class RazorpaySigner : SignatureProvider
{
    public override WebhookMessage Sign(WebhookMessage message, WebhookSigningContext context) => message with
    {
        Headers = message.Headers.SetItem("X-Razorpay-Signature", Hex(Hmac("SHA256", SecretBytes(context.Secret), message.Body.AsSpan())))
            .SetItem("x-razorpay-event-id", context.EventId)
    };
}

internal sealed class NoopSigner : SignatureProvider
{
    public override WebhookMessage Sign(WebhookMessage message, WebhookSigningContext context) => message;
}

internal sealed class PaymobSigner : SignatureProvider
{
    private static readonly string[] FieldOrder = ["amount_cents", "created_at", "currency", "error_occured", "has_parent_transaction", "id", "integration_id", "is_3d_secure", "is_auth", "is_capture", "is_refunded", "is_standalone_payment", "is_voided", "order.id", "owner", "pending", "source_data.pan", "source_data.sub_type", "source_data.type", "success"];

    public override WebhookMessage Sign(WebhookMessage message, WebhookSigningContext context)
    {
        JsonObject root = JsonNode.Parse(message.Body.ToArray())?.AsObject() ?? throw new InvalidOperationException("Paymob webhook body must be JSON.");
        JsonObject obj = root["obj"]?.AsObject() ?? throw new InvalidOperationException("Paymob transaction object is missing.");
        string canonical = string.Concat(FieldOrder.Select(path => ReadPath(obj, path)));
        string signature = Hex(Hmac("SHA512", SecretBytes(context.Secret), Encoding.UTF8.GetBytes(canonical)));
        UriBuilder target = new UriBuilder(message.Destination);
        string query = target.Query.TrimStart('?');
        target.Query = (query.Length == 0 ? string.Empty : query + "&") + "hmac=" + Uri.EscapeDataString(signature);
        return message with { Destination = target.Uri };
    }

    private static string ReadPath(JsonObject root, string path)
    {
        JsonNode? current = root;
        foreach (string part in path.Split('.')) current = current?[part];
        if (current is JsonValue value && value.TryGetValue<bool>(out bool boolean)) return boolean ? "true" : "false";
        return current?.ToString() ?? string.Empty;
    }
}
