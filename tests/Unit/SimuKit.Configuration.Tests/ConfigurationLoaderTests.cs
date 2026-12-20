// -----------------------------------------------------------------------
//  <copyright file="ConfigurationLoaderTests.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Collections.Immutable;
using System.Text.Json;
using SimuKit.Abstractions.Models;
using SimuKit.Abstractions.Plugins;
using Xunit;

namespace SimuKit.Configuration.Tests;

/// <summary>Acceptance tests for the workspace and Simulator profile configuration boundary.</summary>
public sealed class ConfigurationLoaderTests
{
    /// <summary>Loads the shipped workspace and its referenced Simulator profiles.</summary>
    [Fact]
    public async Task LoadsSuppliedWorkspaceAndSimulatorProfiles()
    {
        string root = FindRoot();
        ConfigurationLoadResult<WorkspaceConfiguration> result = await new SimulationConfigurationLoader().LoadWorkspaceAsync(Path.Combine(root, "profiles", "simulator.json"));

        Assert.True(result.IsValid, string.Join(Environment.NewLine, result.Diagnostics.Select(item => $"{item.Code}: {item.Message} {item.JsonPointer}")));
        Assert.Equal("Kiosk simulation", result.Value!.Definition.Name);
        Assert.Equal(2, result.Value.Simulators.Length);
        Assert.True(result.Value.SourceDocument.TryGetProperty("simulators", out _));
        Assert.False(result.Value.SourceDocument.TryGetProperty("devices", out _));
        Assert.Equal(new[] { "cash-acceptor", "payment-terminal" }, result.Value.Definition.Simulators.Select(Simulator => Simulator.Id));
        LoadedSimulatorProfile cash = result.Value.Simulators.Single(Simulator => Simulator.Definition.Id == "cash-acceptor");
        Assert.Equal("auto", cash.Definition.Transport.Settings.GetProperty("virtualPort").GetProperty("plugin").GetString());
        string[] expectedProviders = OperatingSystem.IsWindows() ? new[] { "virtualport.serialloom", "virtualport.com0com" } : ["virtualport.socat"];
        Assert.Equal(expectedProviders,
            cash.Definition.Transport.Settings.GetProperty("virtualPort").GetProperty("preferredProviders").EnumerateArray().Select(value => value.GetString()).ToArray());
        Assert.False(cash.SourceDocument.GetProperty("transport").GetProperty("settings").TryGetProperty("virtualPort", out _));
    }

    /// <summary>Rejects ambiguous workspace aliases instead of silently choosing one collection.</summary>
    [Fact]
    public async Task RejectsConflictingLegacyAndCanonicalSimulatorCollections()
    {
        using TemporaryWorkspace workspace = new TemporaryWorkspace();
        await File.WriteAllTextAsync(workspace.WorkspacePath,
            """{"schemaVersion":"1.0","name":"conflict","simulators":[],"devices":[{"profile":"old.json"}]}""");

        ConfigurationLoadResult<WorkspaceConfiguration> result = await new SimulationConfigurationLoader().LoadWorkspaceAsync(workspace.WorkspacePath);

        Assert.Null(result.Value);
        Assert.Contains(result.Diagnostics, diagnostic => diagnostic.Code == "CFG_WORKSPACE_ALIAS_CONFLICT");
    }

    /// <summary>Rejects invalid JSON syntax and duplicate property names before schema evaluation.</summary>
    [Fact]
    public async Task RejectsMalformedJsonAndDuplicateProperties()
    {
        using TemporaryWorkspace workspace = new TemporaryWorkspace();
        SimulationConfigurationLoader loader = new SimulationConfigurationLoader();

        await File.WriteAllTextAsync(workspace.WorkspacePath, "{\"schemaVersion\":");
        ConfigurationLoadResult<WorkspaceConfiguration> malformed = await loader.LoadWorkspaceAsync(workspace.WorkspacePath);
        Assert.Contains(malformed.Diagnostics, item => item.Code == "CFG_JSON_INVALID");

        await File.WriteAllTextAsync(workspace.WorkspacePath, "{\"schemaVersion\":\"1.0\",\"schemaVersion\":\"1.0\",\"name\":\"x\",\"simulators\":[]}");
        ConfigurationLoadResult<WorkspaceConfiguration> duplicate = await loader.LoadWorkspaceAsync(workspace.WorkspacePath);
        Assert.Contains(duplicate.Diagnostics, item => item.Code == "CFG_DUPLICATE_KEY" && item.JsonPointer == "/schemaVersion");
    }

    /// <summary>Rejects unresolved profile references and traversal before external reads.</summary>
    [Fact]
    public async Task RejectsMissingProfilesAndPathTraversalBeforeReadingOutsideWorkspace()
    {
        using TemporaryWorkspace workspace = new TemporaryWorkspace();
        SimulationConfigurationLoader loader = new SimulationConfigurationLoader();

        await File.WriteAllTextAsync(workspace.WorkspacePath, "{\"schemaVersion\":\"1.0\",\"name\":\"x\",\"simulators\":[{\"profile\":\"missing.json\"}]}");
        ConfigurationLoadResult<WorkspaceConfiguration> missing = await loader.LoadWorkspaceAsync(workspace.WorkspacePath);
        Assert.Contains(missing.Diagnostics, item => item.Code == "CFG_PROFILE_NOT_FOUND");

        await File.WriteAllTextAsync(workspace.WorkspacePath, "{\"schemaVersion\":\"1.0\",\"name\":\"x\",\"simulators\":[{\"profile\":\"../outside.json\"}]}");
        ConfigurationLoadResult<WorkspaceConfiguration> traversal = await loader.LoadWorkspaceAsync(workspace.WorkspacePath);
        Assert.Contains(traversal.Diagnostics, item => item.Code == "CFG_PATH_TRAVERSAL");
    }

    /// <summary>Applies a deep overlay to an immutable source snapshot.</summary>
    [Fact]
    public async Task AppliesDeepWorkspaceOverridesWithoutChangingSourceDocument()
    {
        string root = FindRoot();
        using JsonDocument overrideDocument = JsonDocument.Parse("{\"settings\":{\"randomSeed\":999}}");
        ConfigurationLoadOptions options = new ConfigurationLoadOptions(workspaceOverrides: overrideDocument.RootElement);
        ConfigurationLoadResult<WorkspaceConfiguration> result = await new SimulationConfigurationLoader().LoadWorkspaceAsync(Path.Combine(root, "profiles", "simulator.json"), options);

        Assert.True(result.IsValid, string.Join(Environment.NewLine, result.Diagnostics.Select(item => item.Code)));
        Assert.Equal(999, result.Value!.SourceDocument.GetProperty("settings").GetProperty("randomSeed").GetInt32());
        using JsonDocument source = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(root, "profiles", "simulator.json")));
        Assert.Equal(12345, source.RootElement.GetProperty("settings").GetProperty("randomSeed").GetInt32());
    }

    /// <summary>Applies locally supplied extension settings schemas during plugin-aware validation.</summary>
    [Fact]
    public async Task RejectsSettingsThatDoNotMatchSelectedExtensionSchema()
    {
        using TemporaryWorkspace workspace = new TemporaryWorkspace();
        await File.WriteAllTextAsync(workspace.WorkspacePath, """
            {"schemaVersion":"1.0","name":"x","simulators":[{"profile":"simulator.json"}]}
            """);
        await File.WriteAllTextAsync(Path.Combine(workspace.DirectoryPath, "simulator.json"), """
            {"schemaVersion":"1.0","id":"Simulator-a","transport":{"plugin":"transport.serial","settings":{"baudRate":"fast"}},"protocol":{"plugin":"protocol.binary"},"behavior":{"plugin":"behavior.generic"}}
            """);
        using JsonDocument schema = JsonDocument.Parse("""
            {"$schema":"https://json-schema.org/draft/2020-12/schema","type":"object","properties":{"baudRate":{"type":"integer"}},"required":["baudRate"],"additionalProperties":false}
            """);
        Uri schemaId = new Uri("https://schemas.example.invalid/transport.serial.json");
        ConfigurationLoadOptions options = new ConfigurationLoadOptions(
            extensionResolver: new TestExtensionResolver(schemaId),
            pluginSettingsSchemas: new Dictionary<Uri, JsonElement> { [schemaId] = schema.RootElement });

        ConfigurationLoadResult<WorkspaceConfiguration> result = await new SimulationConfigurationLoader().LoadWorkspaceAsync(workspace.WorkspacePath, options);

        Assert.Contains(result.Diagnostics, item => item.Code == "CFG_PLUGIN_SETTINGS");
        Assert.Null(result.Value);
    }

    /// <summary>Validates authored serial settings against the shipped schema before runtime normalization.</summary>
    [Fact]
    public async Task ValidatesPhysicalSerialProfileWithTheShippedSettingsSchema()
    {
        using TemporaryWorkspace workspace = new TemporaryWorkspace();
        await File.WriteAllTextAsync(workspace.WorkspacePath, """{"schemaVersion":"1.0","name":"serial","simulators":[{"profile":"simulator.json"}]}""");
        string profilePath = Path.Combine(workspace.DirectoryPath, "simulator.json");
        await File.WriteAllTextAsync(profilePath, """{"schemaVersion":"1.0","id":"serial-simulator","transport":{"plugin":"transport.serial","settings":{"portMode":"physical","portName":"COM1","baudRate":9600}},"protocol":{"plugin":"protocol.binary"},"behavior":{"plugin":"behavior.generic"}}""");
        Uri schemaId = new Uri("urn:simukit:settings:transport-serial:v1");
        using JsonDocument schema = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(FindRoot(), "schemas", "transport-serial-settings.schema.json")));
        ConfigurationLoadOptions options = new ConfigurationLoadOptions(extensionResolver: new TestExtensionResolver(schemaId),
            pluginSettingsSchemas: new Dictionary<Uri, JsonElement> { [schemaId] = schema.RootElement });

        ConfigurationLoadResult<WorkspaceConfiguration> accepted = await new SimulationConfigurationLoader().LoadWorkspaceAsync(workspace.WorkspacePath, options);
        Assert.True(accepted.IsValid, string.Join(Environment.NewLine, accepted.Diagnostics.Select(item => item.Message)));
        await File.WriteAllTextAsync(profilePath, """{"schemaVersion":"1.0","id":"serial-simulator","transport":{"plugin":"transport.serial","settings":{"portMode":"physical","portName":"COM1","baudRate":9600}},"protocol":{"plugin":"protocol.binary"},"communication":{"acknowledgmentCommands":["ACK"],"negativeAcknowledgmentCommands":["NAK"],"acknowledgmentTimeoutMs":250,"maximumRetries":4,"maximumPendingExchanges":8,"correlationField":"exchangeId"},"behavior":{"plugin":"behavior.generic"}}""");
        ConfigurationLoadResult<WorkspaceConfiguration> communication = await new SimulationConfigurationLoader().LoadWorkspaceAsync(workspace.WorkspacePath, options);
        Assert.True(communication.IsValid, string.Join(Environment.NewLine, communication.Diagnostics.Select(item => item.Message)));
        CommunicationSessionSettings settings = communication.Value!.Definition.Simulators.Single().Communication;
        Assert.Equal("ACK", Assert.Single(settings.AcknowledgmentCommands));
        Assert.Equal("NAK", Assert.Single(settings.NegativeAcknowledgmentCommands));
        Assert.Equal(250, settings.AcknowledgmentTimeoutMilliseconds);
        Assert.Equal(4, settings.MaximumRetries);
        Assert.Equal(8, settings.MaximumPendingExchanges);
        Assert.Equal("exchangeId", settings.CorrelationField);

        await File.WriteAllTextAsync(profilePath, """{"schemaVersion":"1.0","id":"serial-simulator","transport":{"plugin":"transport.serial","settings":{"portMode":"physical","portName":"COM1","baudRate":"fast"}},"protocol":{"plugin":"protocol.binary"},"behavior":{"plugin":"behavior.generic"}}""");
        ConfigurationLoadResult<WorkspaceConfiguration> rejected = await new SimulationConfigurationLoader().LoadWorkspaceAsync(workspace.WorkspacePath, options);
        Assert.Contains(rejected.Diagnostics, item => item.Code == "CFG_PLUGIN_SETTINGS");
    }

    /// <summary>Validates generic packet protocol settings before runtime extension creation.</summary>
    [Fact]
    public async Task ValidatesConfigurablePacketProfileAgainstShippedSchema()
    {
        using TemporaryWorkspace workspace = new TemporaryWorkspace();
        await File.WriteAllTextAsync(workspace.WorkspacePath, """{"schemaVersion":"1.0","name":"packets","simulators":[{"profile":"simulator.json"}]}""");
        string profilePath = Path.Combine(workspace.DirectoryPath, "simulator.json");
        const string validProfile = """{"schemaVersion":"1.0","id":"packet-simulator","transport":{"plugin":"transport.serial","settings":{"portMode":"physical","portName":"COM1","baudRate":9600}},"protocol":{"plugin":"protocol.packet","settings":{"fields":[{"name":"command","offset":0,"type":"uint8"}],"checksum":{"algorithm":"crc","offset":1,"width":16,"polynomial":40961,"initialValue":65535,"reflectInput":true,"reflectOutput":true,"xorOut":0}}},"behavior":{"plugin":"behavior.generic"}}""";
        await File.WriteAllTextAsync(profilePath, validProfile);
        string root = FindRoot();
        Uri transportId = new Uri("urn:simukit:settings:transport-serial:v1");
        Uri packetId = new Uri("urn:simukit:settings:protocol-packet-settings:v1");
        using JsonDocument transportSchema = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(root, "schemas", "transport-serial-settings.schema.json")));
        using JsonDocument packetSchema = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(root, "schemas", "protocol-packet-settings.schema.json")));
        ConfigurationLoadOptions options = new ConfigurationLoadOptions(
            extensionResolver: new TestExtensionResolver(transportId, packetId),
            pluginSettingsSchemas: new Dictionary<Uri, JsonElement> { [transportId] = transportSchema.RootElement, [packetId] = packetSchema.RootElement });
        ConfigurationLoadResult<WorkspaceConfiguration> valid = await new SimulationConfigurationLoader().LoadWorkspaceAsync(workspace.WorkspacePath, options);
        Assert.True(valid.IsValid, string.Join(Environment.NewLine, valid.Diagnostics.Select(item => item.Message)));
        string roleProfile = validProfile.Replace("\"type\":\"uint8\"", "\"type\":\"uint8\",\"wireRole\":\"header\"", StringComparison.Ordinal);
        await File.WriteAllTextAsync(profilePath, roleProfile);
        ConfigurationLoadResult<WorkspaceConfiguration> roleValid = await new SimulationConfigurationLoader().LoadWorkspaceAsync(workspace.WorkspacePath, options);
        Assert.True(roleValid.IsValid, string.Join(Environment.NewLine, roleValid.Diagnostics.Select(item => item.Message)));

        string fixedSettings = "\"fields\":[{\"name\":\"command\",\"offset\":0,\"type\":\"uint8\"}],\"checksum\":{\"algorithm\":\"crc\",\"offset\":1,\"width\":16,\"polynomial\":40961,\"initialValue\":65535,\"reflectInput\":true,\"reflectOutput\":true,\"xorOut\":0}";
        string variableSettings = "\"packetLength\":5,\"fields\":[{\"name\":\"length\",\"offset\":0,\"type\":\"uint8\",\"source\":\"length\",\"lengthOf\":\"payload\"},{\"name\":\"payload\",\"offset\":1,\"type\":\"bytes\",\"length\":3,\"lengthMode\":\"payload\"}],\"checksum\":{\"algorithm\":\"xor8\",\"offset\":0,\"offsetMode\":\"endRelative\"}";
        string variableProfile = validProfile.Replace(fixedSettings, variableSettings, StringComparison.Ordinal);
        await File.WriteAllTextAsync(profilePath, variableProfile);
        ConfigurationLoadResult<WorkspaceConfiguration> variableValid = await new SimulationConfigurationLoader().LoadWorkspaceAsync(workspace.WorkspacePath, options);
        Assert.True(variableValid.IsValid, string.Join(Environment.NewLine, variableValid.Diagnostics.Select(item => item.Message)));

        string layoutsSettings = "\"layouts\":[{\"name\":\"request\",\"direction\":\"request\",\"discriminator\":{\"field\":\"command\",\"value\":16},\"fields\":[{\"name\":\"command\",\"offset\":0,\"type\":\"uint8\"}]},{\"name\":\"response\",\"direction\":\"response\",\"discriminator\":{\"field\":\"command\",\"value\":144},\"fields\":[{\"name\":\"command\",\"offset\":0,\"type\":\"uint8\"}]}]";
        string layoutsProfile = validProfile.Replace(fixedSettings, layoutsSettings, StringComparison.Ordinal);
        await File.WriteAllTextAsync(profilePath, layoutsProfile);
        ConfigurationLoadResult<WorkspaceConfiguration> layoutsValid = await new SimulationConfigurationLoader().LoadWorkspaceAsync(workspace.WorkspacePath, options);
        Assert.True(layoutsValid.IsValid, string.Join(Environment.NewLine, layoutsValid.Diagnostics.Select(item => item.Message)));

        await File.WriteAllTextAsync(profilePath, variableProfile.Replace("\"lengthMode\":\"payload\"", "\"lengthMode\":\"dynamic\"", StringComparison.Ordinal));
        ConfigurationLoadResult<WorkspaceConfiguration> invalid = await new SimulationConfigurationLoader().LoadWorkspaceAsync(workspace.WorkspacePath, options);
        Assert.Contains(invalid.Diagnostics, item => item.Code == "CFG_PLUGIN_SETTINGS" && item.JsonPointer!.Contains("protocol", StringComparison.Ordinal));
        Assert.Null(invalid.Value);
    }

    /// <summary>Validates length-prefix framing settings structurally before Simulator startup.</summary>
    [Fact]
    public async Task ValidatesLengthPrefixSettingsAgainstShippedSchema()
    {
        using TemporaryWorkspace workspace = new TemporaryWorkspace();
        await File.WriteAllTextAsync(workspace.WorkspacePath, """{"schemaVersion":"1.0","name":"framing","simulators":[{"profile":"simulator.json"}]}""");
        string profilePath = Path.Combine(workspace.DirectoryPath, "simulator.json");
        const string prefix = """{"schemaVersion":"1.0","id":"framed-simulator","transport":{"plugin":"transport.serial","settings":{"portMode":"physical","portName":"COM1","baudRate":9600}},"protocol":{"plugin":"protocol.binary"},"framing":{"plugin":"framing.length-prefix","settings":{"lengthFieldWidth":2,"byteOrder":"littleEndian"}},"behavior":{"plugin":"behavior.generic"}}""";
        await File.WriteAllTextAsync(profilePath, prefix);
        string root = FindRoot();
        Uri transportId = new Uri("urn:simukit:settings:transport-serial:v1");
        Uri framingId = new Uri("urn:simukit:settings:framing-length-prefix-settings:v1");
        using JsonDocument transportSchema = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(root, "schemas", "transport-serial-settings.schema.json")));
        using JsonDocument framingSchema = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(root, "schemas", "framing-length-prefix-settings.schema.json")));
        ConfigurationLoadOptions options = new ConfigurationLoadOptions(
            extensionResolver: new TestExtensionResolver(transportId, framingSchema: framingId),
            pluginSettingsSchemas: new Dictionary<Uri, JsonElement> { [transportId] = transportSchema.RootElement, [framingId] = framingSchema.RootElement });
        ConfigurationLoadResult<WorkspaceConfiguration> valid = await new SimulationConfigurationLoader().LoadWorkspaceAsync(workspace.WorkspacePath, options);
        Assert.True(valid.IsValid, string.Join(Environment.NewLine, valid.Diagnostics.Select(item => item.Message)));

        await File.WriteAllTextAsync(profilePath, prefix.Replace("\"lengthFieldWidth\":2", "\"lengthFieldWidth\":3", StringComparison.Ordinal));
        ConfigurationLoadResult<WorkspaceConfiguration> invalid = await new SimulationConfigurationLoader().LoadWorkspaceAsync(workspace.WorkspacePath, options);
        Assert.Contains(invalid.Diagnostics, item => item.Code == "CFG_PLUGIN_SETTINGS" && item.JsonPointer!.Contains("framing", StringComparison.Ordinal));
    }

    /// <summary>Validates composite control/data frame definitions against the shipped schema.</summary>
    [Fact]
    public async Task ValidatesCompositeFramingSettingsAgainstShippedSchema()
    {
        using TemporaryWorkspace workspace = new TemporaryWorkspace();
        await File.WriteAllTextAsync(workspace.WorkspacePath, """{"schemaVersion":"1.0","name":"composite","simulators":[{"profile":"simulator.json"}]}""");
        string profilePath = Path.Combine(workspace.DirectoryPath, "simulator.json");
        const string profile = """
            {"schemaVersion":"1.0","id":"composite-simulator","transport":{"plugin":"transport.serial","settings":{"portMode":"physical","portName":"COM1","baudRate":9600}},"protocol":{"plugin":"protocol.binary"},"framing":{"plugin":"framing.composite","settings":{"maximumFrameSize":1024,"outboundFrame":"data","frames":[{"name":"ack","type":"control","bytes":"06","priority":10},{"name":"data","type":"frame","adapter":"framing.length-prefix","settings":{"lengthFieldWidth":1},"startMarker":"F2","endMarker":"03"}]}},"behavior":{"plugin":"behavior.generic"}}
            """;
        await File.WriteAllTextAsync(profilePath, profile);
        string root = FindRoot();
        Uri transportId = new("urn:simukit:settings:transport-serial:v1");
        Uri framingId = new("urn:simukit:settings:framing-composite-settings:v1");
        using JsonDocument transportSchema = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(root, "schemas", "transport-serial-settings.schema.json")));
        using JsonDocument framingSchema = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(root, "schemas", "framing-composite-settings.schema.json")));
        ConfigurationLoadOptions options = new ConfigurationLoadOptions(
            extensionResolver: new TestExtensionResolver(transportId, framingSchema: framingId, framingId: "framing.composite"),
            pluginSettingsSchemas: new Dictionary<Uri, JsonElement> { [transportId] = transportSchema.RootElement, [framingId] = framingSchema.RootElement });

        ConfigurationLoadResult<WorkspaceConfiguration> valid = await new SimulationConfigurationLoader().LoadWorkspaceAsync(workspace.WorkspacePath, options);
        Assert.True(valid.IsValid, string.Join(Environment.NewLine, valid.Diagnostics.Select(item => item.Message)));
        await File.WriteAllTextAsync(profilePath, profile.Replace("\"bytes\":\"06\"", "\"bytes\":\"not-hex\"", StringComparison.Ordinal));
        ConfigurationLoadResult<WorkspaceConfiguration> invalid = await new SimulationConfigurationLoader().LoadWorkspaceAsync(workspace.WorkspacePath, options);
        Assert.Contains(invalid.Diagnostics, item => item.Code == "CFG_PLUGIN_SETTINGS" && item.JsonPointer!.Contains("framing", StringComparison.Ordinal));
    }

    /// <summary>Validates manifests as data and rejects an entry assembly that escapes its directory.</summary>
    [Fact]
    public async Task ValidatesPluginManifestWithoutLoadingEntryAssemblyAndRejectsTraversal()
    {
        using TemporaryWorkspace workspace = new TemporaryWorkspace();
        string assemblyPath = Path.Combine(workspace.DirectoryPath, "plugin.dll");
        await File.WriteAllBytesAsync(assemblyPath, []);
        string manifestPath = Path.Combine(workspace.DirectoryPath, "plugin.json");
        string manifest = """
            {"id":"example.plugin","version":"1.0.0","minimumContractVersion":"2.0.0","entryAssembly":"plugin.dll","entryType":"Example.Plugin"}
            """;
        await File.WriteAllTextAsync(manifestPath, manifest);

        SimulationConfigurationLoader loader = new SimulationConfigurationLoader();
        ConfigurationLoadResult<PluginManifestConfiguration> valid = await loader.LoadPluginManifestAsync(manifestPath);
        Assert.True(valid.IsValid, string.Join(Environment.NewLine, valid.Diagnostics.Select(item => item.Code)));
        Assert.Equal(Path.GetFullPath(assemblyPath), valid.Value!.EntryAssemblyPath);

        await File.WriteAllTextAsync(manifestPath, manifest.Replace("plugin.dll", "../plugin.dll", StringComparison.Ordinal));
        ConfigurationLoadResult<PluginManifestConfiguration> traversal = await loader.LoadPluginManifestAsync(manifestPath);
        Assert.Contains(traversal.Diagnostics, item => item.Code == "CFG_PATH_TRAVERSAL");
    }

    private static string FindRoot()
    {
        DirectoryInfo? directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "SimuKit.sln")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new DirectoryNotFoundException("Could not locate SimuKit.sln.");
    }

    private sealed class TemporaryWorkspace : IDisposable
    {
        public TemporaryWorkspace()
        {
            DirectoryPath = Path.Combine(Path.GetTempPath(), "SimuKit.Configuration.Tests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(DirectoryPath);
            WorkspacePath = Path.Combine(DirectoryPath, "workspace.json");
        }

        public string DirectoryPath
        {
            get;
        }
        public string WorkspacePath
        {
            get;
        }

        public void Dispose()
        {
            Directory.Delete(DirectoryPath, recursive: true);
        }
    }

    private sealed class TestExtensionResolver(Uri transportSchema, Uri? packetSchema = null, Uri? framingSchema = null, string framingId = "framing.length-prefix") : IExtensionResolver
    {
        public TContract Create<TContract>(string id, JsonElement settings, ExtensionContext context) where TContract : class
        {
            throw new NotSupportedException("Configuration validation never creates plugin instances.");
        }

        public IReadOnlyList<ExtensionDescriptor> Describe<TContract>() where TContract : class
        {
            string id = typeof(TContract) == typeof(ITransportAdapter) ? "transport.serial" :
                typeof(TContract) == typeof(IProtocolAdapter) ? packetSchema is null ? "protocol.binary" : "protocol.packet" :
                typeof(TContract) == typeof(IFramingAdapter) ? framingSchema is null ? "framing.passthrough" : framingId :
                typeof(TContract) == typeof(ISimulatorBehaviorAdapter) ? "behavior.generic" : "unknown";
            Uri? schema = typeof(TContract) == typeof(ITransportAdapter) ? transportSchema : typeof(TContract) == typeof(IProtocolAdapter) ? packetSchema : typeof(TContract) == typeof(IFramingAdapter) ? framingSchema : null;
            return [new ExtensionDescriptor(typeof(TContract), id, id, new Version(1, 0), schema, supportedPlatforms: ImmutableArray.Create("any"))];
        }
    }
}
