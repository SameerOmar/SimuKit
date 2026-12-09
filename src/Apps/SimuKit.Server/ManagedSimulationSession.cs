// -----------------------------------------------------------------------
//  <copyright file="ManagedSimulationSession.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using SimuKit.Testing;

namespace SimuKit.Server;

internal sealed class ManagedSimulationSession
{
    private readonly CancellationTokenSource _lifetime = new();

    public ManagedSimulationSession(string ownerId, string workspaceId, SimuKitHost host, DateTimeOffset createdAt)
    {
        OwnerId = ownerId;
        WorkspaceId = workspaceId;
        Host = host;
        CreatedAt = createdAt;
        LastActivityAt = createdAt;
        LifetimeToken = _lifetime.Token;
    }

    public string OwnerId { get; }
    public string WorkspaceId { get; }
    public SimuKitHost Host { get; }
    public DateTimeOffset CreatedAt { get; }
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset LastActivityAt { get; set; }
    public int IsDisposed;
    public CancellationToken LifetimeToken { get; }
    public void Cancel() => _lifetime.Cancel();
    public void DisposeLifetime() => _lifetime.Dispose();
}
