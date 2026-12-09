// -----------------------------------------------------------------------
//  <copyright file="ServerFixture.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;
using SimuKit.Server;

namespace SimuKit.Server.IntegrationTests;

internal sealed class ServerFixture : IDisposable
{
    private readonly WebApplication _application;

    public ServerFixture(int maximumSessions = 8, int maximumSessionsPerOwner = 4, TimeSpan? sessionTtl = null, int maximumStreams = 4, int maximumStreamsPerOwner = 1)
    {
        string repositoryRoot = FindRepositoryRoot();
        string profileRoot = Path.Combine(repositoryRoot, "profiles");
        SimuKitServerOptions options = new(profileRoot,
            new Dictionary<string, string>(StringComparer.Ordinal) { ["demo"] = Path.Combine(profileRoot, "server-demo.json") },
            [new ServerApiKey("owner-a", "test-token-a"), new ServerApiKey("owner-b", "test-token-b")],
            port: 0,
            maximumSessions: maximumSessions,
            maximumSessionsPerOwner: maximumSessionsPerOwner,
            sessionTtl: sessionTtl ?? TimeSpan.FromMinutes(2),
            cleanupInterval: TimeSpan.FromMilliseconds(50),
            maximumDiagnosticStreams: maximumStreams,
            maximumDiagnosticStreamsPerOwner: maximumStreamsPerOwner);
        _application = SimuKitServerApplication.Build([], options);
    }

    public HttpClient OwnerA { get; private set; } = null!;
    public HttpClient OwnerB { get; private set; } = null!;

    public async Task StartAsync()
    {
        await _application.StartAsync().ConfigureAwait(false);
        Uri address = new(_application.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single());
        OwnerA = CreateClient(address, "test-token-a");
        OwnerB = CreateClient(address, "test-token-b");
    }

    public void Dispose()
    {
        OwnerA?.Dispose();
        OwnerB?.Dispose();
        _application.DisposeAsync().AsTask().GetAwaiter().GetResult();
    }

    private static HttpClient CreateClient(Uri address, string token)
    {
        HttpClient client = new() { BaseAddress = address };
        client.DefaultRequestHeaders.Authorization = new("Bearer", token);
        return client;
    }

    private static string FindRepositoryRoot()
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "SimuKit.sln"))) directory = directory.Parent;
        return directory?.FullName ?? throw new DirectoryNotFoundException("SimuKit repository root was not found from the integration test output directory.");
    }
}
