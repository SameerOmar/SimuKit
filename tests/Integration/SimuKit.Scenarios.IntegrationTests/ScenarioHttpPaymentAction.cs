// -----------------------------------------------------------------------
//  <copyright file="ScenarioHttpPaymentAction.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Net.Http.Json;
using System.Text.Json;
using SimuKit.Scenarios;

namespace SimuKit.Scenarios.IntegrationTests;

internal sealed class ScenarioHttpPaymentAction : IScenarioAction
{
    public string Id => "test.http.payment";

    public IReadOnlyList<string> Validate(JsonElement settings)
    {
        return settings.TryGetProperty("amount", out JsonElement amount) && amount.TryGetInt32(out int value) && value > 0
            ? []
            : ["settings.amount must be a positive integer"];
    }

    public async ValueTask ExecuteAsync(ScenarioActionContext context, JsonElement settings, CancellationToken cancellationToken)
    {
        using HttpClient client = new HttpClient { BaseAddress = new Uri(context.Host.GetSimulator("payment-terminal").Endpoint.Address), Timeout = TimeSpan.FromSeconds(10) };
        using HttpResponseMessage response = await client.PostAsJsonAsync("api/payments", new { amount = settings.GetProperty("amount").GetInt32() }, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
    }
}
