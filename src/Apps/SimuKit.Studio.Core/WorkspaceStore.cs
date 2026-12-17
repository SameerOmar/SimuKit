// -----------------------------------------------------------------------
//  <copyright file="WorkspaceStore.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Text.Json;
using System.Text.Json.Nodes;
using System.Collections.Immutable;

namespace SimuKit.Studio.Core;

/// <summary>Loads and atomically saves JSON workspaces and profile files within the workspace root.</summary>
public sealed class WorkspaceStore
{
    private const int MaximumDocumentBytes = 4 * 1024 * 1024;

    /// <summary>Creates an in-memory empty workspace document at the selected path.</summary>
    public WorkspaceDocument Create(string path, string name = "New SimuKit Workspace")
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        string fullPath = Path.GetFullPath(path);
        JsonObject workspace = new()
        {
            ["$schema"] = "../schemas/simulator.schema.json",
            ["schemaVersion"] = "1.0",
            ["name"] = name,
            ["settings"] = new JsonObject { ["randomSeed"] = 12345, ["defaultTimeoutMs"] = 5000 },
            ["plugins"] = new JsonObject { ["loadExternalPlugins"] = false, ["directory"] = "./plugins" },
            ["simulators"] = new JsonArray()
        };
        return new WorkspaceDocument(fullPath, workspace.ToJsonString(new JsonSerializerOptions { WriteIndented = true }), []);
    }

    /// <summary>Reads a workspace and every profile reference while enforcing root containment and size limits.</summary>
    public async Task<WorkspaceDocument> LoadAsync(string path, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        string fullPath = Path.GetFullPath(path);
        string root = Path.GetDirectoryName(fullPath)!;
        string workspaceJson = await ReadBoundedAsync(fullPath, cancellationToken).ConfigureAwait(false);
        JsonObject normalized = JsonNode.Parse(workspaceJson) as JsonObject
            ?? throw new InvalidDataException("Workspace must be a JSON object.");
        bool hasSimulators = normalized.ContainsKey("simulators");
        bool hasLegacyDevices = normalized.ContainsKey("devices");
        if (hasSimulators && hasLegacyDevices && !JsonNode.DeepEquals(normalized["simulators"], normalized["devices"]))
            throw new InvalidDataException("Workspace contains conflicting 'simulators' and legacy 'devices' collections. Merge them into 'simulators'.");
        if (hasLegacyDevices)
        {
            normalized["simulators"] ??= normalized["devices"]?.DeepClone();
            normalized.Remove("devices");
            workspaceJson = normalized.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
        }
        using JsonDocument workspace = JsonDocument.Parse(workspaceJson);
        if (!workspace.RootElement.TryGetProperty("simulators", out JsonElement simulators) || simulators.ValueKind != JsonValueKind.Array)
            throw new InvalidDataException("Workspace must declare a simulators array before it can be edited.");

        ImmutableArray<WorkspaceProfileDocument>.Builder profiles = ImmutableArray.CreateBuilder<WorkspaceProfileDocument>();
        HashSet<string> references = new(StringComparer.Ordinal);
        foreach (JsonElement simulator in simulators.EnumerateArray())
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!simulator.TryGetProperty("profile", out JsonElement profileElement) || profileElement.ValueKind != JsonValueKind.String)
                throw new InvalidDataException("Each workspace simulator must reference one JSON profile file.");
            string reference = profileElement.GetString()!;
            if (!references.Add(reference)) continue;
            string profilePath = ResolveContainedPath(root, reference);
            profiles.Add(new WorkspaceProfileDocument(reference, profilePath,
                await ReadBoundedAsync(profilePath, cancellationToken).ConfigureAwait(false)));
        }

        return new WorkspaceDocument(fullPath, workspaceJson, profiles.ToImmutable());
    }

    /// <summary>Reads a bounded external profile file and checks its required simulator identity and transport shape.</summary>
    public async Task<string> ReadSimulatorProfileForImportAsync(string path, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        string json = await ReadBoundedAsync(Path.GetFullPath(path), cancellationToken).ConfigureAwait(false);
        using JsonDocument profile = JsonDocument.Parse(json);
        JsonElement root = profile.RootElement;
        if (root.ValueKind != JsonValueKind.Object ||
            !root.TryGetProperty("id", out JsonElement id) || id.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(id.GetString()))
            throw new InvalidDataException("A simulator profile must be a JSON object with a non-empty string id.");
        if (!root.TryGetProperty("transport", out JsonElement transport) || transport.ValueKind != JsonValueKind.Object ||
            !transport.TryGetProperty("plugin", out JsonElement plugin) || plugin.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(plugin.GetString()))
            throw new InvalidDataException("A simulator profile must declare a transport plugin ID.");
        return json;
    }

    /// <summary>Saves the workspace and referenced profiles using write-through temporary files and replace.</summary>
    public async Task SaveAsync(WorkspaceDocument document, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(document);
        JsonDocument parsed = JsonDocument.Parse(document.Json);
        parsed.Dispose();
        foreach (WorkspaceProfileDocument profile in document.Profiles)
        {
            string containedPath = ResolveContainedPath(document.Root, profile.Reference);
            if (!Path.GetFullPath(profile.FullPath).Equals(containedPath, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
                throw new InvalidDataException("Profile path does not match its workspace-relative reference.");
            using JsonDocument profileJson = JsonDocument.Parse(profile.Json);
            await WriteAtomicAsync(containedPath, profile.Json, cancellationToken).ConfigureAwait(false);
        }
        await WriteAtomicAsync(document.FullPath, document.Json, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Copies the current workspace and referenced profiles to a directory without leaving the workspace tree.</summary>
    public async Task ExportAsync(WorkspaceDocument document, string destinationDirectory, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(document);
        string destination = Path.GetFullPath(destinationDirectory);
        Directory.CreateDirectory(destination);
        string sourceRoot = document.Root;
        foreach (WorkspaceProfileDocument profile in document.Profiles)
        {
            string relative = Path.GetRelativePath(sourceRoot, profile.FullPath);
            string target = ResolveContainedPath(destination, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            await WriteAtomicAsync(target, profile.Json, cancellationToken).ConfigureAwait(false);
        }
        await WriteAtomicAsync(Path.Combine(destination, Path.GetFileName(document.FullPath)), document.Json, cancellationToken).ConfigureAwait(false);
    }

    private static string ResolveContainedPath(string root, string reference)
    {
        if (Path.IsPathRooted(reference)) throw new InvalidDataException("Profile references must be relative to the workspace root.");
        string fullRoot = Path.GetFullPath(root);
        string fullPath = Path.GetFullPath(Path.Combine(fullRoot, reference));
        string relative = Path.GetRelativePath(fullRoot, fullPath);
        if (relative == ".." || relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal) || Path.IsPathRooted(relative))
            throw new InvalidDataException("Profile references must remain inside the workspace root.");
        string current = fullRoot;
        foreach (string segment in relative.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar))
        {
            current = Path.Combine(current, segment);
            FileSystemInfo entry = Directory.Exists(current) ? new DirectoryInfo(current) : new FileInfo(current);
            if (entry.Exists && (entry.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("Workspace files cannot traverse symbolic links or reparse points.");
        }
        return fullPath;
    }

    private static async Task<string> ReadBoundedAsync(string path, CancellationToken cancellationToken)
    {
        FileInfo info = new(path);
        if (!info.Exists) throw new FileNotFoundException("Workspace or referenced profile file was not found.", path);
        if (info.Length > MaximumDocumentBytes) throw new InvalidDataException("Workspace and profile JSON documents cannot exceed 4 MiB.");
        return await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false);
    }

    private static async Task WriteAtomicAsync(string path, string text, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await File.WriteAllTextAsync(temporary, text, cancellationToken).ConfigureAwait(false);
            File.Move(temporary, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }
}
