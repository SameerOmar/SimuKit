# ADR-016: HTTP transport correlation and callback policy

**Status:** Accepted for P09  
**Date:** 2026-12-09

## Context

P09 needs a real in-process HTTP endpoint, one correlated response per request,
HTTP/JSON metadata, bounded request handling and controlled outbound callbacks.
The existing transport and protocol contracts carry owned byte envelopes,
opaque metadata and correlation IDs. The Engine must remain unaware of HTTP
status codes, routes and callback targets.

The payment profile also initializes lastTransactionId as JSON null and later
assigns a generated string. The generic behavior's prior type check treated
that valid initial uninitialized value as an incompatible permanent type.

## Decision

- Implement separate transport.http and protocol.http extensions. The
  transport owns Kestrel, request completion sources and endpoint lifecycle;
  the protocol normalizes HTTP request metadata. No public abstraction or
  Engine HTTP branch was required.
- Bind only explicit loopback IP addresses. Port zero asks Kestrel to select
  the port and the published endpoint comes from the running server.
- Bound active connections, pending requests, ingress and callback queues,
  payload sizes, and request deadlines. Use one correlation ID and one
  asynchronous-continuation completion source per request. Cancellation,
  timeout and shutdown remove pending entries; late/duplicate responses are
  diagnosed and discarded.
- Keep callbacks in the generic behavior action plan and send them through
  the HTTP transport's separate bounded worker. The action names a symbolic
  target ID; only transport settings map IDs to fixed IP-literal HTTP(S)
  destinations. Redirects and proxy use are disabled. Private/loopback
  addresses require explicit opt-in. No callback body is logged.
- Permit a declared JSON null variable to receive its first concrete type.
  Once initialized, subsequent assignments still must retain that JSON type.
  Boolean true and false share one JSON type for assignment validation.

## Consequences

- Existing transport, protocol and behavior public contracts remain unchanged.
- HTTP uses no third-party package; the transport references the .NET
  Microsoft.AspNetCore.App shared framework, isolated to its plugin.
- The callback policy is intentionally narrower than DNS-based allowlisting:
  target hostnames are rejected because this slice does not pin/validate DNS
  results at connect time. TLS uses normal platform certificate validation;
  custom certificates and HTTPS listener configuration are not implemented.
- A configured profile defaultResponse determines unmatched status/body.
  If no behavior response is produced, the transport deadline returns 504.
- P09's real Kestrel integration tests cover the payment profile, parallel
  correlated requests, route/query/header metadata, body limits, cancellation,
  callback allow/deny, and endpoint cleanup.

## Alternatives considered

- Adding HTTP semantics to Engine or the public envelope contract would couple
  core contracts to one transport and was unnecessary.
- Accepting DNS callback hosts without connect-time address validation permits
  rebinding to private destinations; P09 therefore accepts IP literals only.
- Running callbacks in the device actor or response send loop could stall
  state processing or client responses. A bounded background worker isolates
  callback latency and shutdown cancellation.
