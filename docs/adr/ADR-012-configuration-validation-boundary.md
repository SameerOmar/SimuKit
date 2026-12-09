# ADR-012 — Configuration validation boundary

**Status:** Accepted for P03

## Context

P03 needs to validate versioned JSON workspace, device, and plugin-manifest documents before runtime startup. The loader must preserve profile data for later phases without making the portable contracts depend on JSON Schema tooling, WPF, or concrete plugins. Profile-controlled paths and plugin code also need separate trust boundaries.

The P02 host already requires canonical lowercase plugin identifiers. The existing profile and manifest schemas need to agree with that public host rule.

## Decision

- Implement configuration loading in `SimuKit.Configuration`, which references only `SimuKit.Abstractions` and the JSON Schema validator. Schemas are embedded and never downloaded.
- Keep loaded configuration as immutable snapshots (`JsonElement` clones and immutable contract models). The loader parses and validates data only; it does not allocate runtime resources or invoke plugin factories.
- Validate common document structure against versioned Draft 2020-12 schemas, then perform semantic checks for schema versions, state references, unique IDs, plugin availability/settings schemas when a resolver is provided, manifest versions, and contained file references.
- Require canonical lowercase plugin IDs in profile selectors and manifests to match P02. Device, state, event, rule, and fault IDs retain their existing schema policy.
- Merge object overlays recursively, replace arrays, and treat `null` as a value. Revalidate merged documents before returning them.
- Resolve relative workspace references from the workspace root, reject parent traversal, and reject symbolic-link/reparse-point traversal. Explicit trusted roots are the only way to reference files outside the workspace.
- Validate plugin settings only against schema documents explicitly supplied by trusted host code. Reject non-local schema references and do not fetch remote schemas.

## Alternatives considered

- Putting schema validation in Abstractions would add a third-party dependency to the canonical public contract assembly.
- Letting profiles identify downloadable schemas would make validation network-dependent and allow untrusted schema resolution.
- Loading plugin assemblies as part of manifest validation would execute code before the host's separate P02 trust checks.
- Allowing mixed-case plugin IDs would disagree with the plugin host and make lookup behavior ambiguous.

## Consequences

- Hosts that need plugin-aware validation must pass the frozen extension resolver and locally approved settings schema documents. Without a resolver, structural and built-in semantic validation still works, while plugin existence/settings checks are deferred.
- Configuration diagnostics identify file and JSON pointer without echoing configuration values.
- The schemas and loader reject unsupported schema versions rather than attempting implicit migration. Migration remains an explicit future operation.
- The JSON Schema dependency is isolated to the Configuration project and centrally versioned.
