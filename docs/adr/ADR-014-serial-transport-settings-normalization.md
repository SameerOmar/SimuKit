# ADR-014 — Serial transport settings and virtual-port ownership

**Status:** Accepted for P07  
**Date:** 2026-12-09

## Context

Device profiles place `transport.virtualPort` beside `transport.settings` so the host can validate the provider selection and its provider-owned settings independently. Extension factories receive only the selected extension's opaque `settings`, however. The serial adapter therefore could not consume the validated virtual-provider selection without changing the public contracts or moving provider-specific fields into serial settings in the authored profile.

## Decision

The configuration loader continues validating `transport.settings` against the serial schema and `transport.virtualPort` against the provider contract/schema independently. When creating the immutable common `DeviceDefinition`, it copies the sibling provider selection into a normalized `transport.settings.virtualPort` field. The original profile snapshot is unchanged. The serial adapter uses the existing `IVirtualSerialPortProvider`/`IVirtualSerialPortLease` contract and owns the provider instance, lease, and serial handle as one lifecycle. It closes/disposes the serial handle before releasing the lease and provider.

## Alternatives considered

- Change `DeviceDefinition` or `ITransportAdapterFactory` to expose sibling provider settings: rejected because it would break public contracts and spread provider concerns to all hosts.
- Require authored serial settings to duplicate the provider selection: rejected because it creates two sources of truth and prevents independent provider-schema validation.
- Add a concrete provider reference to serial: rejected because P07 requires contract-based resolution and P08 owns provider implementations.

## Consequences

- The loader performs an internal normalized representation step after validation. Host-authored JSON and its immutable source snapshot retain the documented sibling layout.
- Virtual serial startup fails explicitly when no compatible provider is registered; no in-memory or synthetic endpoint is substituted.
- The default composition package registers the serial transport but no virtual-port provider. Physical serial can be used immediately where an OS port exists; virtual serial requires a separately composed provider (P08).
- The serial extension settings schema describes authored serial fields. The loader-injected `virtualPort` field is runtime normalization and is intentionally absent from that authoring schema.
