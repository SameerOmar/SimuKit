#pragma warning disable CA2007 // Console quickstarts have no synchronization context.

using System.Net.Http.Json;
using SimuKit.Testing;
using SimuKit.Testing.Defaults;

string profilePath = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "profiles", "payment-terminal.json"));
await using SimuKitHost host = await SimuKitHost.CreateBuilder()
    .AddDefaultPlugins()
    .LoadSimulator(profilePath)
    .StartAsync().ConfigureAwait(false);

using HttpClient client = new HttpClient { BaseAddress = new Uri(host.GetSimulator("payment-terminal").Endpoint.Address) };
using HttpResponseMessage response = await client.PostAsJsonAsync("api/payments", new { amount = 12.50m }).ConfigureAwait(false);
response.EnsureSuccessStatusCode();
Console.WriteLine(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
