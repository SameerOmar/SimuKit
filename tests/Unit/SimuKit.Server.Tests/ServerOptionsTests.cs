// -----------------------------------------------------------------------
//  <copyright file="ServerOptionsTests.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Net;
using Xunit;

namespace SimuKit.Server.Tests;

/// <summary>Validates server binding, ownership and workspace trust boundaries before startup.</summary>
public sealed class ServerOptionsTests
{
    /// <summary>Accepts a local loopback configuration using a workspace contained by the trusted root.</summary>
    [Fact]
    public void LoopbackConfigurationAcceptsApprovedWorkspace()
    {
        using TemporaryWorkspace workspace = new();
        SimuKitServerOptions options = CreateOptions(workspace);

        Assert.Equal(IPAddress.Loopback, options.BindAddress);
        Assert.Equal("demo", Assert.Single(options.ApprovedWorkspaces.Keys));
    }

    /// <summary>Rejects remote binding unless the operator explicitly enables it.</summary>
    [Fact]
    public void RemoteBindingRequiresExplicitOptIn()
    {
        using TemporaryWorkspace workspace = new();
        string certificate = Path.Combine(workspace.Root, "server.pfx");
        File.WriteAllText(certificate, "test certificate placeholder");

        Assert.Throws<InvalidOperationException>(() => CreateOptions(workspace, IPAddress.Any, certificatePath: certificate,
            advertisedManagementAddress: "https://api.example.test"));
    }

    /// <summary>Requires HTTPS as the advertised address for remote management.</summary>
    [Fact]
    public void RemoteBindingRejectsHttpAdvertisedAddress()
    {
        using TemporaryWorkspace workspace = new();
        string certificate = Path.Combine(workspace.Root, "server.pfx");
        File.WriteAllText(certificate, "test certificate placeholder");

        Assert.Throws<ArgumentException>(() => CreateOptions(workspace, IPAddress.Any, allowRemoteBinding: true,
            certificatePath: certificate, advertisedManagementAddress: "http://api.example.test"));
    }

    /// <summary>Rejects approved workspace paths outside the configured trusted root.</summary>
    [Fact]
    public void WorkspaceCatalogRejectsPathTraversal()
    {
        using TemporaryWorkspace workspace = new();
        string outsidePath = Path.Combine(workspace.Root, "..", "outside.json");

        Assert.Throws<ArgumentException>(() => new SimuKitServerOptions(workspace.Root,
            new Dictionary<string, string> { ["escape"] = outsidePath }, [new ServerApiKey("owner", "token")]));
    }

    /// <summary>Rejects duplicate owner identities before the server starts.</summary>
    [Fact]
    public void ApiKeyOwnersMustBeUnique()
    {
        using TemporaryWorkspace workspace = new();

        Assert.Throws<ArgumentException>(() => new SimuKitServerOptions(workspace.Root,
            new Dictionary<string, string> { ["demo"] = workspace.WorkspacePath },
            [new ServerApiKey("owner", "token-a"), new ServerApiKey("owner", "token-b")]));
    }

    private static SimuKitServerOptions CreateOptions(
        TemporaryWorkspace workspace,
        IPAddress? bindAddress = null,
        bool allowRemoteBinding = false,
        string? certificatePath = null,
        string? advertisedManagementAddress = null)
    {
        return new SimuKitServerOptions(workspace.Root,
            new Dictionary<string, string> { ["demo"] = workspace.WorkspacePath },
            [new ServerApiKey("owner", "token")], bindAddress, allowRemoteBinding: allowRemoteBinding,
            certificatePath: certificatePath, advertisedManagementAddress: advertisedManagementAddress);
    }
}
