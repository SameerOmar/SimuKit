// -----------------------------------------------------------------------
//  <copyright file="WorkspaceStoreTests.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using SimuKit.Studio.Core;
using Xunit;

namespace SimuKit.Studio.Tests;

/// <summary>Verifies workspace path and document handling.</summary>
public sealed class WorkspaceStoreTests
{
    /// <summary>Rejects profile references that escape the workspace root.</summary>
    [Fact]
    public async Task LoadRejectsPathTraversal()
    {
        string root = Path.Combine(Path.GetTempPath(), "simukit-studio-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            string path = Path.Combine(root, "workspace.json");
            await File.WriteAllTextAsync(path, "{\"simulators\":[{\"profile\":\"../outside.json\"}]}");
            await Assert.ThrowsAsync<InvalidDataException>(() => new WorkspaceStore().LoadAsync(path));
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    /// <summary>Writes a new workspace without creating runtime resources.</summary>
    [Fact]
    public async Task CreateAndSaveWritesCanonicalJson()
    {
        string root = Path.Combine(Path.GetTempPath(), "simukit-studio-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            WorkspaceStore store = new();
            WorkspaceDocument document = store.Create(Path.Combine(root, "workspace.json"));
            await store.SaveAsync(document);

            Assert.True(File.Exists(document.FullPath));
            Assert.Contains("\"schemaVersion\": \"1.0\"", await File.ReadAllTextAsync(document.FullPath), StringComparison.Ordinal);
        }
        finally { Directory.Delete(root, recursive: true); }
    }
}
