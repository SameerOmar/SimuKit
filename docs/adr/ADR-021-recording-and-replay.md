# ADR-021: Bounded recording and replay boundary

## Status

Accepted for P15.

## Decision

Recording and replay live in the framework independent `SimuKit.Recording` feature and depend only on `SimuKit.Abstractions`. The TCP proxy requires explicit endpoints, binds only to loopback, and requires an explicit option before connecting to a remote upstream. It forwards with bounded read buffers and records observations after forwarding.

Captures use versioned JSON Lines with a SHA-256 digest over ordered record lines. Payload capture is disabled by default; raw bytes require an explicit `RecordingOptions(includePayload: true)`. The reader treats capture data as untrusted and applies size, depth, shape, sequence, payload, and checksum validation before returning an immutable document. Replay offers exact ordered matching and unique request matching; missing or ambiguous matches raise stable diagnostics.

## Consequences

- The checksum detects accidental corruption but does not authenticate the source or protect against a maliciously recomputed digest.
- TCP capture records read chunks. P15 does not add a protocol framer, so it cannot infer packet/message boundaries.
- Request and response chunks are grouped by direction until the opposite direction is observed. Replay timing is measured to the first response chunk, and response bytes are returned as one byte sequence.
- A capture is one bounded segment. Callers must rotate by closing a writer and starting another; automatic segment rotation and secret-pattern scanning are not implemented.
- The proxy is a standalone feature and is not wired into Engine or default plugin composition.
