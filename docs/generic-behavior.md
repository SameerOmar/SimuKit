# Generic behavior plugin (P05)

Register `new GenericBehaviorPlugin()` at the composition root. It contributes
`behavior.generic` for `IDeviceBehaviorAdapter` and depends only on
`SimuKit.Abstractions`. Profiles remain JSON data; the adapter does not load
assemblies or execute code from a profile.

The Engine requires the full validated profile through
`SimulationBuilder.WithDeviceProfile` for implementations that opt into
`IDeviceProfileValidator`. It calls semantic validation before starting any
transport. Rules are sorted by descending integer priority and declaration
order, then the first rule whose matcher and all conditions pass executes.
An unmatched request emits an informational diagnostic and uses
`defaultResponse` if configured.

P05 actions are `increment`, `setVariable`, `setState`, and `send`. Event
parameters support `integer`, `number`, `boolean`, and `string`, with optional
`allowedValues`; unknown/missing parameters, invalid types, and wrong required
states are rejected. Each rule/event computes an isolated working copy and
returns one `DeviceActionPlan`; failures return no partial state updates.
Responses/templates evaluate after actions and transitions, and the Engine
commits the plan before enqueueing outbound envelopes.

Supported expression values include `state`, `device.id`, `variables.name`,
`request.body.dotted.path`, and `parameters.name`. Functions are `hex8(number)`,
`uuid()`, `utcNow()`, `sequence()`, and seeded `random()`. UTC uses the injected
`TimeProvider`; random state is per adapter/device. Templates are capped at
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
