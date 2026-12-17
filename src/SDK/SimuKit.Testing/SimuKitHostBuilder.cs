// -----------------------------------------------------------------------
//  <copyright file="SimuKitHostBuilder.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Nodes;
using SimuKit.Abstractions.Plugins;
using SimuKit.Configuration;
using SimuKit.Engine;

namespace SimuKit.Testing;

/// <summary>Fluent, single-use builder for validated workspace-backed test hosts.</summary>
public sealed class SimuKitHostBuilder
{
    private readonly SimulationConfigurationLoader _loader = new();
    private readonly Dictionary<string, JsonElement> _simulatorPatches = new(StringComparer.Ordinal);
    private IExtensionResolver? _resolver;
    private string? _workspacePath;
    private string? _simulatorProfilePath;
    private ConfigurationLoadOptions _configurationOptions = new();
    private SimulationEngineOptions _engineOptions = new();
    private IDisposable? _resolverOwner;
    private int _started;

    internal SimuKitHostBuilder()
    {
    }

    /// <summary>Sets the frozen plugin resolver. Its lifetime remains owned by the caller.</summary>
    public SimuKitHostBuilder UseResolver(IExtensionResolver resolver)
    {
        EnsureMutable();
        if (_resolver is not null)
        {
            throw new InvalidOperationException("A plugin resolver has already been configured.");
        }

        _resolver = resolver ?? throw new ArgumentNullException(nameof(resolver));
        return this;
    }

    /// <summary>Uses a resolver owned by the resulting host and disposed after its simulation session.</summary>
    public SimuKitHostBuilder UseOwnedResolver(IExtensionResolver resolver, IDisposable owner)
    {
        EnsureMutable();
        ArgumentNullException.ThrowIfNull(owner);
        UseResolver(resolver);
        _resolverOwner = owner;
        return this;
    }

    /// <summary>Selects a JSON workspace whose referenced simulator profiles form this session.</summary>
    public SimuKitHostBuilder LoadWorkspace(string path)
    {
        EnsureMutable();
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        if (_simulatorProfilePath is not null)
        {
            throw new InvalidOperationException("A workspace or a single simulator profile can be selected, not both.");
        }

        _workspacePath = path;
        return this;
    }

    /// <summary>Selects one simulator JSON profile and creates a temporary one-simulator workspace for validation.</summary>
    public SimuKitHostBuilder LoadSimulator(string simulatorProfilePath)
    {
        EnsureMutable();
        ArgumentException.ThrowIfNullOrWhiteSpace(simulatorProfilePath);
        if (_workspacePath is not null)
        {
            throw new InvalidOperationException("A workspace or a single simulator profile can be selected, not both.");
        }

        _simulatorProfilePath = Path.GetFullPath(simulatorProfilePath);
        return this;
    }

    /// <summary>Applies host-approved roots, local plugin schemas, and configuration limits.</summary>
    public SimuKitHostBuilder WithConfigurationOptions(ConfigurationLoadOptions options)
    {
        EnsureMutable();
        _configurationOptions = options ?? throw new ArgumentNullException(nameof(options));
        return this;
    }

    /// <summary>Sets the trusted workspace root while retaining schemas and other configuration limits.</summary>
    public SimuKitHostBuilder WithWorkspaceRoot(string workspaceRoot)
    {
        EnsureMutable();
        ArgumentException.ThrowIfNullOrWhiteSpace(workspaceRoot);
        _configurationOptions = new ConfigurationLoadOptions(
            workspaceRoot,
            _configurationOptions.TrustedFileRoots,
            _configurationOptions.ExtensionResolver,
            _configurationOptions.PluginSettingsSchemas,
            _configurationOptions.WorkspaceOverrides,
            _configurationOptions.SimulatorProfileOverrides,
            _configurationOptions.MaximumDocumentBytes);
        return this;
    }

    /// <summary>Sets per-session engine bounds and the injected engine clock.</summary>
    public SimuKitHostBuilder WithEngineOptions(SimulationEngineOptions options)
    {
        EnsureMutable();
        _engineOptions = options ?? throw new ArgumentNullException(nameof(options));
        return this;
    }

    /// <summary>Adds an immutable JSON overlay for a simulator, keyed by its profile ID.</summary>
    public SimuKitHostBuilder ConfigureSimulator(string simulatorId, Action<SimulatorProfileOverrideBuilder> configure)
    {
        EnsureMutable();
        ArgumentException.ThrowIfNullOrWhiteSpace(simulatorId);
        ArgumentNullException.ThrowIfNull(configure);
        if (_simulatorPatches.ContainsKey(simulatorId))
        {
            throw new ArgumentException($"Simulator '{simulatorId}' is already configured in this builder.", nameof(simulatorId));
        }

        SimulatorProfileOverrideBuilder patch = new SimulatorProfileOverrideBuilder();
        configure(patch);
        _simulatorPatches.Add(simulatorId, patch.Build());
        return this;
    }

    /// <summary>Loads, validates, applies test-only overlays, and starts one ready host.</summary>
    public ValueTask<SimuKitHost> StartAsync(CancellationToken cancellationToken = default) => StartAsync(null, cancellationToken);

    /// <summary>Loads and validates one workspace, starting only the selected enabled simulators initially.</summary>
    public async ValueTask<SimuKitHost> StartAsync(IEnumerable<string>? initiallyStartedSimulatorIds, CancellationToken cancellationToken = default)
    {
        EnsureMutable();
        if (Interlocked.Exchange(ref _started, 1) != 0)
        {
            throw new InvalidOperationException("A SimuKitHostBuilder starts at most one host.");
        }

        IExtensionResolver resolver = _resolver ?? throw new InvalidOperationException("A frozen plugin resolver must be supplied before starting the test host.");
        if (_workspacePath is null && _simulatorProfilePath is null)
        {
            throw new InvalidOperationException("A workspace or simulator JSON profile must be selected before starting the test host.");
        }

        string? generatedWorkspaceRoot = null;
        try
        {
            string? workspacePath = _workspacePath;
            if (_simulatorProfilePath is not null)
            {
                generatedWorkspaceRoot = Path.Combine(Path.GetTempPath(), "simukit-test-profile-" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(generatedWorkspaceRoot);
                var syntheticWorkspace = new
                {
                    schemaVersion = "1.0",
                    name = Path.GetFileNameWithoutExtension(_simulatorProfilePath),
                    simulators = new[] { new { profile = _simulatorProfilePath, enabled = true } }
                };
                workspacePath = Path.Combine(generatedWorkspaceRoot, "workspace.json");
                await File.WriteAllTextAsync(workspacePath, JsonSerializer.Serialize(syntheticWorkspace), cancellationToken).ConfigureAwait(false);
            }

            string path = workspacePath!;
            ConfigurationLoadResult<WorkspaceConfiguration> preflight = await _loader.LoadWorkspaceAsync(path, CreateOptions(resolver, _configurationOptions.SimulatorProfileOverrides, generatedWorkspaceRoot), cancellationToken).ConfigureAwait(false);
            if (!preflight.IsValid)
            {
                throw new SimuKitConfigurationException(preflight.Diagnostics);
            }

            Dictionary<string, string> profileReferences = preflight.Value!.Simulators.ToDictionary(simulator => simulator.Definition.Id, simulator => simulator.ProfileReference, StringComparer.Ordinal);
            Dictionary<string, JsonElement> overrides = _configurationOptions.SimulatorProfileOverrides.ToDictionary(pair => pair.Key, pair => pair.Value.Clone(), StringComparer.Ordinal);
            foreach ((string? simulatorId, JsonElement patch) in _simulatorPatches)
            {
                if (!profileReferences.TryGetValue(simulatorId, out string? profileReference))
                {
                    throw new ArgumentException($"Simulator '{simulatorId}' is not declared in the validated workspace.", nameof(simulatorId));
                }

                overrides[profileReference] = Merge(overrides.GetValueOrDefault(profileReference), patch);
            }

            ConfigurationLoadResult<WorkspaceConfiguration> loaded = _simulatorPatches.Count == 0
                ? preflight
                : await _loader.LoadWorkspaceAsync(path, CreateOptions(resolver, overrides, generatedWorkspaceRoot), cancellationToken).ConfigureAwait(false);
            if (!loaded.IsValid)
            {
                throw new SimuKitConfigurationException(loaded.Diagnostics);
            }

            SimulationBuilder builder = new SimulationBuilder(loaded.Value!.Definition, resolver, _engineOptions);
            foreach (LoadedSimulatorProfile simulator in loaded.Value.Simulators)
            {
                builder.WithSimulatorProfile(simulator.Definition.Id, simulator.SourceDocument);
            }

            SimulationSession session = await builder.StartAsync(initiallyStartedSimulatorIds, cancellationToken).ConfigureAwait(false);
            IDisposable? owner = _resolverOwner;
            _resolverOwner = null;
            return new SimuKitHost(session, owner);
        }
        catch
        {
            _resolverOwner?.Dispose();
            _resolverOwner = null;
            throw;
        }
        finally
        {
            if (generatedWorkspaceRoot is not null && Directory.Exists(generatedWorkspaceRoot))
            {
                try
                {
                    Directory.Delete(generatedWorkspaceRoot, recursive: true);
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
    }

    private ConfigurationLoadOptions CreateOptions(IExtensionResolver resolver, IReadOnlyDictionary<string, JsonElement> simulatorOverrides, string? generatedWorkspaceRoot)
    {
        return new(workspaceRoot: generatedWorkspaceRoot ?? _configurationOptions.WorkspaceRoot,
            trustedFileRoots: generatedWorkspaceRoot is null
                ? _configurationOptions.TrustedFileRoots
                : _configurationOptions.TrustedFileRoots.Add(Path.GetDirectoryName(_simulatorProfilePath!)!),
            extensionResolver: resolver,
            pluginSettingsSchemas: _configurationOptions.PluginSettingsSchemas,
            workspaceOverrides: _configurationOptions.WorkspaceOverrides,
            simulatorProfileOverrides: simulatorOverrides,
            maximumDocumentBytes: _configurationOptions.MaximumDocumentBytes);
    }

    private static JsonElement Merge(JsonElement? existing, JsonElement patch)
    {
        JsonObject target = existing is { ValueKind: JsonValueKind.Object } json
            ? JsonNode.Parse(json.GetRawText()) as JsonObject ?? new JsonObject()
            : new JsonObject();
        JsonObject source = JsonNode.Parse(patch.GetRawText()) as JsonObject ?? throw new ArgumentException("A simulator override must be a JSON object.", nameof(patch));
        MergeObject(target, source);
        using JsonDocument document = JsonDocument.Parse(target.ToJsonString());
        return document.RootElement.Clone();
    }

    private static void MergeObject(JsonObject target, JsonObject source)
    {
        foreach ((string? key, JsonNode? value) in source)
        {
            if (value is JsonObject sourceObject && target[key] is JsonObject targetObject)
            {
                MergeObject(targetObject, sourceObject);
            }
            else
            {
                target[key] = value?.DeepClone();
            }
        }
    }

    private void EnsureMutable()
    {
        if (Volatile.Read(ref _started) != 0)
        {
            throw new InvalidOperationException("A started builder cannot be changed.");
        }
    }
}
