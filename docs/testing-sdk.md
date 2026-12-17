# Testing SDK

The framework-neutral SDK is distributed as `SimuKit.Testing`. `SimuKit.Testing.Defaults` is an optional composition package for the built-in trusted plugins, and `SimuKit.Testing.Xunit` supplies an xUnit async fixture base. The base testing package has no WPF or concrete plugin dependency.

```csharp
await using var simulator = await SimuKitHost.CreateBuilder()
    .AddDefaultPlugins()
    .LoadSimulator("profiles/payment-terminal.json")
    .ConfigureSimulator("payment-terminal", simulator => simulator.SetVariable("paymentApproved", true))
    .StartAsync();

var terminal = simulator.GetSimulator("payment-terminal");
using var client = new HttpClient { BaseAddress = new Uri(terminal.Endpoint.Address) };
using var response = await client.PostAsJsonAsync("/api/payments", new { amount = 100 });
response.EnsureSuccessStatusCode();
await terminal.WaitForRuleAsync("process-payment", TimeSpan.FromSeconds(3));
terminal.VerifyVariable("totalProcessed", 100);
```

`LoadSimulator` and `LoadWorkspace` use the same configuration loader and local settings schemas as production composition. Overrides are applied to a cloned document and are validated before startup; the source profile remains unchanged. `GetTraceSnapshot` exposes bounded cursor metadata, while `GetReport` summarizes retained event counts and diagnostic codes without payload contents. Wait methods use trace change signals rather than polling. If history is truncated, negative assertions throw `HistoryTruncatedException`.

Serial tests should register the provider plugin explicitly and use the returned endpoint. OS-dependent tests must be gated and skipped with a specific reason when their driver is unavailable. The SDK does not install drivers or silently replace configured transports.
