# ADR-015 — Virtual-port provider isolation and POC policy

**Status:** Accepted for P08 implementation; OS support claims remain pending proof of concept.  
**Date:** 2026-12-09

## Context

P07 established a provider contract and serial adapter but its single `virtualPort.settings` object was serving common lease options (client endpoint, simulator endpoint and deletion policy). Providers also need distinct settings such as a trusted executable path. Workspace profiles already contain provider preference order, but that order was not reaching the transport's runtime selection.

P08 requires a user-provisioned endpoint provider, an owned Windows candidate and a socat PTY provider. It also requires the process wrapper to avoid shell execution and must not install drivers or delete resources not created by the provider. Current environment evidence cannot validate a Windows virtual driver or Unix PTY process.

## Decision

- Keep common `VirtualSerialPortOptions` in `transport.virtualPort.settings`.
- Add optional `transport.virtualPort.providerSettings`, an object keyed by provider extension ID. Configuration validates each candidate's provider-owned settings against that provider's local schema; transport passes only those settings to the provider factory.
- Normalize the current platform's workspace `preferredProviders` into the runtime provider selection, preserving authored workspace/device JSON. Explicit provider selection remains authoritative. Auto selection orders registered descriptors by workspace preference, then stable extension ID, and continues to the next provider when a candidate is unavailable or acquisition fails.
- Implement `virtualport.existing` as a non-owned lease that validates OS visibility and reserves endpoints inside the host process. Include only this non-process provider in default composition. SerialLoom and socat are explicit opt-in provider plugins.
- Use a fully qualified executable path, `ProcessStartInfo.ArgumentList`, bounded captured output and operation deadlines for external tools. Never invoke a shell, install tools, elevate privileges, or delete an endpoint unless its ownership can be verified.
- Keep `com0com` unimplemented. Its current public guidance describes an old driver with modern Windows signature/test-mode caveats and GPLv2 terms. Prefer the documented SerialLoom CLI candidate for Windows pending trusted-runner verification. Socat PTYs are opt-in and must be explicitly configured.
- Do not advertise `parallelSessions` in provider descriptors until the required ten-pair POC runs successfully. Byte transfer, platform availability, conflict behavior and cleanup claims remain limited to executed evidence.

## Alternatives considered

- Reuse `settings` for both shared lease options and provider-specific process configuration: rejected because each provider schema would need to accept unrelated common fields, and one provider's options could leak to another.
- Add public contract parameters for preferences or provider settings: rejected because `IExtensionResolver` and `VirtualSerialPortOptions` already carry the needed data without a public interface change.
- Register process-backed providers in default composition: rejected because they can create OS endpoints and launch an external executable. Users opt into each provider explicitly.
- Implement com0com as the Windows candidate: rejected pending modern driver-signature and GPL distribution review; the current evidence is weaker than the SerialLoom candidate.

## Consequences

- `device.schema.json` now admits the provider-specific settings map. Provider schema IDs are local URNs, and no schema or executable is resolved from the network.
- Existing user-owned endpoints are never deleted, and same-process duplicate leases fail with a typed diagnostic. Cross-process external endpoint conflicts are still ultimately enforced by the OS serial open operation.
- SerialLoom acquisition uses its documented CLI pair/delete operations and waits for COM enumeration. Cancellation is honored after the bounded pair command finishes, so a successful pair can be identified and rolled back safely.
- Socat creates links only in a random private temporary lease directory, runs with an argument list, and removes only links whose targets still match the captured allocation.
- The POC suite is opt-in through environment variables. A skipped test blocks its corresponding platform-support claim; no simulated endpoint is counted as OS evidence.

## Upstream evaluation

- [SerialLoom documentation](https://www.serialloom.com/docs/) documents a Windows CLI for pair creation/deletion and requires automation to be enabled. Its [current product page](https://www.serialloom.com/) describes Windows 10/11 support and MIT licensing. SimuKit does not install it or assume automation is configured.
- [socat PTY documentation](https://www.red-bean.com/doc/socat/socat.html) documents PTY links and unlink behavior. socat is an external GPL-2.0-only tool; it is not bundled.
- [com0com current guidance](https://com0com.com/faq/) reports driver-signing/test-mode constraints and a legacy 3.0.0.0 release; [license information](https://github.com/sthomas69/com0com) identifies GPLv2. It remains an unevaluated implementation alternative, not a supported provider.
