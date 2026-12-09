# SimuKit — engineering design package

**Virtual devices. Real integration tests.**

Status: proposed implementation baseline, 2026-12-09. This package is a design and implementation guide, not a compiled framework. C# signatures are normative design sketches; implementation may refine them through documented ADRs. JSON samples and schemas are executable-format design fixtures, not currently executable by SimuKit.

## Start with Codex
1. Create an empty Git repository and copy the contents of this package into its root.
2. Keep `AGENTS.md` at the repository root. Read the architecture documents and sample profiles before implementing.
3. Give Codex the instructions in `codex/START.md`, beginning with P00 only. Use the corresponding phase entry in `codex/PHASES.md` for subsequent work.
4. Review each diff, build and test locally; commit only when the phase's gate is satisfied. Use a Windows runner for WPF and Windows virtual COM tests; Linux/macOS runners for Unix PTYs.
5. Record decisions in `docs/adr/` and evidence in `docs/implementation-status.md`. Never represent skipped hardware tests as passed.

## Reading order
| File | Purpose |
|---|---|
| AGENTS.md | Repository-wide coding instructions and invariants |
| docs/01-product.md | Requirements, scope, personas and measurable targets |
| docs/02-architecture.md | HLD, boundaries, deployment and ADRs |
| docs/03-engine.md | LLD, runtime, concurrency, models and lifecycle |
| docs/04-plugin-sdk.md | Public extension contracts and loading |
| docs/05-configuration.md | JSON semantics, expressions and rule execution |
| docs/06-transports.md | Serial, virtual ports, HTTP and future transports |
| docs/07-testing.md | SDK, test examples, CI and verification |
| docs/08-studio.md | WPF/MVVM screens and implementation |
| docs/09-advanced.md | Scenarios, recording, CLI, server and observability |
| docs/10-security-release.md | Security, performance, packaging and governance |
| codex/PHASES.md | P00–P21 implementation prompts and gates |
| schemas/ | Baseline JSON Schemas for MVP workspace, device and plugin manifest |
| profiles/ | Serial and HTTP example devices and workspace |

## Decisions and open items
Confirmed: C#, WPF UI, headless cross-platform framework, modular microkernel, default JSON-driven Serial and HTTP plugins, optional virtual serial provider plugins, integration testing as a first-class capability, open-source project named SimuKit. Proposed defaults: .NET 10 LTS, MIT license, static/dynamic trusted plugins, loopback network endpoints, bounded queues, per-device serialized state, versioned JSON Schema. License, package/name clearance and real driver compatibility remain to be validated. SerialLoom is a candidate, not a certified dependency. No third-party driver is silently installed. No generated implementation has been compiled or hardware-tested.

