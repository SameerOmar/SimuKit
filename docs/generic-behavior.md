# Generic behavior plugin (P05)

Register `new GenericBehaviorPlugin()` at the composition root. It contributes
`behavior.generic` for `ISimulatorBehaviorAdapter` and depends only on
`SimuKit.Abstractions`. Profiles remain JSON data; the adapter does not load
assemblies or execute code from a profile.

The Engine requires the full validated profile through
`SimulationBuilder.WithSimulatorProfile` for implementations that opt into
`ISimulatorProfileValidator`. It calls semantic validation before starting any
transport. Rules are sorted by descending integer priority and declaration
order, then the first rule whose matcher and all conditions pass executes.
An unmatched request emits an informational diagnostic and uses
`defaultResponse` if configured.

P05 actions are `increment`, `setVariable`, `setState`, and `send`. Event
parameters support `integer`, `number`, `boolean`, and `string`, with optional
`allowedValues`; unknown/missing parameters, invalid types, and wrong required
states are rejected. Each rule/event computes an isolated working copy and
returns one `SimulatorActionPlan`; failures return no partial state updates.
Responses/templates evaluate after actions and transitions, and the Engine
commits the plan before enqueueing outbound envelopes.

Supported expression values include `state`, `simulator.id`, `variables.name`,
`request.body.dotted.path`, and `parameters.name`. Functions are `hex8(number)`,
`uuid()`, `utcNow()`, `sequence()`, and seeded `random()`. UTC uses the injected
`TimeProvider`; random state is per adapter/simulator. Templates are capped at
16 KiB and 64 interpolations. Literal `${` is escaped as `$${`.

Serial-style responses accept `hex`, `ascii`, `utf8`, or `base64`; `applyFraming`
defaults true. HTTP-shaped body responses serialize JSON and put status,
content type, and headers into `simukit.response.*` envelope metadata for a
future HTTP transport. The adapter does not implement a concrete HTTP server.
Response delay uses the Engine's existing outbox scheduler.

P05 limitations: arithmetic expressions, array-index JSONPath, regex and
wildcard matching, request header/field matching, callbacks, scheduled or
recursive events, and fault actions are not implemented. These profile
features must not be treated as active behavior. No concrete transport or
protocol plugin is included.

## P16 bounded script action

The optional `script` action assigns the JSON result of a JavaScript expression to a declared variable. The profile must opt in with `behavior.scripting.enabled: true`; scripts cannot load assemblies and receive only a JSON `simukitContext` containing simulator ID, state, variables, request, and action parameters. The serialized context, expression, and result have size caps. Statement count, cooperative elapsed time, script memory, recursion depth, and array size are bounded. The result must match the destination variable's declared JSON type.

Limits are enforcement controls for trusted profile content, not an in-process hostile-script sandbox. See [ADR-022](adr/ADR-022-bounded-profile-scripting-and-reference-protocols.md) and [the security guidance](10-security-release.md) before enabling scripts.
