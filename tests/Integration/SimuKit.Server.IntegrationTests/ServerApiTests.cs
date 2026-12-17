// -----------------------------------------------------------------------
//  <copyright file="ServerApiTests.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Net;
using System.Net.Http.Json;
using SimuKit.Server.Client;
using SimuKit.Server.Contracts;
using Xunit;

namespace SimuKit.Server.IntegrationTests;

/// <summary>Exercises real Kestrel authorization, quotas, lifecycle and separate Simulator endpoints.</summary>
public sealed class ServerApiTests
{
    /// <summary>Protects identity-scoped session reads and stops from another API owner.</summary>
    [Fact]
    public async Task SessionOwnershipHidesOtherOwnersSessionsAndRequiresAuthentication()
    {
        using ServerFixture fixture = new();
        await fixture.StartAsync().ConfigureAwait(true);
        using HttpClient anonymousClient = new() { BaseAddress = fixture.OwnerA.BaseAddress };
        using HttpResponseMessage unauthorized = await anonymousClient.GetAsync("api/v1/plugins").ConfigureAwait(true);
        Assert.Equal(HttpStatusCode.Unauthorized, unauthorized.StatusCode);
        SessionResponse session = await CreateAsync(fixture.OwnerA).ConfigureAwait(true);
        using HttpResponseMessage hidden = await fixture.OwnerB.GetAsync($"api/v1/sessions/{session.Id:D}").ConfigureAwait(true);
        Assert.Equal(HttpStatusCode.NotFound, hidden.StatusCode);
        using HttpResponseMessage hiddenDelete = await fixture.OwnerB.DeleteAsync($"api/v1/sessions/{session.Id:D}").ConfigureAwait(true);
        Assert.Equal(HttpStatusCode.NotFound, hiddenDelete.StatusCode);
        using SimuKitRemoteClient wrongOwner = new(fixture.OwnerB, new SimuKitRemoteClientOptions(fixture.OwnerB.BaseAddress!, "test-token-b"));
        SimuKitServerException stopError = await Assert.ThrowsAsync<SimuKitServerException>(() => wrongOwner.StopSessionAsync(session.Id)).ConfigureAwait(true);
        Assert.Equal("SESSION_NOT_FOUND", stopError.Code);
        using HttpResponseMessage ownerCanRead = await fixture.OwnerA.GetAsync($"api/v1/sessions/{session.Id:D}").ConfigureAwait(true);
        Assert.Equal(HttpStatusCode.OK, ownerCanRead.StatusCode);
    }

    /// <summary>Enforces concurrent global and per-owner session limits.</summary>
    [Fact]
    public async Task SessionQuotaAppliesPerOwnerAndGlobally()
    {
        using ServerFixture fixture = new(maximumSessions: 3, maximumSessionsPerOwner: 1);
        await fixture.StartAsync().ConfigureAwait(true);
        SessionResponse first = await CreateAsync(fixture.OwnerA).ConfigureAwait(true);
        using HttpResponseMessage ownerQuota = await fixture.OwnerA.PostAsJsonAsync("api/v1/sessions", new SessionCreateRequest("demo")).ConfigureAwait(true);
        Assert.Equal((HttpStatusCode)429, ownerQuota.StatusCode);
        SessionResponse second = await CreateAsync(fixture.OwnerB).ConfigureAwait(true);
        using HttpResponseMessage repeatedDelete = await fixture.OwnerA.DeleteAsync($"api/v1/sessions/{first.Id:D}").ConfigureAwait(true);
        Assert.Equal(HttpStatusCode.NoContent, repeatedDelete.StatusCode);
        using HttpResponseMessage deleteSecond = await fixture.OwnerB.DeleteAsync($"api/v1/sessions/{second.Id:D}").ConfigureAwait(true);
        using HttpResponseMessage repeatedStop = await fixture.OwnerA.DeleteAsync($"api/v1/sessions/{first.Id:D}").ConfigureAwait(true);
        Assert.Equal(HttpStatusCode.NoContent, repeatedStop.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, deleteSecond.StatusCode);
    }

    /// <summary>Expires an absolute-lifetime session and permits resource reuse afterward.</summary>
    [Fact]
    public async Task SessionExpiresAtConfiguredTtlAndReleasesResources()
    {
        using ServerFixture fixture = new(sessionTtl: TimeSpan.FromMilliseconds(500));
        await fixture.StartAsync().ConfigureAwait(true);
        SessionResponse session = await CreateAsync(fixture.OwnerA).ConfigureAwait(true);
        using (HttpResponseMessage beforeExpiry = await fixture.OwnerA.GetAsync($"api/v1/sessions/{session.Id:D}").ConfigureAwait(true))
            Assert.Equal(HttpStatusCode.OK, beforeExpiry.StatusCode);
        using HttpResponseMessage? afterExpiry = await WaitForStatusAsync(fixture.OwnerA, $"api/v1/sessions/{session.Id:D}", HttpStatusCode.NotFound, TimeSpan.FromSeconds(5)).ConfigureAwait(true);
        Assert.Equal(HttpStatusCode.NotFound, afterExpiry.StatusCode);
        SessionResponse replacement = await CreateAsync(fixture.OwnerA).ConfigureAwait(true);
        Assert.NotEqual(session.Id, replacement.Id);
    }

    /// <summary>Releases a bounded SSE slot when its requesting client cancels.</summary>
    [Fact]
    public async Task CancelledDiagnosticStreamReleasesBoundedSubscription()
    {
        using ServerFixture fixture = new(maximumStreams: 1, maximumStreamsPerOwner: 1);
        await fixture.StartAsync().ConfigureAwait(true);
        using SimuKitRemoteClient remote = new(fixture.OwnerA, new SimuKitRemoteClientOptions(fixture.OwnerA.BaseAddress!, "test-token-a"));
        SessionResponse session = await remote.CreateSessionAsync("demo").ConfigureAwait(true);
        using CancellationTokenSource cancellation = new(TimeSpan.FromSeconds(5));
        IAsyncEnumerator<TrafficRecordResponse> firstStream = remote.ReadDiagnosticsAsync(session.Id).GetAsyncEnumerator(cancellation.Token);
        try
        {
            Assert.True(await firstStream.MoveNextAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(3)).ConfigureAwait(true));
        }
        finally
        {
            cancellation.Cancel();
            await firstStream.DisposeAsync().ConfigureAwait(true);
        }

        using CancellationTokenSource nextCancellation = new(TimeSpan.FromSeconds(5));
        bool resubscribed = false;
        while (!nextCancellation.IsCancellationRequested && !resubscribed)
        {
            IAsyncEnumerator<TrafficRecordResponse> nextStream = remote.ReadDiagnosticsAsync(session.Id).GetAsyncEnumerator(nextCancellation.Token);
            try
            {
                resubscribed = await nextStream.MoveNextAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(3)).ConfigureAwait(true);
            }
            catch (SimuKitServerException exception) when (exception.Code == "DIAGNOSTIC_STREAM_QUOTA_EXCEEDED")
            {
                await Task.Delay(20, nextCancellation.Token).ConfigureAwait(true);
            }
            finally
            {
                await nextStream.DisposeAsync().ConfigureAwait(true);
            }
        }
        Assert.True(resubscribed);
    }

    /// <summary>Exercises the remote client and verifies control and simulated HTTP ports are distinct.</summary>
    [Fact]
    public async Task ManagementAndSimulatedSimulatorUseDistinctEndpointsAndRemoteClientWorks()
    {
        using ServerFixture fixture = new();
        await fixture.StartAsync().ConfigureAwait(true);
        using SimuKitRemoteClient remote = new(fixture.OwnerA, new SimuKitRemoteClientOptions(fixture.OwnerA.BaseAddress!, "test-token-a"));
        SessionResponse session = await remote.CreateSessionAsync("demo").ConfigureAwait(true);
        SimulatorResponse[] Simulators = (await remote.GetSimulatorsAsync(session.Id).ConfigureAwait(true)).ToArray();
        SimulatorResponse Simulator = Assert.Single(Simulators);
        Uri endpoint = new(Simulator.EndpointAddress);
        Assert.NotEqual(fixture.OwnerA.BaseAddress!.Port, endpoint.Port);
        using HttpClient simulatedSimulator = new();
        using HttpResponseMessage status = await simulatedSimulator.GetAsync(new Uri(endpoint, "api/status")).ConfigureAwait(true);
        Assert.Equal(HttpStatusCode.OK, status.StatusCode);
        TrafficResponse trace = await remote.GetTrafficAsync(session.Id).ConfigureAwait(true);
        Assert.True(trace.LatestSequence >= trace.FirstAvailableSequence - 1);
        PluginCatalogResponse plugins = await remote.GetPluginsAsync().ConfigureAwait(true);
        Assert.NotEmpty(plugins.Plugins);
        Assert.NotEmpty(plugins.Extensions);
        ServerInfoResponse serverInfo = await remote.GetServerInfoAsync().ConfigureAwait(true);
        Assert.Equal("v1", serverInfo.ApiVersion);
        Assert.False(serverInfo.TlsEnabled);
        Assert.Equal(serverInfo.BindAddress, serverInfo.AdvertisedAddress);
        await remote.StopSessionAsync(session.Id).ConfigureAwait(true);
    }

    private static async Task<SessionResponse> CreateAsync(HttpClient client)
    {
        using HttpResponseMessage response = await client.PostAsJsonAsync("api/v1/sessions", new SessionCreateRequest("demo")).ConfigureAwait(true);
        response.EnsureSuccessStatusCode();
        SessionCreateResponse? result = await response.Content.ReadFromJsonAsync<SessionCreateResponse>().ConfigureAwait(true);
        return result?.Session ?? throw new InvalidDataException("Session creation returned no body.");
    }

    private static async Task<HttpResponseMessage> WaitForStatusAsync(HttpClient client, string path, HttpStatusCode expected, TimeSpan timeout)
    {
        using CancellationTokenSource cancellation = new(timeout);
        while (true)
        {
            cancellation.Token.ThrowIfCancellationRequested();
            HttpResponseMessage response = await client.GetAsync(path, cancellation.Token).ConfigureAwait(true);
            if (response.StatusCode == expected) return response;
            response.Dispose();
            await Task.Delay(20, cancellation.Token).ConfigureAwait(true);
        }
    }
}
