# ADR-023: Server control-plane ownership and bounded streaming

**Status:** Accepted for P18

## Context

P18 adds remote session operations while preserving the modular microkernel. The management API must not accept arbitrary filesystem paths or executable plugin content, must isolate sessions by authenticated identity, and must keep control endpoints separate from simulated device traffic. The existing advanced architecture calls for loopback defaults, authentication, bounded quotas, an independently advertised address, and reconnectable streaming diagnostics.

## Decision

- Add an ASP.NET Core application as a composition root over the existing configuration loader, plugin defaults, and Testing SDK. Engine and plugin contracts remain unchanged.
- Configure a server-owned catalog of workspace IDs and trusted profile files. A request selects an ID only; it cannot provide a path, profile document, plugin manifest, or assembly.
- Use configured bearer API keys mapped to stable owner IDs. Each session belongs to one owner; cross-owner reads and stops return 404 to avoid disclosing session existence.
- Bind the management API to loopback by default. A non-loopback bind requires an explicit opt-in, TLS certificate, bearer credentials, and a distinct advertised management address.
- Expose a versioned JSON API and a SignalR JSON diagnostics hub. Stream subscriptions have global and per-owner bounds, use engine trace cursors, and signal gaps when bounded retention overwrites history. The BCL remote client speaks the SignalR JSON WebSocket protocol directly.
- Enforce session count, request/event/value/trace/stream bounds plus absolute and idle expiration. Session stop, expiration, disconnect, and host shutdown release owned resources.
- Return only device variable names/types, metadata-only traffic, and filtered endpoint metadata. Do not return variable values, trace payloads, URI credentials/query values, or metadata with sensitive key names.

## Consequences

- Deployments approve workspace files and identities outside the request path. The default sample catalog contains one HTTP-only demo workspace; serial devices require explicit trusted host setup.
- Control-plane reachability and simulated endpoint reachability are distinct. A client may receive a device endpoint that its network cannot reach; operators must configure transport bindings and port mapping accordingly.
- The first client library uses `HttpClient` and `ClientWebSocket`, avoiding a third-party SignalR client dependency. Its SignalR protocol implementation is bounded and covered by real Kestrel tests.
- Bearer keys are static host configuration rather than a user database or OAuth integration. Operators must use a secret store, rotate keys, and provide HTTPS for remote access.
- No existing public contract or schema changed; the server wire contracts are additive and BCL-only.

## Validation

P18 validation evidence and any environment skips are recorded in `docs/implementation-status.md`.
