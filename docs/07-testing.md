# 07 — Integration testing SDK

## Public developer API (proposed)
```csharp
await using var simulator = await SimuKitHost.CreateBuilder()
    .AddDefaultPlugins()
    .AddPlugin<SerialLoomPlugin>()
    .LoadSimulator("profiles/cash-acceptor.json")
    .LoadSimulator("profiles/payment-terminal.json")
    .ConfigureSimulator("payment-terminal", simulator => simulator.SetVariable("paymentApproved", true))
    .StartAsync(cancellationToken);
var cash = simulator.GetSimulator("cash-acceptor");
var terminal = simulator.GetSimulator("payment-terminal");
// Start application with cash.Endpoint.SerialPortName and terminal.Endpoint.BaseUrl.
await cash.WaitForRuleAsync("enable", timeout, cancellationToken);
await cash.TriggerEventAsync("InsertBanknote", new { denomination = 50 }, cancellationToken);
cash.VerifyRuleMatched("enable", Times.Once());
cash.VerifyVariable("totalAccepted", 50);
```
Example above presumes client has already enabled cash acceptor before triggering event; in actual tests await enable rule before event. Implement SDK as framework-neutral host builder plus simulator handle. Framework-specific helpers integrate fixture disposal and test output, not core assertions. AddDefaultPlugins is composition-root extension in distribution package, not in core. Explicit plugin registration optional with trusted dynamic discovery. Expose session ID, endpoints, snapshots, event commands, reset, fault controls and trace cursors. Typed endpoint helpers live in corresponding plugin/testing extensions; generic endpoint uses kind/address metadata. Start returns only ready session. Failed assertions include expected/actual, rule ID, state and sanitized trace tail. Times supports once, exactly, at least, never. Verify is snapshot assertion; WaitFor is async with timeout and atomic history/subscription. Sequence assertions specify direction, correlation/simulator and ordered subsequence vs exact sequence. Distinguish rule match, response scheduled and send completion. If history truncated, report inconclusive instead of false never. Test-specific override leaves source JSON unchanged.

## Example HTTP end-to-end test
```csharp
[Fact]
public async Task Payment_Uses_Real_Http_Endpoint()
{
    await using var sim = await SimuKitHost.CreateBuilder()
        .AddDefaultPlugins().LoadSimulator("profiles/payment-terminal.json").StartAsync();
    var terminal = sim.GetSimulator("payment-terminal");
    using var http = new HttpClient { BaseAddress = new Uri(terminal.Endpoint.Address) };
    using var response = await http.PostAsJsonAsync("/api/payments", new { amount = 100 });
    response.EnsureSuccessStatusCode();
    var body = await response.Content.ReadFromJsonAsync<JsonElement>();
    Assert.Equal("Approved", body.GetProperty("status").GetString());
    terminal.VerifyRuleMatched("process-payment", Times.Once());
    terminal.VerifyVariable("totalProcessed", 100);
}
```
Serial test: start profile with compatible provider, open client SerialPort on returned endpoint, send `02 01 03`, read `06` with bounded deadline; send enable command, read ACK, await rule, trigger InsertBanknote with denomination 50, read `02 10 32 03` even if split across reads, verify total. Dispose client before simulator. Use genuine serial provider or explicitly skip hardware-dependent test with reason.

## Test layers and CI
| Layer | Coverage |
|---|---|
| Unit | matchers, expressions, framing, checksum vectors, state plan, validator, scheduler |
| Contract | external plugin registration, settings, invalid input, lifecycle, buffer ownership, cancellation |
| In-memory integration | full pipeline, fake clock, events, faults, concurrent independent sessions |
| HTTP integration | real Kestrel, dynamic endpoints, aborted requests, headers/body, callbacks, overload |
| Serial integration | OS-visible ports, exact binary, fragmented packets, parallel leases, cleanup |
| Architecture | no engine-to-plugin or WPF dependencies, public contract API baseline |
| WPF | viewmodel unit tests, dispatcher and UI smoke tests on Windows, accessibility |
| Performance | bounded queues, sustained load, latency and memory, leak checks |
| Release | packed NuGet consumer and unchanged external plugin host, CLI/server smoke |

CI matrix: Windows builds full solution and WPF; Linux/macOS build headless filter; platform drivers on dedicated preconfigured runners. Run ordinary tests on every PR, privileged tests explicitly gated on trusted runners; no untrusted PR code on privileged self-hosted runners. Save test results (TRX/JUnit via supported reporter), coverage and sanitized trace artifacts. Report counts passed/failed/skipped. Never use sleeps as correctness synchronization; use readiness/wait APIs and bounded timeouts. Use fake clock only for simulator-controlled scheduling. Run repeated parallel isolation stress, port leak and rollback tests. Contract suite includes factory instance separation, manifest mismatch, plugin assembly contract identity, fragmented frames, invalid consumed counts, lifecycle cancellation and provider ownership. For protocol round trip test only supported canonical messages, not arbitrary malformed bytes.

## MVP end-to-end gates
G1 JSON-only serial profile works with installed validated provider; G2 HTTP JSON-only real endpoint; G3 both same session; G4 20 parallel HTTP sessions with no collisions; G5 isolated serial leases where supported; G6 deterministic timeout and state/event tests; G7 no leaks after cancellation/startup failure; G8 third-party plugin from separate compiled assembly without engine rebuild; G9 all required CI target results recorded; G10 package consumer can run without WPF. Missing driver validation blocks the relevant platform support claim.
