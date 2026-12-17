# Schema reference

JSON is the canonical configuration format. Schemas use JSON Schema Draft 2020-12 and are local repository files; loading does not fetch remote schemas. The configuration loader adds semantic checks that JSON Schema alone cannot express. Plugin settings are extension-owned opaque objects validated against locally registered schemas.

| Schema | Validates | Example |
|---|---|---|
| [`simulator.schema.json`](../schemas/simulator.schema.json) | Workspace version, simulator references, settings and plugin-load policy | [`simulator.json`](../profiles/simulator.json) |
| [`simulator-profile.schema.json`](../schemas/simulator-profile.schema.json) | Simulator selection, state, rules, events and responses | [Cash acceptor](../profiles/cash-acceptor.json), [payment terminal](../profiles/payment-terminal.json) |
| [`plugin.schema.json`](../schemas/plugin.schema.json) | Trusted plugin manifest data (validation does not execute the assembly) | [Sample plugin source](../samples/SimuKit.SamplePlugin/README.md) |
| [`scenario.schema.json`](../schemas/scenario.schema.json) | Multi-simulator scenario steps and assertions | [`cash-payment.json`](../profiles/scenarios/cash-payment.json) |
| [`recording.schema.json`](../schemas/recording.schema.json) | JSONL capture header/record envelope | [`replay-smoke.jsonl`](../profiles/recordings/replay-smoke.jsonl) |
| `transport-*.schema.json` | Built-in transport settings | See `schemas/` |
| `protocol-*.schema.json` | Built-in protocol settings | See `schemas/` |
| `framing-*.schema.json` | Built-in framing settings | See `schemas/` |
| `virtualport-*.schema.json` | Provider settings | See [provider guide](providers.md) |

All schema files are named `schemas/*.schema.json`; plugin settings schemas are embedded by the default Testing SDK composition and loaded locally by the CLI. There is no automatic schema discovery over the network.

## Validation commands

```powershell
dotnet run --project src/Apps/SimuKit.Cli -- validate profiles/simulator.json
dotnet run --project src/Apps/SimuKit.Cli -- validate profiles/payment-terminal.json
dotnet test tests/Unit/SimuKit.Configuration.Tests -c Release
```

Validation checks structure and semantic references before allocating simulator resources. See [configuration loading](configuration-loader.md) for workspace roots, file bounds, diagnostics and overlays. Keep samples and schemas in sync when a profile contract changes; add positive and invalid fixtures.
