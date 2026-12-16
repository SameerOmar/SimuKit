using System.Collections.Immutable;
using System.Text.Json;
using SimuKit.Abstractions.Plugins;

namespace SimuKit.Webhooks;

/// <summary>Registers generic committed-action delivery plus provider payload and signature extensions.</summary>
public sealed class WebhookPlugin : ISimulatorPlugin
{
    /// <inheritdoc />
    public PluginDescriptor Descriptor { get; } = new("simukit.plugins.webhooks", new Version(1, 0), new Version(1, 0));

    /// <inheritdoc />
    public void Register(IPluginRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);
        registry.Register<ICommittedActionExecutor>("action.webhook.enqueue", new ActionFactory(), Describe<ICommittedActionExecutor>("action.webhook.enqueue", "Queues a committed HTTP webhook"));

        RegisterFormatter(registry, "webhook.payload.stripe", "Stripe event payload", static () => new StripeFormatter());
        RegisterFormatter(registry, "webhook.payload.paypal", "PayPal event payload", static () => new PayPalFormatter());
        RegisterFormatter(registry, "webhook.payload.adyen", "Adyen notification payload", static () => new AdyenFormatter());
        RegisterFormatter(registry, "webhook.payload.square", "Square event payload", static () => new SquareFormatter());
        RegisterFormatter(registry, "webhook.payload.braintree", "Braintree signed XML notification", static () => new BraintreeFormatter());
        RegisterFormatter(registry, "webhook.payload.authorize-net", "Authorize.net event payload", static () => new AuthorizeNetFormatter());
        RegisterFormatter(registry, "webhook.payload.checkout-com", "Checkout.com event payload", static () => new CheckoutComFormatter());
        RegisterFormatter(registry, "webhook.payload.razorpay", "Razorpay event payload", static () => new RazorpayFormatter());
        RegisterFormatter(registry, "webhook.payload.mollie", "Mollie legacy form notification", static () => new MollieFormatter());
        RegisterFormatter(registry, "webhook.payload.paymob", "Paymob transaction notification", static () => new PaymobFormatter());

        RegisterSigner(registry, "webhook.signer.stripe", "Stripe timestamp HMAC-SHA256", static () => new StripeSigner());
        RegisterSigner(registry, "webhook.signer.paypal", "PayPal RSA-SHA256", static () => new PayPalSigner());
        RegisterSigner(registry, "webhook.signer.adyen", "Adyen HMAC-SHA256 notification signature", static () => new AdyenSigner());
        RegisterSigner(registry, "webhook.signer.square", "Square URL and body HMAC-SHA256", static () => new SquareSigner());
        RegisterSigner(registry, "webhook.signer.braintree", "Braintree signed XML form", static () => new BraintreeSigner());
        RegisterSigner(registry, "webhook.signer.authorize-net", "Authorize.net HMAC-SHA512", static () => new AuthorizeNetSigner());
        RegisterSigner(registry, "webhook.signer.checkout-com", "Checkout.com HMAC-SHA256", static () => new CheckoutComSigner());
        RegisterSigner(registry, "webhook.signer.razorpay", "Razorpay HMAC-SHA256", static () => new RazorpaySigner());
        RegisterSigner(registry, "webhook.signer.mollie", "Unsigned Mollie legacy callback", static () => new NoopSigner());
        RegisterSigner(registry, "webhook.signer.paymob", "Paymob ordered HMAC-SHA512", static () => new PaymobSigner());
    }

    private static void RegisterFormatter(IPluginRegistry registry, string id, string name, Func<IWebhookPayloadFormatter> create)
    {
        registry.Register<IWebhookPayloadFormatter>(id, new FormatterFactory(create), Describe<IWebhookPayloadFormatter>(id, name));
    }

    private static void RegisterSigner(IPluginRegistry registry, string id, string name, Func<IWebhookSignatureProvider> create)
    {
        registry.Register<IWebhookSignatureProvider>(id, new SignerFactory(create), Describe<IWebhookSignatureProvider>(id, name));
    }

    private static ExtensionDescriptor Describe<T>(string id, string name) where T : class => new(
        typeof(T), id, name, new Version(1, 0), null, ImmutableDictionary<string, string>.Empty, ["any"]);

    private sealed class ActionFactory : IExtensionFactory<ICommittedActionExecutor>
    {
        public ICommittedActionExecutor Create(ExtensionContext context, JsonElement settings)
        {
            if (settings.ValueKind != JsonValueKind.Object || settings.EnumerateObject().Any())
                throw new ArgumentException("action.webhook.enqueue has no extension-level settings.", nameof(settings));
            return new WebhookActionExecutor(context);
        }
    }

    private sealed class FormatterFactory(Func<IWebhookPayloadFormatter> create) : IExtensionFactory<IWebhookPayloadFormatter>
    {
        public IWebhookPayloadFormatter Create(ExtensionContext context, JsonElement settings) => create();
    }

    private sealed class SignerFactory(Func<IWebhookSignatureProvider> create) : IExtensionFactory<IWebhookSignatureProvider>
    {
        public IWebhookSignatureProvider Create(ExtensionContext context, JsonElement settings) => create();
    }
}
