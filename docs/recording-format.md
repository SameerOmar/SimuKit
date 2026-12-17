# Recording format and replay

SimuKit recording is an opt-in feature. `TcpRecordingProxy` forwards a configured TCP connection; it is independent from Engine, WPF, and concrete plugins. Its listener must be loopback. Connecting to a non-loopback upstream requires `AllowRemoteUpstream: true`.

Each UTF-8 JSONL file contains a version `1.0` header, ordered record lines, and a footer. `DeltaTicks` is elapsed monotonic time since the preceding record for that connection. `Direction` describes client-to-upstream or upstream-to-client stream observations. TCP read chunk boundaries are preserved as observations, not asserted to be simulator messages. The footer SHA-256 covers each serialized record line with its terminating LF. This detects accidental corruption but is not an authenticity signature.

New headers use `SimulatorId`. The reader accepts the former `DeviceId` field and normalizes it to `SimulatorId`; conflicting aliases are rejected. Record lines and footer checksum semantics are unchanged.

Payloads are omitted by default (`PayloadMode: sanitized`, `Redacted: true`). Replay requires raw capture opt-in. The importer bounds file size, JSON depth, record fields and payload length; rejects duplicate keys, invalid ordering, malformed base64, inconsistent redaction, unsupported versions and checksum/count mismatches. Imported documents are immutable. Exact replay requires the next captured request; request-matched replay requires one unique unused request. Missing/ambiguous matches are diagnostics, never guessed behavior.

The writer enforces record, aggregate payload, and per-record limits. A segment ends when its writer is closed. Applications should rotate at segment boundaries. There is no automatic payment-data detector; raw mode can capture sensitive bytes and must only be used in controlled test environments. Deletion, encryption at rest, and transport authorization remain the host application's responsibility.
