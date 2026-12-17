# Engine runtime (P04)

`SimuKit.Engine` composes validated `SimulationDefinition` values with an `IExtensionResolver`. It has no dependency on WPF, Configuration, PluginHost, or concrete plugins. The application composition root validates profiles, registers plugins, then passes the definition and resolver to the engine.

```csharp
await using var session = await new SimulationBuilder(definition, extensionResolver)
    .WithSimulatorProfile("cash-acceptor", validatedSimulatorJson)
    .StartAsync(cancellationToken);

var simulator = session.GetSimulator("cash-acceptor");
Console.WriteLine(simulator.Endpoint.Address);
await simulator.TriggerEventAsync(new SimulatorEvent("InsertBanknote"), cancellationToken);
await simulator.ResetAsync(cancellationToken);
```

The optional full simulator-profile snapshot supplies initial behavior state and variables that are not part of the common `SimulatorDefinition` contract. It is cloned. Without it the initial state is `ready` and variables are empty. The engine does not interpret profile rules or event declarations; the generic behavior plugin phase owns those semantics.

## Startup and lifetime

The builder is single-use. It checks definition IDs before creating resources, creates isolated adapters for each enabled simulator, starts all transports, initializes all behaviors, starts actor/outbox workers, and starts receive loops before returning a ready session. A startup exception or cancellation unwinds created simulators in reverse order and returns no partially ready session. Transport and behavior adapters are disposed by the engine after their use; extension factories and the resolver remain caller-owned.

Each simulator has a bounded single-reader actor mailbox. Transport receive loops and public event/reset calls enqueue commands; behavior state changes run serially. A transition and cloned variable set are published as one immutable `SimulatorSnapshot` revision. The state commit is traced before outgoing work is added to the simulator outbox. External sends run on the outbox worker and never under an engine lock.

The optional framer receives bounded byte sequences from each transport connection. Incomplete frames remain buffered per connection; invalid/non-progressing results are diagnosed and advanced so the receive loop cannot spin forever. Without a framer, each transport envelope is treated as a complete frame. The protocol adapter decodes completed frames before actor enqueue.

The outbox is bounded and orders work by due timestamp then enqueue sequence. `ScheduleSendAsync` uses the injected `TimeProvider` and retains envelope correlation metadata. Reset increments a simulator generation; queued sends from earlier generations are discarded. A send already in progress cannot be withdrawn by reset.

An unexpected transport receive-loop close or exception moves the session to `Faulted`; callers can inspect retained diagnostics and dispose the session. Automatic retries, partial simulator restart and a configurable fault policy are not implemented.

`SimulationSession.Trace` and `Diagnostics` are snapshots over one bounded metadata-only history. Payload contents and configuration values are not retained. Enabled simulator count, mailbox/outbox sizes, frame size, aggregate per-simulator stream-buffer bytes, stream connection buffers, and history length are bounded by `SimulationEngineOptions`.

## Current limits

P04 establishes lifecycle, actor, transport/framing/protocol pipeline and scheduling foundations. It does not implement rule matching, typed variable validation, event/fault scheduling, behavior-plan semantic validation, HTTP hosting, callback policy, virtual serial leases, or history wait subscriptions. These belong to later phases. Adapter code is trusted in-process code and must honor cancellation; an adapter that blocks indefinitely can still delay deterministic shutdown.
