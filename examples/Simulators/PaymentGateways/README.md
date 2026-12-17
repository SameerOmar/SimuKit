# Payment gateway Simulators

This pack provides ten declarative, synthetic HTTP Simulators: Adyen, Authorize.net, Braintree, Checkout.com, Mollie, Paymob, PayPal, Razorpay, Square, and Stripe. They use only loopback HTTP and fictional identifiers and credentials. Nothing in the pack sends requests to a payment provider.

## Contents and use

- `simulator.json` is the canonical combined SimuKit workspace and lists all ten simulators.
- `profiles/` contains one simulator profile per simulator, using the repository's current `simulator-profile.schema.json`, plugin IDs, generic behavior syntax, and expression templates.
- `tests/` contains the supplied ordered HTTP request fixtures. `PaymentGatewayPackTests` executes these against real, ephemeral loopback SimuKit sessions.
- `profiles/*.json` also contain webhook payload/signature settings. State-transition actions enqueue asynchronous notifications through the registered `action.webhook.enqueue` plugin; delivery uses a bounded queue and bounded history.
- `catalog.json` records profile names and vendor API references. Its URLs are documentation links; runtime listeners bind ephemeral ports.

The archive's bundled profile/workspace schemas were reference schemas for an older contract, so they are not copied into this repository. The checked-in canonical schemas and configuration validator remain authoritative.

From the repository root, validate and start the workspace:

```powershell
dotnet run --project src/Apps/SimuKit.Cli -- validate examples/Simulators/PaymentGateways/simulator.json
dotnet run --project src/Apps/SimuKit.Cli -- run examples/Simulators/PaymentGateways/simulator.json
```

The listener reports the actual endpoint for each Simulator. Configure local clients with that endpoint and the route shown in the corresponding fixture. Do not substitute a vendor's production host. The profiles reuse `transport.http`, `protocol.http`, `behavior.generic`, and the registered `fault.delay` strategy; they add no gateway-specific engine or Studio logic. Fixture outcome events include `ApprovePayments`, `DeclinePayments`, `PendingPayments`, `ErrorPayments`, and `ResetFixture` where defined. Razorpay uses its explicit `AuthorizeFixture`, `DeclineFixture`, and `PendingFixture` events.

## Coverage and limitations

Fixtures cover bounded single-payment creation/authorization, capture, retrieval and full refunds where supplied, along with selected declines, pending outcomes, invalid states, and synthetic upstream errors. Exact paths and fixed fixture identifiers are intentional. These are not exhaustive API emulators, certified integrations, or guaranteed drop-in replacements for vendor SDKs.

The webhook plugin provides provider-shaped synthetic messages and delivery signatures for Stripe (timestamp HMAC-SHA256), PayPal (local RSA-SHA256), Adyen (HMAC-SHA256), Square (callback URL + body HMAC-SHA256), Braintree (signed XML in a form notification), Authorize.net (HMAC-SHA512), Checkout.com (HMAC-SHA256), Razorpay (HMAC-SHA256), Mollie (legacy unsigned form callback), and Paymob (ordered-field HMAC-SHA512). Delivery supports subscriptions, delays, retry on transient receiver responses/timeouts, bounded history, and duplicate/drop/malformed/invalid-signature test modes. Tests use only loopback Kestrel receivers and synthetic keys.

Signature checks are not equivalent to full provider certification. Stripe's event parsing and signature validation are verified with Stripe.net 47.4.0. The other formats are checked against local cryptographic implementations and the supplied reference behavior; official provider SDK verification has not been run. PayPal uses a simulator-generated public key header instead of the normal certificate URL/certificate retrieval flow, so it is not drop-in compatible with PayPal's official webhook verification API. Mollie callbacks are intentionally unsigned. Request-derived callback destinations accept only literal loopback IPs by default; private/container IPs require explicit `allowedAddresses`. Redirects and environment proxies are disabled. HTTPS uses the platform's normal trust validation; no certificate bypass or test CA installer is provided.

Other limitations remain: no real authentication or OAuth, payment-card processing, PCI behavior, 3DS browser flows, hosted checkout, provider idempotency, general multi-payment storage, or partial capture/refund ledger. Stripe/PayPal form bodies and Braintree GraphQL are route fixtures, not complete form/GraphQL parsers. Authorize.net models JSON fixtures rather than its XML interface. Mollie/Paymob include test-only checkout routes; the Mollie URL is illustrative and does not host a checkout page. Some asynchronous provider flows are simplified; Braintree settlement notification is emitted only after its explicit settlement event. No virtual-host routing or Studio webhook companion is currently supplied.

The combined workspace is available to the CLI. The current Studio does not expose a separate payment Simulator template library; users can open the included workspace/profile files through existing workspace flows.

## Verification

The repository CLI configuration validator accepts the combined workspace containing all ten profiles. HTTP integration tests run all ten supplied request sequences and deliver/verify each provider's notification against actual local SimuKit instances. Additional Stripe integration coverage exercises retry after HTTP 503, decline, pending, invalid capture state, delay, and each webhook fault mode. Stripe.net 47.4.0 accepts the synthetic event and verifies its signature. Tests use ephemeral loopback ports and make no external payment requests. Other vendor SDK compatibility is not claimed.
