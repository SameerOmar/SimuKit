# ADR-022: Bounded opt-in scripts and reference protocol subsets

## Status

Accepted for P16.

## Context

P16 calls for expression/script extensions and reference protocol implementations. The configuration-first architecture forbids treating profile content as trusted assemblies or exposing host capabilities through a script engine. Existing public protocol contracts accept complete transport frames and normalized JSON messages.

## Decision

- Add an opt-in `behavior.scripting` setting to the generic behavior plugin. Scripts can only be used by declared variable assignments and must have `enabled: true` in profile settings. The engine is created per evaluation, parses context from JSON, and exposes no CLR objects. Statement, time, memory, recursion, array, input, and output limits are applied.
- Use Jint 4.18.2 under its BSD-2-Clause license, centrally pinned. No public contract changes are required. `System`/process APIs and host I/O are not exposed to script contexts.
- Register Modbus RTU, ccTalk, and ESC/POS as reference `IProtocolAdapter` plugins. Support only the vectors and commands listed in `docs/reference-protocols.md`; do not add protocol branching to core.
- Add a separately authored sample plugin that depends on `SimuKit.Abstractions` only, plus a package validation script that packs the abstractions and compiles an isolated consumer using the produced NuGet package.

## Consequences and limitations

Jint's limits are resource controls for cooperative in-process scripts, not a security boundary. A host callback, engine defect, or runtime defect can exceed cooperative timeout assumptions; never run hostile scripts in-process. Scripts may use JavaScript language features and built-in objects; no deterministic `Date`/`Math.random` contract is promised. Engine-controlled timing/random expressions retain their existing `TimeProvider` and seeded behavior.

The protocol adapters do not provide transports, complete protocol stacks, serial timing, device-specific command coverage, or compatibility guarantees. ESC/POS support depends on the printer model. External plugin assemblies remain trusted executable code and require explicit host opt-in.
