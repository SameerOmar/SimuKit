# SimuKit — engineering design package

**Virtual systems. Real integration tests.**

Status: implementation guide and phase history. P00–P20 are historical implementation phases; P19.23 transitions the canonical Studio desktop to the Avalonia UI toolkit. The production project, assembly and application namespaces are `SimuKit.Studio`; the former WPF executable is retained as `SimuKit.Studio.Wpf.Reference` while migration acceptance continues. Current phase state and evidence are recorded in `docs/implementation-status.md`. Architecture prose and signature sketches remain design context; implemented source contracts, schemas, tests, and ADRs are authoritative where they differ. P21 release artifacts remain prerelease and unpublished until their review gates are met.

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
| docs/08-studio.md | Studio desktop screens and implementation |
| docs/09-advanced.md | Scenarios, recording, CLI, server and observability |
| docs/10-security-release.md | Security, performance, packaging and governance |
| codex/PHASES.md | P00–P21 implementation prompts and gates |
| schemas/ | Baseline JSON Schemas for MVP workspace, simulator profile, and plugin manifest |
| profiles/ | Serial and HTTP simulator profiles and workspace |

## Decisions and open items
Confirmed: C#, .NET 10, cross-platform Studio desktop UI, headless framework, modular microkernel, JSON profiles, plugin contracts, bounded runtime behavior and tested serial provider integrations. The root `LICENSE` is Apache-2.0; it supersedes the early proposed MIT default in this original design note. Package/repository name and trademark clearance, third-party license review, release signing and broader OS/provider evidence remain release gates. No third-party driver is installed by SimuKit.

