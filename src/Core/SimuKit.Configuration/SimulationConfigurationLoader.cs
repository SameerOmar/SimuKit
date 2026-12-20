// -----------------------------------------------------------------------
//  <copyright file="SimulationConfigurationLoader.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using SimuKit.Abstractions.Diagnostics;
using SimuKit.Abstractions.Models;
using SimuKit.Abstractions.Plugins;
using SimuKit.Configuration.Internal;

namespace SimuKit.Configuration;

/// <summary>Loads versioned JSON workspaces and simulator profiles without allocating or starting runtime resources.</summary>
public sealed class SimulationConfigurationLoader
{
    private static readonly JsonElement EmptyObject = JsonDocument.Parse("{}").RootElement.Clone();
    private readonly EmbeddedSchemaValidator _schemaValidator = new();

    /// <summary>Loads, structurally validates, semantically validates, and freezes a workspace and its referenced simulator profiles.</summary>
    public async ValueTask<ConfigurationLoadResult<WorkspaceConfiguration>> LoadWorkspaceAsync(
        string workspacePath,
        ConfigurationLoadOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(workspacePath);
        options ??= new ConfigurationLoadOptions();
        List<Diagnostic> diagnostics = new List<Diagnostic>();
        (string? fullWorkspacePath, string? workspaceRoot, Diagnostic? pathDiagnostic) = ConfigurationPathGuard.ResolveWorkspace(workspacePath, options);
        if (pathDiagnostic is not null)
        {
            return Invalid<WorkspaceConfiguration>(pathDiagnostic);
        }

        (JsonElement? workspaceSource, IReadOnlyList<Diagnostic>? readDiagnostics) = await ConfigurationJson.ReadFileAsync(
            fullWorkspacePath!, options.MaximumDocumentBytes, cancellationToken).ConfigureAwait(false);
        diagnostics.AddRange(readDiagnostics);
        if (workspaceSource is null)
        {
            return Invalid<WorkspaceConfiguration>(diagnostics);
        }

        JsonElement workspace = workspaceSource.Value;
        if (options.WorkspaceOverrides is { } workspaceOverrides)
        {
            if (workspaceOverrides.ValueKind != JsonValueKind.Object)
            {
                return Invalid<WorkspaceConfiguration>(Error("CFG_OVERRIDE_INVALID", "Workspace overrides must be a JSON object.", fullWorkspacePath!));
            }

            workspace = ConfigurationJson.DeepMerge(workspace, workspaceOverrides);
        }

        (workspace, Diagnostic? terminologyDiagnostic) = NormalizeWorkspaceTerminology(workspace, fullWorkspacePath!);
        if (terminologyDiagnostic is not null)
        {
            return Invalid<WorkspaceConfiguration>(terminologyDiagnostic);
        }

        diagnostics.AddRange(ValidateBuiltIn("simulator", workspace, fullWorkspacePath!));
        if (HasErrors(diagnostics))
        {
            return Invalid<WorkspaceConfiguration>(diagnostics);
        }

        string workspaceVersion = workspace.GetProperty("schemaVersion").GetString()!;
        if (!StringComparer.Ordinal.Equals(workspaceVersion, "1.0"))
        {
            diagnostics.Add(Error("CFG_SCHEMA_VERSION", "Workspace schema version is not supported.", fullWorkspacePath!, "/schemaVersion"));
            return Invalid<WorkspaceConfiguration>(diagnostics);
        }

        ValidateWorkspacePaths(workspace, fullWorkspacePath!, workspaceRoot!, options, diagnostics);

        ImmutableArray<LoadedSimulatorProfile>.Builder loadedProfiles = ImmutableArray.CreateBuilder<LoadedSimulatorProfile>();
        ImmutableArray<SimulatorDefinition>.Builder definitions = ImmutableArray.CreateBuilder<SimulatorDefinition>();
        HashSet<string> simulatorIds = new HashSet<string>(StringComparer.Ordinal);
        JsonElement simulatorSelections = workspace.GetProperty("simulators");
        int simulatorIndex = 0;
        foreach (JsonElement workspaceSimulator in simulatorSelections.EnumerateArray())
        {
            cancellationToken.ThrowIfCancellationRequested();
            string profileReference = workspaceSimulator.GetProperty("profile").GetString()!;
            string profilePointer = ConfigurationJson.AppendPointer(ConfigurationJson.AppendPointer("/simulators", simulatorIndex.ToString(CultureInfo.InvariantCulture)), "profile");
            simulatorIndex++;

            (string? simulatorPath, Diagnostic? referenceDiagnostic) = ConfigurationPathGuard.ResolveWorkspaceReference(
                profileReference, workspaceRoot!, options, fullWorkspacePath!, profilePointer);
            if (referenceDiagnostic is not null)
            {
                diagnostics.Add(referenceDiagnostic);
                continue;
            }

            if (!File.Exists(simulatorPath!))
            {
                diagnostics.Add(Error("CFG_PROFILE_NOT_FOUND", "Referenced simulator profile was not found.", fullWorkspacePath!, profilePointer));
                continue;
            }

            (JsonElement? simulatorSource, IReadOnlyList<Diagnostic>? simulatorReadDiagnostics) = await ConfigurationJson.ReadFileAsync(
                simulatorPath!, options.MaximumDocumentBytes, cancellationToken).ConfigureAwait(false);
            diagnostics.AddRange(simulatorReadDiagnostics);
            if (simulatorSource is null)
            {
                continue;
            }

            JsonElement simulator = simulatorSource.Value;
            if (options.SimulatorProfileOverrides.TryGetValue(profileReference, out JsonElement simulatorOverride))
            {
                if (simulatorOverride.ValueKind != JsonValueKind.Object)
                {
                    diagnostics.Add(Error("CFG_OVERRIDE_INVALID", "Simulator profile overrides must be JSON objects.", fullWorkspacePath!, profilePointer));
                    continue;
                }

                simulator = ConfigurationJson.DeepMerge(simulator, simulatorOverride);
            }

            IReadOnlyList<Diagnostic> simulatorDiagnostics = ValidateBuiltIn("simulator-profile", simulator, simulatorPath!);
            diagnostics.AddRange(simulatorDiagnostics);
            if (simulatorDiagnostics.Count > 0)
            {
                continue;
            }

            string simulatorSchemaVersion = simulator.GetProperty("schemaVersion").GetString()!;
            if (!StringComparer.Ordinal.Equals(simulatorSchemaVersion, "1.0"))
            {
                diagnostics.Add(Error("CFG_SCHEMA_VERSION", "Simulator schema version is not supported.", simulatorPath!, "/schemaVersion"));
                continue;
            }

            ValidateSimulatorSemantics(simulator, simulatorPath!, diagnostics);
            ValidatePluginSelections(simulator, simulatorPath!, options, diagnostics);

            string id = simulator.GetProperty("id").GetString()!;
            if (!simulatorIds.Add(id))
            {
                diagnostics.Add(Error("CFG_SIMULATOR_ID_DUPLICATE", "Simulator IDs must be unique within a workspace.", simulatorPath!, "/id"));
            }

            bool enabled = workspaceSimulator.TryGetProperty("enabled", out JsonElement workspaceEnabled)
                ? workspaceEnabled.GetBoolean()
                : !simulator.TryGetProperty("enabled", out JsonElement profileEnabled) || profileEnabled.GetBoolean();

            try
            {
                SimulatorDefinition definition = CreateSimulatorDefinition(simulator, enabled, workspace);
                definitions.Add(definition);
                loadedProfiles.Add(new LoadedSimulatorProfile(simulatorPath!, profileReference, definition, simulator));
            }
            catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
            {
                diagnostics.Add(Error("CFG_SIMULATOR_INVALID", "Simulator profile could not be represented as an immutable definition.", simulatorPath!, "/id"));
            }
        }

        if (HasErrors(diagnostics))
        {
            return Invalid<WorkspaceConfiguration>(diagnostics);
        }

        SimulationDefinition simulationDefinition = new SimulationDefinition(
            workspaceVersion,
            workspace.GetProperty("name").GetString()!,
            definitions.ToImmutable());
        return new ConfigurationLoadResult<WorkspaceConfiguration>(
            new WorkspaceConfiguration(fullWorkspacePath!, workspaceRoot!, simulationDefinition, workspace, loadedProfiles.ToImmutable()),
            diagnostics);
    }

    private static (JsonElement Workspace, Diagnostic? Diagnostic) NormalizeWorkspaceTerminology(JsonElement workspace, string file)
    {
        if (workspace.ValueKind != JsonValueKind.Object)
        {
            return (workspace, null);
        }

        bool hasCanonical = workspace.TryGetProperty("simulators", out JsonElement canonical);
        bool hasLegacy = workspace.TryGetProperty("devices", out JsonElement legacy);
        if (hasCanonical && hasLegacy && !JsonNode.DeepEquals(
                JsonNode.Parse(canonical.GetRawText()), JsonNode.Parse(legacy.GetRawText())))
        {
            return (workspace, Error("CFG_WORKSPACE_ALIAS_CONFLICT",
                "Workspace contains both 'simulators' and legacy 'devices' with different values. Keep only 'simulators' and merge any needed entries.",
                file, "/devices"));
        }

        if (!hasLegacy)
        {
            return (workspace, null);
        }

        JsonObject normalized = JsonNode.Parse(workspace.GetRawText()) as JsonObject ?? new JsonObject();
        normalized.Remove("devices");
        normalized["simulators"] ??= JsonNode.Parse(legacy.GetRawText());
        using JsonDocument document = JsonDocument.Parse(normalized.ToJsonString());
        return (document.RootElement.Clone(), null);
    }

    /// <summary>Loads and validates a plugin manifest as data. The entry assembly is checked for containment but never loaded.</summary>
    public async ValueTask<ConfigurationLoadResult<PluginManifestConfiguration>> LoadPluginManifestAsync(
        string manifestPath,
        ConfigurationLoadOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(manifestPath);
        options ??= new ConfigurationLoadOptions();
        string fullPath;
        try
        {
            fullPath = Path.GetFullPath(manifestPath);
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return Invalid<PluginManifestConfiguration>(Error("CFG_PATH_INVALID", "Plugin manifest path is invalid.", manifestPath));
        }

        string manifestDirectory = Path.GetDirectoryName(fullPath)!;
        string workspaceRoot = options.WorkspaceRoot ?? manifestDirectory;
        string? allowedRoot = ConfigurationPathGuard.IsWithin(fullPath, workspaceRoot)
            ? Path.GetFullPath(workspaceRoot)
            : options.TrustedFileRoots.Where(root => ConfigurationPathGuard.IsWithin(fullPath, root)).OrderByDescending(root => root.Length).FirstOrDefault();
        if (allowedRoot is null)
        {
            return Invalid<PluginManifestConfiguration>(Error("CFG_PATH_OUTSIDE_WORKSPACE", "Plugin manifest is outside the workspace and trusted file roots.", fullPath));
        }

        Diagnostic? pathError = ConfigurationPathGuard.EnsureNoReparsePoints(fullPath, allowedRoot);
        if (pathError is not null)
        {
            return Invalid<PluginManifestConfiguration>(pathError);
        }

        (JsonElement? source, IReadOnlyList<Diagnostic>? readDiagnostics) = await ConfigurationJson.ReadFileAsync(fullPath, options.MaximumDocumentBytes, cancellationToken).ConfigureAwait(false);
        if (source is null)
        {
            return Invalid<PluginManifestConfiguration>(readDiagnostics);
        }

        JsonElement manifest = source.Value;
        List<Diagnostic> diagnostics = ValidateBuiltIn("plugin", manifest, fullPath).ToList();
        if (HasErrors(diagnostics))
        {
            return Invalid<PluginManifestConfiguration>(diagnostics);
        }

        string id = manifest.GetProperty("id").GetString()!;
        if (!IsCanonicalPluginId(id))
        {
            diagnostics.Add(Error("CFG_PLUGIN_ID_INVALID", "Plugin manifest ID must use lowercase ASCII letters, digits, dot, underscore, or hyphen.", fullPath, "/id"));
        }

        if (!TryVersion(manifest, "version", fullPath, diagnostics, out Version? version) ||
            !TryVersion(manifest, "minimumContractVersion", fullPath, diagnostics, out Version? minimumContractVersion))
        {
            return Invalid<PluginManifestConfiguration>(diagnostics);
        }

        Version? maximumContractVersion = null;
        if (manifest.TryGetProperty("maximumContractVersion", out JsonElement maximumValue) && maximumValue.ValueKind != JsonValueKind.Null)
        {
            if (maximumValue.ValueKind != JsonValueKind.String || !Version.TryParse(maximumValue.GetString(), out maximumContractVersion))
            {
                diagnostics.Add(Error("CFG_PLUGIN_VERSION_INVALID", "maximumContractVersion must be a numeric version.", fullPath, "/maximumContractVersion"));
            }
            else if (maximumContractVersion < minimumContractVersion)
            {
                diagnostics.Add(Error("CFG_PLUGIN_VERSION_RANGE", "maximumContractVersion cannot be lower than minimumContractVersion.", fullPath, "/maximumContractVersion"));
            }
        }

        string entryAssembly = manifest.GetProperty("entryAssembly").GetString()!;
        if (Path.IsPathRooted(entryAssembly) || ContainsTraversal(entryAssembly))
        {
            diagnostics.Add(Error("CFG_PATH_TRAVERSAL", "Plugin entry assembly must be relative and cannot contain parent-directory traversal.", fullPath, "/entryAssembly"));
            return Invalid<PluginManifestConfiguration>(diagnostics);
        }

        string entryAssemblyPath = Path.GetFullPath(Path.Combine(manifestDirectory, entryAssembly));
        if (!ConfigurationPathGuard.IsWithin(entryAssemblyPath, manifestDirectory))
        {
            diagnostics.Add(Error("CFG_PATH_TRAVERSAL", "Plugin entry assembly resolves outside its manifest directory.", fullPath, "/entryAssembly"));
        }
        else if (!File.Exists(entryAssemblyPath))
        {
            diagnostics.Add(Error("CFG_PLUGIN_ENTRY_MISSING", "Plugin entry assembly does not exist beside the manifest.", fullPath, "/entryAssembly"));
        }
        else if (ConfigurationPathGuard.EnsureNoReparsePoints(entryAssemblyPath, allowedRoot) is { } entryPathError)
        {
            diagnostics.Add(entryPathError with
            {
                JsonPointer = "/entryAssembly"
            });
        }

        if (HasErrors(diagnostics))
        {
            return Invalid<PluginManifestConfiguration>(diagnostics);
        }

        ImmutableArray<string> platforms = manifest.TryGetProperty("supportedPlatforms", out JsonElement platformArray)
            ? platformArray.EnumerateArray().Select(platform => platform.GetString()!).ToImmutableArray()
            : ImmutableArray<string>.Empty;
        return new ConfigurationLoadResult<PluginManifestConfiguration>(
            new PluginManifestConfiguration(
                fullPath,
                id,
                version!,
                minimumContractVersion!,
                maximumContractVersion,
                entryAssemblyPath,
                manifest.GetProperty("entryType").GetString()!,
                platforms,
                manifest),
            diagnostics);
    }

    private IReadOnlyList<Diagnostic> ValidateBuiltIn(string name, JsonElement document, string path)
    {
        try
        {
            return _schemaValidator.ValidateBuiltIn(name, document, path);
        }
        catch (Exception exception) when (exception is JsonException or InvalidDataException or InvalidOperationException or ArgumentException)
        {
            return [Error("CFG_SCHEMA_INVALID", "Built-in JSON Schema could not be loaded or evaluated.", path)];
        }
    }

    private void ValidateWorkspacePaths(
        JsonElement workspace,
        string sourcePath,
        string workspaceRoot,
        ConfigurationLoadOptions options,
        List<Diagnostic> diagnostics)
    {
        if (!workspace.TryGetProperty("plugins", out JsonElement pluginSettings) ||
            !pluginSettings.TryGetProperty("directory", out JsonElement directoryValue))
        {
            return;
        }

        string directory = directoryValue.GetString()!;
        if (ContainsTraversal(directory))
        {
            diagnostics.Add(Error("CFG_PATH_TRAVERSAL", "Plugin directory cannot contain parent-directory traversal.", sourcePath, "/plugins/directory"));
            return;
        }

        string fullDirectory = Path.GetFullPath(Path.Combine(workspaceRoot, directory));
        if (!ConfigurationPathGuard.IsWithin(fullDirectory, workspaceRoot))
        {
            diagnostics.Add(Error("CFG_PATH_OUTSIDE_WORKSPACE", "Plugin directory escapes the workspace root.", sourcePath, "/plugins/directory"));
            return;
        }

        if (Directory.Exists(fullDirectory) && ConfigurationPathGuard.EnsureNoReparsePoints(fullDirectory, workspaceRoot) is { } pathError)
        {
            diagnostics.Add(pathError with
            {
                File = sourcePath,
                JsonPointer = "/plugins/directory"
            });
        }
    }

    private void ValidateSimulatorSemantics(JsonElement simulator, string file, List<Diagnostic> diagnostics)
    {
        JsonElement transport = simulator.GetProperty("transport");
        if (transport.TryGetProperty("settings", out JsonElement transportSettings) &&
            transportSettings.ValueKind == JsonValueKind.Object && transportSettings.TryGetProperty("virtualPort", out _))
        {
            diagnostics.Add(Error("CFG_VIRTUAL_PORT_LOCATION", "Configure a virtual serial provider in transport.virtualPort, not inside transport.settings.", file, "/transport/settings/virtualPort"));
        }

        JsonElement behavior = simulator.GetProperty("behavior");
        HashSet<string> declaredStates = new HashSet<string>(StringComparer.Ordinal);
        if (behavior.TryGetProperty("states", out JsonElement states))
        {
            int index = 0;
            foreach (JsonElement state in states.EnumerateArray())
            {
                string name = state.GetString()!;
                if (!declaredStates.Add(name))
                {
                    diagnostics.Add(Error("CFG_STATE_DUPLICATE", "Declared behavior states must be unique.", file, $"/behavior/states/{index}"));
                }

                index++;
            }
        }

        if (behavior.TryGetProperty("initialState", out JsonElement initialState) &&
            declaredStates.Count > 0 && !declaredStates.Contains(initialState.GetString()!))
        {
            diagnostics.Add(Error("CFG_STATE_UNKNOWN", "initialState must name a declared behavior state.", file, "/behavior/initialState"));
        }

        ValidateUniqueIds(simulator, "rules", file, "CFG_RULE_ID_DUPLICATE", diagnostics);
        ValidateUniqueIds(simulator, "events", file, "CFG_EVENT_ID_DUPLICATE", diagnostics);
        ValidateUniqueIds(simulator, "faults", file, "CFG_FAULT_ID_DUPLICATE", diagnostics);

        if (simulator.TryGetProperty("rules", out JsonElement rules))
        {
            int index = 0;
            foreach (JsonElement rule in rules.EnumerateArray())
            {
                if (rule.TryGetProperty("transitionTo", out JsonElement transition) && declaredStates.Count > 0 && !declaredStates.Contains(transition.GetString()!))
                {
                    diagnostics.Add(Error("CFG_STATE_UNKNOWN", "Rule transitionTo must name a declared behavior state.", file, $"/rules/{index}/transitionTo"));
                }

                index++;
            }
        }

        if (simulator.TryGetProperty("events", out JsonElement events))
        {
            int index = 0;
            foreach (JsonElement simulatorEvent in events.EnumerateArray())
            {
                if (simulatorEvent.TryGetProperty("requiredState", out JsonElement requiredState) && declaredStates.Count > 0 && !declaredStates.Contains(requiredState.GetString()!))
                {
                    diagnostics.Add(Error("CFG_STATE_UNKNOWN", "Event requiredState must name a declared behavior state.", file, $"/events/{index}/requiredState"));
                }

                index++;
            }
        }
    }

    private void ValidatePluginSelections(JsonElement simulator, string file, ConfigurationLoadOptions options, List<Diagnostic> diagnostics)
    {
        if (options.ExtensionResolver is null)
        {
            return;
        }

        ValidateSelection<ITransportAdapter>(simulator.GetProperty("transport"), "/transport", file, options, diagnostics);
        ValidateSelection<IProtocolAdapter>(simulator.GetProperty("protocol"), "/protocol", file, options, diagnostics);
        ValidateSelection<ISimulatorBehaviorAdapter>(simulator.GetProperty("behavior"), "/behavior", file, options, diagnostics);
        if (simulator.TryGetProperty("framing", out JsonElement framing))
        {
            ValidateSelection<IFramingAdapter>(framing, "/framing", file, options, diagnostics);
        }

        JsonElement transport = simulator.GetProperty("transport");
        if (transport.TryGetProperty("virtualPort", out JsonElement virtualPort))
        {
            string providerId = virtualPort.GetProperty("plugin").GetString()!;
            if (StringComparer.Ordinal.Equals(providerId, "auto"))
            {
                ValidateAutomaticProvider(virtualPort, file, options, diagnostics);
            }
            else
            {
                ValidateVirtualPortProvider(virtualPort, file, options, diagnostics);
            }
        }
    }

    private void ValidateSelection<TContract>(
        JsonElement selection,
        string pointer,
        string file,
        ConfigurationLoadOptions options,
        List<Diagnostic> diagnostics)
        where TContract : class
    {
        string pluginId = selection.GetProperty("plugin").GetString()!;
        ExtensionDescriptor? descriptor = options.ExtensionResolver!.Describe<TContract>()
            .FirstOrDefault(candidate => StringComparer.Ordinal.Equals(candidate.Id, pluginId));
        if (descriptor is null)
        {
            diagnostics.Add(Error("CFG_PLUGIN_MISSING", "Selected extension is not registered for the required contract.", file, pointer + "/plugin"));
            return;
        }

        if (!SupportsCurrentPlatform(descriptor.SupportedPlatforms))
        {
            diagnostics.Add(Error("CFG_PLUGIN_PLATFORM", "Selected extension does not support the current platform.", file, pointer + "/plugin"));
        }

        if (descriptor.SettingsSchema is not { } settingsSchema)
        {
            return;
        }

        if (!settingsSchema.IsAbsoluteUri)
        {
            diagnostics.Add(Error("CFG_PLUGIN_SCHEMA_URI", "Plugin settings schema identifier must be an absolute URI.", file, pointer + "/settings"));
            return;
        }

        if (!options.PluginSettingsSchemas.TryGetValue(settingsSchema, out JsonElement schemaDocument))
        {
            diagnostics.Add(Error("CFG_PLUGIN_SCHEMA_MISSING", "No locally supplied schema document is registered for this plugin settings schema.", file, pointer + "/settings"));
            return;
        }

        if (EmbeddedSchemaValidator.ContainsRemoteReference(schemaDocument))
        {
            diagnostics.Add(Error("CFG_SCHEMA_REFERENCE", "Plugin settings schemas cannot fetch remote or external references.", file, pointer + "/settings"));
            return;
        }

        JsonElement settings = selection.TryGetProperty("settings", out JsonElement settingsValue) ? settingsValue : EmptyObject;
        try
        {
            diagnostics.AddRange(_schemaValidator.ValidatePluginSettings(settingsSchema, schemaDocument, settings, file, pointer + "/settings"));
        }
        catch (Exception exception) when (exception is JsonException or InvalidDataException or InvalidOperationException or ArgumentException)
        {
            diagnostics.Add(Error("CFG_PLUGIN_SCHEMA_INVALID", "Plugin settings schema is invalid or could not be evaluated.", file, pointer + "/settings"));
        }
    }

    private void ValidateVirtualPortProvider(JsonElement selection, string file, ConfigurationLoadOptions options, List<Diagnostic> diagnostics)
    {
        string pluginId = selection.GetProperty("plugin").GetString()!;
        ExtensionDescriptor? descriptor = options.ExtensionResolver!.Describe<IVirtualSerialPortProvider>()
            .FirstOrDefault(candidate => StringComparer.Ordinal.Equals(candidate.Id, pluginId));
        if (descriptor is null)
        {
            diagnostics.Add(Error("CFG_PLUGIN_MISSING", "Selected extension is not registered for the virtual serial provider contract.", file, "/transport/virtualPort/plugin"));
            return;
        }

        if (!SupportsCurrentPlatform(descriptor.SupportedPlatforms))
        {
            diagnostics.Add(Error("CFG_PLUGIN_PLATFORM", "Selected virtual serial provider does not support this platform.", file, "/transport/virtualPort/plugin"));
        }

        ValidateProviderSettings(selection, descriptor, file, options, diagnostics);
    }

    private void ValidateAutomaticProvider(JsonElement virtualPort, string file, ConfigurationLoadOptions options, List<Diagnostic> diagnostics)
    {
        string[] required = virtualPort.TryGetProperty("requiredCapabilities", out JsonElement capabilities)
            ? capabilities.EnumerateObject().Where(property => property.Value.ValueKind == JsonValueKind.True).Select(property => property.Name).ToArray()
            : [];
        ExtensionDescriptor[] providers = options.ExtensionResolver!.Describe<IVirtualSerialPortProvider>()
            .Where(provider => SupportsCurrentPlatform(provider.SupportedPlatforms) && required.All(capability => provider.Capabilities.ContainsKey(capability)))
            .ToArray();
        if (providers.Length == 0)
        {
            diagnostics.Add(Error("CFG_PROVIDER_CAPABILITY", "No registered virtual port provider satisfies the requested capabilities.", file, "/transport/virtualPort/requiredCapabilities"));
            return;
        }

        foreach (ExtensionDescriptor? provider in providers)
        {
            ValidateProviderSettings(virtualPort, provider, file, options, diagnostics);
        }
    }

    private void ValidateProviderSettings(JsonElement selection, ExtensionDescriptor descriptor, string file,
        ConfigurationLoadOptions options, List<Diagnostic> diagnostics)
    {
        if (descriptor.SettingsSchema is not { } settingsSchema)
        {
            return;
        }

        if (!settingsSchema.IsAbsoluteUri)
        {
            diagnostics.Add(Error("CFG_PLUGIN_SCHEMA_URI", "Provider settings schema identifier must be an absolute URI.", file, "/transport/virtualPort/providerSettings"));
            return;
        }

        if (!options.PluginSettingsSchemas.TryGetValue(settingsSchema, out JsonElement schemaDocument))
        {
            diagnostics.Add(Error("CFG_PLUGIN_SCHEMA_MISSING", "No locally supplied schema document is registered for this provider settings schema.", file, "/transport/virtualPort/providerSettings"));
            return;
        }

        if (EmbeddedSchemaValidator.ContainsRemoteReference(schemaDocument))
        {
            diagnostics.Add(Error("CFG_SCHEMA_REFERENCE", "Provider settings schemas cannot fetch remote or external references.", file, "/transport/virtualPort/providerSettings"));
            return;
        }

        string pluginId = descriptor.Id;
        JsonElement settings = selection.TryGetProperty("providerSettings", out JsonElement providerSettings) &&
            providerSettings.ValueKind == JsonValueKind.Object && providerSettings.TryGetProperty(pluginId, out JsonElement selectedSettings)
            ? selectedSettings : EmptyObject;
        try
        {
            diagnostics.AddRange(_schemaValidator.ValidatePluginSettings(settingsSchema, schemaDocument, settings, file, "/transport/virtualPort/providerSettings/" + pluginId));
        }
        catch (Exception exception) when (exception is JsonException or InvalidDataException or InvalidOperationException or ArgumentException)
        {
            diagnostics.Add(Error("CFG_PLUGIN_SCHEMA_INVALID", "Provider settings schema is invalid or could not be evaluated.", file, "/transport/virtualPort/providerSettings/" + pluginId));
        }
    }

    private static bool SupportsCurrentPlatform(ImmutableArray<string> platforms)
    {
        if (platforms.IsDefaultOrEmpty || platforms.Contains("any", StringComparer.Ordinal))
        {
            return true;
        }

        string current = OperatingSystem.IsWindows() ? "windows" : OperatingSystem.IsLinux() ? "linux" : OperatingSystem.IsMacOS() ? "osx" : "unknown";
        return platforms.Contains(current, StringComparer.Ordinal);
    }

    private static SimulatorDefinition CreateSimulatorDefinition(JsonElement simulator, bool enabled, JsonElement workspace)
    {
        return new(
            simulator.GetProperty("id").GetString()!,
            simulator.TryGetProperty("name", out JsonElement name) ? name.GetString()! : simulator.GetProperty("id").GetString()!,
            CreateTransportSelection(simulator.GetProperty("transport"), workspace),
            CreateSelection(simulator.GetProperty("protocol")),
            CreateSelection(simulator.GetProperty("behavior")),
            simulator.TryGetProperty("framing", out JsonElement framing) ? CreateSelection(framing) : null,
            enabled,
            simulator.TryGetProperty("communication", out JsonElement communication) ? CreateCommunicationSettings(communication) : CommunicationSessionSettings.Default);
    }

    private static CommunicationSessionSettings CreateCommunicationSettings(JsonElement communication)
    {
        static ImmutableArray<string> ReadCommands(JsonElement settings, string propertyName)
        {
            if (!settings.TryGetProperty(propertyName, out JsonElement commands)) return [];
            return commands.EnumerateArray().Select(command => command.GetString()!).ToImmutableArray();
        }

        return new CommunicationSessionSettings(
            ReadCommands(communication, "acknowledgmentCommands"),
            ReadCommands(communication, "negativeAcknowledgmentCommands"),
            communication.TryGetProperty("acknowledgmentTimeoutMs", out JsonElement timeout) ? timeout.GetInt32() : 1000,
            communication.TryGetProperty("maximumRetries", out JsonElement retries) ? retries.GetInt32() : 2,
            communication.TryGetProperty("maximumPendingExchanges", out JsonElement pending) ? pending.GetInt32() : 1024,
            communication.TryGetProperty("correlationField", out JsonElement correlationField) ? correlationField.GetString() : null);
    }

    private static PluginSelection CreateSelection(JsonElement selection)
    {
        return new(selection.GetProperty("plugin").GetString()!, selection.TryGetProperty("settings", out JsonElement settings) ? settings : EmptyObject);
    }

    // The provider is selected by the transport plugin, but remains a sibling in the author-facing profile.
    // Normalize it into the opaque transport settings passed to the adapter factory after both schemas validate.
    private static PluginSelection CreateTransportSelection(JsonElement transport, JsonElement workspace)
    {
        JsonObject settings = transport.TryGetProperty("settings", out JsonElement configured)
            ? JsonNode.Parse(configured.GetRawText()) as JsonObject ?? new JsonObject()
            : new JsonObject();
        if (transport.TryGetProperty("virtualPort", out JsonElement virtualPort))
        {
            JsonObject normalizedProvider = JsonNode.Parse(virtualPort.GetRawText()) as JsonObject ?? new JsonObject();
            if (!normalizedProvider.ContainsKey("preferredProviders") && ReadCurrentProviderPreferences(workspace) is { Count: > 0 } preferences)
            {
                normalizedProvider["preferredProviders"] = JsonSerializer.SerializeToNode(preferences);
            }

            settings["virtualPort"] = normalizedProvider;
        }

        using JsonDocument document = JsonDocument.Parse(settings.ToJsonString());
        return new PluginSelection(transport.GetProperty("plugin").GetString()!, document.RootElement);
    }

    private static IReadOnlyList<string>? ReadCurrentProviderPreferences(JsonElement workspace)
    {
        if (!workspace.TryGetProperty("virtualPortProviders", out JsonElement providers) ||
            !providers.TryGetProperty("preferredProviders", out JsonElement preferences))
        {
            return null;
        }

        string platform = OperatingSystem.IsWindows() ? "windows" : OperatingSystem.IsLinux() ? "linux" : OperatingSystem.IsMacOS() ? "macos" : "unknown";
        return preferences.TryGetProperty(platform, out JsonElement selected) && selected.ValueKind == JsonValueKind.Array
            ? selected.EnumerateArray().Where(value => value.ValueKind == JsonValueKind.String).Select(value => value.GetString()!).ToArray()
            : null;
    }

    private static void ValidateUniqueIds(JsonElement simulator, string property, string file, string code, List<Diagnostic> diagnostics)
    {
        if (!simulator.TryGetProperty(property, out JsonElement entries))
        {
            return;
        }

        HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
        int index = 0;
        foreach (JsonElement item in entries.EnumerateArray())
        {
            string id = item.GetProperty("id").GetString()!;
            if (!seen.Add(id))
            {
                diagnostics.Add(Error(code, $"{property} IDs must be unique within a simulator profile.", file, $"/{property}/{index}/id"));
            }

            index++;
        }
    }

    private static bool TryVersion(JsonElement manifest, string property, string file, List<Diagnostic> diagnostics, out Version? version)
    {
        if (manifest.TryGetProperty(property, out JsonElement value) && value.ValueKind == JsonValueKind.String && Version.TryParse(value.GetString(), out Version? parsed))
        {
            version = parsed;
            return true;
        }

        version = null;
        diagnostics.Add(Error("CFG_PLUGIN_VERSION_INVALID", $"{property} must be a numeric version.", file, "/" + property));
        return false;
    }

    private static bool IsCanonicalPluginId(string id)
    {
        return id.Length > 0 && (id[0] is (>= 'a' and <= 'z') or (>= '0' and <= '9')) &&
        id.All(character => character is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '.' or '_' or '-');
    }

    private static bool ContainsTraversal(string path)
    {
        return path.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries).Any(segment => segment == "..");
    }

    private static bool HasErrors(IEnumerable<Diagnostic> diagnostics)
    {
        return diagnostics.Any(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
    }

    private static ConfigurationLoadResult<T> Invalid<T>(Diagnostic diagnostic) where T : class
    {
        return new(null, [diagnostic]);
    }

    private static ConfigurationLoadResult<T> Invalid<T>(IEnumerable<Diagnostic> diagnostics) where T : class
    {
        return new(null, diagnostics);
    }

    private static Diagnostic Error(string code, string message, string file, string? pointer = null)
    {
        return new(code, DiagnosticSeverity.Error, message, file, pointer);
    }
}
