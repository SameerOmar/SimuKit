# ADR-013: Generic behavior preflight and response egress

**Status:** Accepted for P05  
**Date:** 2026-12-09

## Context

The generic behavior plugin owns rule and event semantics, while the P04 Engine
must validate profiles before opening transports and serialize outbound work.
Existing contracts give behavior adapters snapshots and action plans but do not
expose the full device profile or an outbound codec pipeline.

## Decision

Add the optional `IDeviceProfileValidator` contract. The Engine passes the
cloned full profile to implementations during preflight, after factories are
created but before any transport is started. A validator returns typed
diagnostics and cannot allocate transport resources. Existing adapters remain
compatible because the interface is optional.

The generic adapter emits transport-independent envelopes using metadata keys
`simukit.applyFraming`, `simukit.send.delayMs`, and `simukit.response.*`. Engine
interprets framing and response endpoint routing generically; it does not branch
on behavior plugin IDs. Correlation is inherited from the incoming request
when absent. The adapter marks response payload bytes ready for transport and
the Engine's framing stage may frame them before enqueue.

## Consequences

- Configuration semantic errors stop startup before transport acquisition.
- Existing adapter contracts stay intact; the validation hook is additive.
- HTTP transports can map `simukit.response.*` metadata in a later phase.
- P05 does not invoke `IProtocolAdapter.Encode`; response payloads are encoded
  by behavior templates. A later transport phase can formalize richer HTTP
  responses.
- Framing implementations are serialized because ingress and egress can call
  the same adapter concurrently.

## Alternatives considered

- Adding full profile data to `DeviceContext` changes an existing public
  constructor and exposes configuration ownership to every behavior adapter.
- Making Engine reference Configuration or the generic plugin violates the
  modular microkernel dependency direction.
- Plugin-ID-specific Engine response branches violate extensible identifiers
  and put behavior semantics in core.
