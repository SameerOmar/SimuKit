// -----------------------------------------------------------------------
//  <copyright file="WorkspaceViewModelTests.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Text.Json;
using System.Collections.Immutable;
using SimuKit.Studio.Core;
using SimuKit.Studio.ViewModels;
using SimuKit.Defaults;
using Xunit;

namespace SimuKit.Studio.Tests;

/// <summary>Verifies JSON-backed profile editing in the workspace view model.</summary>
public sealed class WorkspaceViewModelTests
{
    /// <summary>Formats profile objects while preserving unknown properties.</summary>
    [Fact]
    public void SetProfileJsonPreservesUnknownProperties()
    {
        WorkspaceViewModel viewModel = new(null!, null!, null!, null!, null!);

        viewModel.SetProfileJson("{\"id\":\"Simulator-a\",\"custom\":{\"flag\":true}}");

        using JsonDocument profile = JsonDocument.Parse(viewModel.ProfileJson);
        Assert.Equal("Simulator-a", profile.RootElement.GetProperty("id").GetString());
        Assert.True(profile.RootElement.GetProperty("custom").GetProperty("flag").GetBoolean());
    }

    /// <summary>Validates serial draft semantics while allowing unknown plugin settings to survive.</summary>
    [Fact]
    public void SerialEditorDraftValidationAcceptsSupportedSettingsAndRejectsInvalidValues()
    {
        WorkspaceViewModel viewModel = new(null!, null!, null!, null!, null!);
        using JsonDocument valid = JsonDocument.Parse("""{"id":"cash","transport":{"plugin":"transport.serial","settings":{"portMode":"virtual","baudRate":9600,"dataBits":8,"parity":"None","stopBits":"One","handshake":"None","dtrEnable":false,"readTimeoutMs":0,"writeTimeoutMs":1000,"readBufferSize":4096,"maximumWriteBytes":1048576,"queueCapacity":64,"futureOption":{"enabled":true}}}}""");
        using JsonDocument invalid = JsonDocument.Parse("""{"id":"cash","transport":{"plugin":"transport.serial","settings":{"portMode":"physical","baudRate":99999999,"dataBits":4,"parity":"Oddish","stopBits":"One","handshake":"RequestToSend","rtsEnable":true,"readTimeoutMs":600001,"readBufferSize":0,"queueCapacity":8193}}}""");

        Assert.Empty(viewModel.ValidateSerialEditorDraft(valid.RootElement));
        IReadOnlyList<string> diagnostics = viewModel.ValidateSerialEditorDraft(invalid.RootElement);
        Assert.Contains(diagnostics, item => item.Contains("port name", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(diagnostics, item => item.Contains("Baud rate", StringComparison.Ordinal));
        Assert.Contains(diagnostics, item => item.Contains("Data bits", StringComparison.Ordinal));
        Assert.Contains(diagnostics, item => item.Contains("parity", StringComparison.Ordinal));
        Assert.Contains(diagnostics, item => item.Contains("readTimeoutMs", StringComparison.Ordinal));
        Assert.Contains(diagnostics, item => item.Contains("readBufferSize", StringComparison.Ordinal));
        Assert.Contains(diagnostics, item => item.Contains("queueCapacity", StringComparison.Ordinal));
        Assert.Contains(diagnostics, item => item.Contains("handshake controls RTS", StringComparison.Ordinal));
    }

    /// <summary>Updates one profile property without dropping other fields.</summary>
    [Fact]
    public void SetProfilePropertyRetainsOtherFields()
    {
        WorkspaceViewModel viewModel = new(null!, null!, null!, null!, null!);
        viewModel.ProfileJson = "{\"id\":\"Simulator-a\",\"enabled\":false}";
        using JsonDocument replacement = JsonDocument.Parse("true");

        viewModel.SetProfileProperty("enabled", replacement.RootElement);

        using JsonDocument profile = JsonDocument.Parse(viewModel.ProfileJson);
        Assert.Equal("Simulator-a", profile.RootElement.GetProperty("id").GetString());
        Assert.True(profile.RootElement.GetProperty("enabled").GetBoolean());
    }

    /// <summary>Shows configured profiles as stopped dashboard inventory before a runtime starts.</summary>
    [Fact]
    public void DashboardBuildsOfflineSimulatorRowsFromProfiles()
    {
        WorkspaceViewModel viewModel = new(null!, null!, null!, null!, null!);
        WorkspaceProfileDocument profile = new("cash.json", "cash.json",
            """{"id":"cash-01","name":"Cash Acceptor","enabled":true,"transport":{"plugin":"transport.serial"}}""");
        viewModel.Profiles.Add(profile);

        StudioDashboardSimulatorViewModel row = Assert.Single(viewModel.DashboardSimulators);
        viewModel.SelectedDashboardSimulator = row;

        Assert.Equal("cash-01", row.Id);
        Assert.Equal("Cash Acceptor", row.Name);
        Assert.Equal("Serial", row.Transport);
        Assert.Equal("Not allocated", row.Endpoint);
        Assert.Equal("Stopped", row.State);
        Assert.Equal(0, viewModel.DashboardRunningSimulatorCount);
        Assert.Same(profile, viewModel.SelectedProfile);
    }

    /// <summary>Adds a named graphical Simulator draft to the workspace and keeps both JSON documents synchronized.</summary>
    [Theory]
    [InlineData("HTTP", "transport.http", "protocol.http")]
    [InlineData("Serial", "transport.serial", "protocol.binary")]
    public async Task AddSimulatorCreatesProfileAndWorkspaceReference(string transport, string expectedTransport, string expectedProtocol)
    {
        string root = Path.Combine(Path.GetTempPath(), "simukit-add-Simulator-tests", Guid.NewGuid().ToString("N"));
        WorkspaceStore store = new();
        WorkspaceDocument document = store.Create(Path.Combine(root, "workspace.json"), "Test") with
        {
            Json = """{"schemaVersion":"1.0","name":"Test","simulators":[],"extension":{"kept":true}}"""
        };
        WorkspaceViewModel viewModel = new(store, null!, null!, new SimulatorDialogsStub(new StudioNewSimulatorRequest("Counter Terminal", transport)), null!);
        viewModel.Document = document;
        viewModel.WorkspaceJson = viewModel.Document.Json;

        try
        {
            await viewModel.AddSimulatorCommand.ExecuteAsync(null);

            WorkspaceProfileDocument profile = Assert.Single(viewModel.Profiles);
            using JsonDocument workspace = JsonDocument.Parse(viewModel.WorkspaceJson);
            using JsonDocument profileJson = JsonDocument.Parse(profile.Json);
            Assert.Equal("counter-terminal.json", profile.Reference);
            Assert.Equal(profile.Reference, workspace.RootElement.GetProperty("simulators")[0].GetProperty("profile").GetString());
            Assert.True(workspace.RootElement.GetProperty("extension").GetProperty("kept").GetBoolean());
            Assert.Equal(expectedTransport, profileJson.RootElement.GetProperty("transport").GetProperty("plugin").GetString());
            Assert.Equal(expectedProtocol, profileJson.RootElement.GetProperty("protocol").GetProperty("plugin").GetString());
            Assert.Same(profile, viewModel.SelectedProfile);
            Assert.Contains("Save the workspace", viewModel.Status, StringComparison.Ordinal);
            Assert.Equal("Counter Terminal", viewModel.DashboardSimulators[0].Name);

            await viewModel.SaveCommand.ExecuteAsync(null);
            Assert.True(viewModel.LastSaveSucceeded);
            WorkspaceDocument reloaded = await store.LoadAsync(document.FullPath);
            WorkspaceProfileDocument savedProfile = Assert.Single(reloaded.Profiles);
            Assert.Equal(profile.Reference, savedProfile.Reference);
            using JsonDocument savedProfileJson = JsonDocument.Parse(savedProfile.Json);
            Assert.Equal(expectedTransport, savedProfileJson.RootElement.GetProperty("transport").GetProperty("plugin").GetString());
            using JsonDocument savedWorkspaceJson = JsonDocument.Parse(reloaded.Json);
            Assert.Equal(profile.Reference, savedWorkspaceJson.RootElement.GetProperty("simulators")[0].GetProperty("profile").GetString());
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>Stages an imported profile as a workspace-owned file and persists it with the workspace on Save.</summary>
    [Fact]
    public async Task ImportSimulatorProfileCopiesIntoWorkspaceOnSave()
    {
        string root = Path.Combine(Path.GetTempPath(), "simukit-import-simulator-profile-tests", Guid.NewGuid().ToString("N"));
        string workspaceRoot = Path.Combine(root, "workspace");
        string sourceRoot = Path.Combine(root, "external");
        Directory.CreateDirectory(workspaceRoot);
        Directory.CreateDirectory(sourceRoot);
        string sourcePath = Path.Combine(sourceRoot, "stripe-terminal.json");
        await File.WriteAllTextAsync(sourcePath, """{"schemaVersion":"1.0","id":"stripe-terminal","name":"Stripe Terminal","enabled":true,"transport":{"plugin":"transport.http","settings":{"host":"127.0.0.1","port":0}},"extension":{"kept":true}}""");
        string existingDestination = Path.Combine(workspaceRoot, "stripe-terminal.json");
        await File.WriteAllTextAsync(existingDestination, "keep this existing workspace file");

        WorkspaceStore store = new();
        WorkspaceDocument document = store.Create(Path.Combine(workspaceRoot, "workspace.json"), "Test") with
        {
            Json = """{"schemaVersion":"1.0","name":"Test","simulators":[],"extension":{"kept":true}}"""
        };
        WorkspaceViewModel viewModel = new(store, null!, null!, new SimulatorDialogsStub(null, sourcePath), null!)
        {
            Document = document,
            WorkspaceJson = document.Json
        };

        try
        {
            await viewModel.ImportSimulatorProfileCommand.ExecuteAsync(null);

            WorkspaceProfileDocument imported = Assert.Single(viewModel.Profiles);
            Assert.Equal("stripe-terminal-2.json", imported.Reference);
            Assert.Equal(Path.Combine(workspaceRoot, imported.Reference), imported.FullPath);
            Assert.False(File.Exists(imported.FullPath));
            Assert.Equal("keep this existing workspace file", await File.ReadAllTextAsync(existingDestination));
            Assert.Contains("Save the workspace", viewModel.Status, StringComparison.Ordinal);
            using (JsonDocument stagedProfile = JsonDocument.Parse(imported.Json))
                Assert.True(stagedProfile.RootElement.GetProperty("extension").GetProperty("kept").GetBoolean());
            using (JsonDocument stagedWorkspace = JsonDocument.Parse(viewModel.WorkspaceJson))
            {
                Assert.Equal(imported.Reference, stagedWorkspace.RootElement.GetProperty("simulators")[0].GetProperty("profile").GetString());
                Assert.True(stagedWorkspace.RootElement.GetProperty("extension").GetProperty("kept").GetBoolean());
            }

            await viewModel.SaveCommand.ExecuteAsync(null);

            Assert.True(viewModel.LastSaveSucceeded);
            Assert.True(File.Exists(imported.FullPath));
            Assert.Equal("keep this existing workspace file", await File.ReadAllTextAsync(existingDestination));
            WorkspaceDocument reloaded = await store.LoadAsync(document.FullPath);
            WorkspaceProfileDocument saved = Assert.Single(reloaded.Profiles);
            using JsonDocument savedProfile = JsonDocument.Parse(saved.Json);
            Assert.Equal("stripe-terminal", savedProfile.RootElement.GetProperty("id").GetString());
            Assert.True(savedProfile.RootElement.GetProperty("extension").GetProperty("kept").GetBoolean());
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>Clones a selected profile as an independent workspace-owned document while preserving extensions.</summary>
    [Fact]
    public async Task CloneSelectedProfileStagesProfileAndReferenceUntilWorkspaceSave()
    {
        string root = Path.Combine(Path.GetTempPath(), $"simukit-clone-profile-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        string workspacePath = Path.Combine(root, "workspace.json");
        string sourcePath = Path.Combine(root, "stripe.json");
        const string sourceJson = """{"schemaVersion":"1.0","id":"stripe","name":"Stripe terminal","enabled":true,"transport":{"plugin":"transport.http","settings":{"host":"127.0.0.1","port":0}},"extension":{"kept":true}}""";
        await File.WriteAllTextAsync(sourcePath, sourceJson);
        WorkspaceProfileDocument source = new("stripe.json", sourcePath, sourceJson);
        WorkspaceStore store = new();
        WorkspaceDocument document = store.Create(workspacePath, "Test") with
        {
            Json = """{"schemaVersion":"1.0","name":"Test","simulators":[{"profile":"stripe.json","enabled":false,"referenceExtension":{"kept":true}}],"extension":{"kept":true}}""",
            Profiles = [source]
        };
        WorkspaceViewModel viewModel = new(store, null!, null!, null!, null!)
        {
            Document = document,
            WorkspaceJson = document.Json
        };
        viewModel.Profiles.Add(source);
        viewModel.SelectedProfile = source;
        try
        {
            Assert.True(viewModel.CanCloneProfile);
            viewModel.CloneSelectedProfileCommand.Execute(null);

            WorkspaceProfileDocument clone = Assert.Single(viewModel.Profiles, profile => profile.Reference == "stripe-copy.json");
            Assert.Equal(Path.Combine(root, clone.Reference), clone.FullPath);
            Assert.False(File.Exists(clone.FullPath));
            Assert.Same(clone, viewModel.SelectedProfile);
            using (JsonDocument clonedProfile = JsonDocument.Parse(clone.Json))
            {
                Assert.Equal("stripe-copy", clonedProfile.RootElement.GetProperty("id").GetString());
                Assert.Equal("Stripe terminal copy", clonedProfile.RootElement.GetProperty("name").GetString());
                Assert.True(clonedProfile.RootElement.GetProperty("extension").GetProperty("kept").GetBoolean());
            }
            using (JsonDocument updatedWorkspace = JsonDocument.Parse(viewModel.WorkspaceJson))
            {
                Assert.Equal(2, updatedWorkspace.RootElement.GetProperty("simulators").GetArrayLength());
                Assert.False(updatedWorkspace.RootElement.GetProperty("simulators")[1].GetProperty("enabled").GetBoolean());
                Assert.True(updatedWorkspace.RootElement.GetProperty("simulators")[1].GetProperty("referenceExtension").GetProperty("kept").GetBoolean());
                Assert.True(updatedWorkspace.RootElement.GetProperty("extension").GetProperty("kept").GetBoolean());
            }
            Assert.Contains("Save the workspace", viewModel.Status, StringComparison.Ordinal);

            await viewModel.SaveCommand.ExecuteAsync(null);
            Assert.True(viewModel.LastSaveSucceeded);
            WorkspaceDocument reloaded = await store.LoadAsync(workspacePath);
            Assert.Equal(2, reloaded.Profiles.Length);
            using JsonDocument savedClone = JsonDocument.Parse(reloaded.Profiles.Single(profile => profile.Reference == clone.Reference).Json);
            Assert.Equal("stripe-copy", savedClone.RootElement.GetProperty("id").GetString());
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, recursive: true); }
    }

    private sealed class SimulatorDialogsStub(StudioNewSimulatorRequest? request, string? profilePath = null) : IStudioDialogs
    {
        public ValueTask<StudioNewSimulatorRequest?> CreateSimulatorProfileAsync(CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return ValueTask.FromResult(request);
        }
        public ValueTask<string?> OpenSimulatorProfileAsync(string? initialDirectory, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return ValueTask.FromResult(profilePath);
        }
        public string? OpenWorkspace(string? initialDirectory) => null;
        public string? SaveWorkspace(string? initialDirectory) => null;
        public string? SelectDirectory(string? initialDirectory) => null;
        public string? OpenSchema(string workspaceRoot) => null;
        public string? SelectPluginDirectory(string? initialDirectory) => null;
        public bool ConfirmPluginTrust(string directory, IReadOnlyList<string> pluginIds) => false;
        public bool ConfirmSerialEndpointAccess(string portName) => false;
        public bool ConfirmDeleteOwnedVirtualPair(string clientPort, string simulatorPort) => false;
        public string? OpenScenario(string workspaceRoot) => null;
    }

    /// <summary>Uses the current bounded runtime trace for the Dashboard event and message metrics.</summary>
    [Fact]
    public void DashboardMetricsComeFromActiveRuntimeSnapshot()
    {
        WorkspaceViewModel viewModel = new(null!, null!, null!, null!, null!);
        viewModel.Profiles.Add(new WorkspaceProfileDocument("cash.json", "cash.json",
            """{"id":"cash-01","name":"Cash Acceptor","transport":{"plugin":"transport.serial"}}"""));
        StudioSimulatorSnapshot Simulator = new("cash-01", "Cash Acceptor", "Enabled", "COM7",
            ImmutableDictionary<string, JsonElement>.Empty, ["InsertBanknote"], []);
        viewModel.Session = new StudioSessionSnapshot(Guid.NewGuid(), "Running", [Simulator],
        [
            new StudioTraceSnapshot(1, DateTimeOffset.UnixEpoch, "cash-01", "StateCommitted", null, 0, null),
            new StudioTraceSnapshot(2, DateTimeOffset.UnixEpoch, "cash-01", "TransportReceived", null, 3, null)
        ], 0);

        StudioDashboardSimulatorViewModel row = Assert.Single(viewModel.DashboardSimulators);
        viewModel.SelectedDashboardSimulator = row;

        Assert.True(row.IsRunning);
        Assert.Equal("Running", row.State);
        Assert.Equal("COM7", row.Endpoint);
        Assert.Equal(1, viewModel.DashboardRunningSimulatorCount);
        Assert.Equal(1, viewModel.DashboardRuntimeEventCount);
        Assert.Equal(1, viewModel.DashboardMessageCount);
        Assert.Equal("Event", viewModel.DashboardTrafficRows[0].DirectionLabel);
        Assert.Equal("RX", viewModel.DashboardTrafficRows[1].DirectionLabel);
        Assert.Equal("TransportReceived · 3 bytes", viewModel.DashboardTrafficRows[1].MetadataSummary);
        Assert.Equal(2, viewModel.ReportTimeline.Count);
        Assert.Equal("1", viewModel.ReportMessageSummary);
        Assert.False(viewModel.ReportHasFailures);
        Assert.True(viewModel.CanOpenLiveTrace);
        Assert.Equal("cash-01", viewModel.SelectedSimulator?.Id);
    }

    /// <summary>Trace filters and display clearing affect only the Studio view of a session snapshot.</summary>
    [Fact]
    public void TraceFiltersAndDisplayClearAreIndependentFromSessionHistory()
    {
        WorkspaceViewModel viewModel = new(null!, null!, null!, null!, null!);
        StudioTraceSnapshot[] trace =
        [
            new(1, DateTimeOffset.UnixEpoch, "cash-01", "TransportReceived", "corr-a", 3, null),
            new(2, DateTimeOffset.UnixEpoch, "cash-01", "TransportSent", "corr-b", 1, null),
            new(3, DateTimeOffset.UnixEpoch, "printer", "StateCommitted", null, 0, "STATE_CHANGED")
        ];
        viewModel.Session = new StudioSessionSnapshot(Guid.NewGuid(), "Running", [], ImmutableArray.CreateRange(trace), 0);

        viewModel.SelectedTrafficDirection = "Receive";
        viewModel.SelectedTrafficSimulator = "cash-01";
        Assert.Equal(1, viewModel.VisibleTrafficCount);
        Assert.Equal("Receive", Assert.Single(viewModel.VisibleTraffic).Direction);

        viewModel.ClearDisplayedTrafficCommand.Execute(null);

        Assert.Empty(viewModel.Traffic);
        Assert.Equal(3, viewModel.Session.Trace.Length);
    }

    /// <summary>Computes report KPIs and selected assertion details from report data.</summary>
    [Fact]
    public void TestSessionSummaryUsesSelectedReportCasesAndTraceCounts()
    {
        WorkspaceViewModel viewModel = new(null!, null!, null!, null!, null!);
        StudioTestReport report = new("1.0", "report-a", "imported-simukit-json", DateTimeOffset.UnixEpoch,
            "Failed", "external", null, [],
            [new("initialize", "Passed", 250, null, null, null, null),
             new("approve payment", "Failed", 1_000, "ASSERT_MISMATCH", "Unexpected status.", "Approved", "Declined")],
            ImmutableDictionary<string, int>.Empty.Add("TransportReceived", 2), 0, 1, 2, null);
        viewModel.TestReports.Add(report);

        viewModel.SelectedTestReport = report;

        Assert.Equal("1 / 2", viewModel.ReportPassSummary);
        Assert.Equal("1 failed or timed out", viewModel.ReportFailureSummary);
        Assert.Equal("1.25 s", viewModel.ReportDurationSummary);
        Assert.Equal("2", viewModel.ReportMessageSummary);
        Assert.True(viewModel.ReportHasFailures);
        Assert.False(viewModel.CanOpenLiveTrace);
        Assert.Equal("initialize", viewModel.SelectedReportCase?.Name);
        viewModel.ReportCaseFilter = "approve";
        Assert.Equal("approve payment", viewModel.SelectedReportCase?.Name);
        Assert.True(viewModel.HasSelectedCaseFailure);
        Assert.Empty(viewModel.ReportTimeline);
    }

    /// <summary>Graphical packet field edits update the portable JSON while retaining adjacent profile and plugin settings.</summary>
    [Fact]
    public void ProtocolDesignerEditsSynchronizeToCanonicalProfileJson()
    {
        WorkspaceViewModel viewModel = new(null!, null!, null!, null!, null!);
        WorkspaceProfileDocument profile = new("packet.json", "packet.json", """
            {"id":"packet-simulator","custom":{"keep":true},"protocol":{"plugin":"protocol.packet","settings":{"vendorOption":"retained","fields":[{"name":"data","offset":0,"type":"ascii","length":3}]}}}
            """);
        viewModel.Profiles.Add(profile);
        viewModel.SelectedProfile = profile;
        viewModel.SelectedProtocolField!.NameValue = "payload";
        viewModel.AddProtocolFieldCommand.Execute(null);

        using JsonDocument document = JsonDocument.Parse(viewModel.ProfileJson);
        JsonElement root = document.RootElement;
        Assert.True(root.GetProperty("custom").GetProperty("keep").GetBoolean());
        Assert.Equal("retained", root.GetProperty("protocol").GetProperty("settings").GetProperty("vendorOption").GetString());
        Assert.Equal(2, root.GetProperty("protocol").GetProperty("settings").GetProperty("fields").GetArrayLength());
        Assert.Equal("payload", root.GetProperty("protocol").GetProperty("settings").GetProperty("fields")[0].GetProperty("name").GetString());
        Assert.Contains("synchronized", viewModel.ProtocolDesignerStatus, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Graphical protocol field condition controls persist the conditional rule as canonical JSON.</summary>
    [Fact]
    public void ProtocolDesignerEditsConditionalTrailingField()
    {
        WorkspaceViewModel viewModel = new(null!, null!, null!, null!, null!);
        WorkspaceProfileDocument profile = new("packet.json", "packet.json", """
            {"protocol":{"plugin":"protocol.packet","settings":{"fields":[{"name":"mode","offset":0,"type":"uint8"},{"name":"extension","offset":1,"type":"uint16"}]}}}
            """);
        viewModel.Profiles.Add(profile);
        viewModel.SelectedProfile = profile;
        viewModel.SelectedProtocolField = viewModel.ProtocolFields[1];
        Assert.Equal(new[] { "mode", "extension" }, viewModel.AvailableProtocolFieldNames);
        viewModel.ProtocolFields[1].ConditionFieldValue = "mode";
        viewModel.ProtocolFields[1].ConditionEqualsText = "1";

        using JsonDocument document = JsonDocument.Parse(viewModel.ProfileJson);
        JsonElement condition = document.RootElement.GetProperty("protocol").GetProperty("settings").GetProperty("fields")[1].GetProperty("when");
        Assert.Equal("mode", condition.GetProperty("field").GetString());
        Assert.Equal(1, condition.GetProperty("equals").GetInt32());
    }

    /// <summary>Composite framing graphical definitions persist control bytes and delegated child-frame settings.</summary>
    [Fact]
    public void ProtocolDesignerEditsCompositeFramingDefinitions()
    {
        WorkspaceViewModel viewModel = new(null!, null!, null!, null!, null!);
        WorkspaceProfileDocument profile = new("composite.json", "composite.json", """
            {"protocol":{"plugin":"protocol.packet","settings":{"fields":[{"name":"data","offset":0,"type":"uint8"}]}},"framing":{"plugin":"framing.composite","settings":{"maximumFrameSize":4096,"outboundFrame":"data","frames":[{"name":"ack","type":"control","bytes":"06"},{"name":"data","type":"frame","adapter":"framing.length-prefix","settings":{"lengthFieldWidth":1,"maximumFrameSize":4096}}]}}}
            """);
        viewModel.Profiles.Add(profile);
        viewModel.SelectedProfile = profile;

        Assert.Equal(2, viewModel.CompositeFrameDefinitions.Count);
        viewModel.CompositeFrameDefinitions[0].BytesHexValue = "15";
        viewModel.CompositeFrameDefinitions[1].StartMarkerHexValue = "AA55";
        viewModel.CompositeFrameDefinitions[1].LengthFieldWidthValue = 2;
        viewModel.CompositeFrameDefinitions[1].LengthByteOrderValue = "littleEndian";
        viewModel.CompositeFrameDefinitions[1].LengthIncludesPrefixValue = true;
        viewModel.CompositeFrameDefinitions[1].ChildMaximumFrameSizeValue = 3072;
        viewModel.CompositeMaximumFrameSize = 8192;

        using JsonDocument document = JsonDocument.Parse(viewModel.ProfileJson);
        JsonElement settings = document.RootElement.GetProperty("framing").GetProperty("settings");
        Assert.Equal(8192, settings.GetProperty("maximumFrameSize").GetInt32());
        Assert.Equal("15", settings.GetProperty("frames")[0].GetProperty("bytes").GetString());
        Assert.Equal("AA55", settings.GetProperty("frames")[1].GetProperty("startMarker").GetString());
        JsonElement childSettings = settings.GetProperty("frames")[1].GetProperty("settings");
        Assert.Equal(2, childSettings.GetProperty("lengthFieldWidth").GetInt32());
        Assert.Equal("littleEndian", childSettings.GetProperty("byteOrder").GetString());
        Assert.True(childSettings.GetProperty("lengthIncludesPrefix").GetBoolean());
        Assert.Equal(3072, childSettings.GetProperty("maximumFrameSize").GetInt32());
        viewModel.CompositeFrameDefinitions[1].AdapterIdValue = "framing.escaped-delimiter";
        viewModel.CompositeFrameDefinitions[1].DelimiterStartByteValue = "A1";
        viewModel.CompositeFrameDefinitions[1].DelimiterEndByteValue = "A2";
        viewModel.CompositeFrameDefinitions[1].DelimiterEscapeByteValue = "A3";
        viewModel.CompositeFrameDefinitions[1].DelimiterEscapeXorValue = 64;
        using JsonDocument escapedProfile = JsonDocument.Parse(viewModel.ProfileJson);
        JsonElement escapedSettings = escapedProfile.RootElement.GetProperty("framing").GetProperty("settings").GetProperty("frames")[1].GetProperty("settings");
        Assert.Equal("A1", escapedSettings.GetProperty("startByte").GetString());
        Assert.Equal("A2", escapedSettings.GetProperty("endByte").GetString());
        Assert.Equal("A3", escapedSettings.GetProperty("escapeByte").GetString());
        Assert.Equal(64, escapedSettings.GetProperty("escapeXor").GetInt32());
        viewModel.CompositeFrameDefinitions[1].AdapterIdValue = "framing.fixed";
        viewModel.CompositeFrameDefinitions[1].FixedFrameLengthValue = 24;
        using JsonDocument fixedProfile = JsonDocument.Parse(viewModel.ProfileJson);
        Assert.Equal(24, fixedProfile.RootElement.GetProperty("framing").GetProperty("settings").GetProperty("frames")[1].GetProperty("settings").GetProperty("frameLength").GetInt32());
        viewModel.CompositeFrameDefinitions[1].AdapterIdValue = "framing.delimiter";
        viewModel.CompositeFrameDefinitions[1].DelimiterStartByteValue = "F2 01";
        viewModel.CompositeFrameDefinitions[1].DelimiterEndByteValue = "03";
        using JsonDocument delimiterProfile = JsonDocument.Parse(viewModel.ProfileJson);
        JsonElement delimiterSettings = delimiterProfile.RootElement.GetProperty("framing").GetProperty("settings").GetProperty("frames")[1].GetProperty("settings");
        Assert.Equal("F201", delimiterSettings.GetProperty("startBytes").GetString());
        Assert.Equal("03", delimiterSettings.GetProperty("endBytes").GetString());
        Assert.Equal("data", settings.GetProperty("outboundFrame").GetString());
    }

    /// <summary>Named layout metadata and field edits remain scoped to the selected packet layout.</summary>
    [Fact]
    public void ProtocolDesignerEditsNamedPacketLayoutsGraphically()
    {
        WorkspaceViewModel viewModel = new(null!, null!, null!, null!, null!);
        WorkspaceProfileDocument profile = new("layouts.json", "layouts.json", """
            {"protocol":{"plugin":"protocol.packet","settings":{"layouts":[
              {"name":"read-request","direction":"request","discriminator":{"field":"command","value":16},"fields":[{"name":"command","offset":0,"type":"uint8"},{"name":"address","offset":1,"type":"uint8"}]},
              {"name":"read-response","direction":"response","discriminator":{"field":"command","value":144},"packetLength":4,"fields":[{"name":"command","offset":0,"type":"uint8"},{"name":"value","offset":1,"type":"uint16","byteOrder":"bigEndian"}],"checksum":{"algorithm":"sum8","offset":3}}
            ]}}}
            """);
        viewModel.Profiles.Add(profile);
        viewModel.SelectedProfile = profile;

        Assert.Equal(2, viewModel.PacketLayouts.Count);
        Assert.Equal("read-request", viewModel.SelectedPacketLayout!.NameValue);
        Assert.Equal("address", viewModel.ProtocolFields[1].NameValue);
        viewModel.SelectedPacketLayout = viewModel.PacketLayouts[1];
        Assert.Equal("value", viewModel.ProtocolFields[1].NameValue);
        Assert.Equal("sum8", viewModel.ProtocolChecksumAlgorithm);
        viewModel.ProtocolFields[1].NameValue = "reading";
        viewModel.SelectedPacketLayout.DiscriminatorValueJsonValue = "145";
        viewModel.ProtocolChecksumAlgorithm = "xor8";
        viewModel.ApplyProtocolChecksumCommand.Execute(null);

        using JsonDocument document = JsonDocument.Parse(viewModel.ProfileJson);
        JsonElement layouts = document.RootElement.GetProperty("protocol").GetProperty("settings").GetProperty("layouts");
        Assert.Equal("address", layouts[0].GetProperty("fields")[1].GetProperty("name").GetString());
        Assert.Equal("reading", layouts[1].GetProperty("fields")[1].GetProperty("name").GetString());
        Assert.Equal(145, layouts[1].GetProperty("discriminator").GetProperty("value").GetInt32());
        Assert.Equal("xor8", layouts[1].GetProperty("checksum").GetProperty("algorithm").GetString());
        viewModel.DeletePacketLayoutCommand.Execute(null);
        Assert.Single(viewModel.PacketLayouts);
        using JsonDocument afterDelete = JsonDocument.Parse(viewModel.ProfileJson);
        Assert.Single(afterDelete.RootElement.GetProperty("protocol").GetProperty("settings").GetProperty("layouts").EnumerateArray());
    }

    /// <summary>Checksum configuration is applied to packet settings while unrelated codec settings survive.</summary>
    [Fact]
    public void ProtocolDesignerAppliesAndRemovesChecksumSettings()
    {
        WorkspaceViewModel viewModel = new(null!, null!, null!, null!, null!);
        WorkspaceProfileDocument profile = new("packet.json", "packet.json", """
            {"protocol":{"plugin":"protocol.packet","settings":{"vendorOption":"kept","fields":[{"name":"data","offset":0,"type":"uint8"}]}}}
            """);
        viewModel.Profiles.Add(profile);
        viewModel.SelectedProfile = profile;
        viewModel.ProtocolChecksumAlgorithm = "crc16-modbus";
        viewModel.ProtocolChecksumOffset = 1;
        viewModel.ProtocolChecksumCoverageStart = 0;
        viewModel.ApplyProtocolChecksumCommand.Execute(null);
        Assert.Collection(viewModel.ProtocolSegments.OrderBy(segment => segment.OffsetValue),
            segment => { Assert.Equal("data", segment.NameValue); Assert.Equal(0, segment.OffsetValue); Assert.False(segment.IsChecksum); },
            segment => { Assert.Equal("Checksum", segment.NameValue); Assert.Equal(1, segment.OffsetValue); Assert.Equal(2, segment.EncodedLength); Assert.True(segment.IsChecksum); });

        using (JsonDocument document = JsonDocument.Parse(viewModel.ProfileJson))
        {
            JsonElement settings = document.RootElement.GetProperty("protocol").GetProperty("settings");
            Assert.Equal("kept", settings.GetProperty("vendorOption").GetString());
            Assert.Equal("crc16-modbus", settings.GetProperty("checksum").GetProperty("algorithm").GetString());
            Assert.Equal(1, settings.GetProperty("checksum").GetProperty("offset").GetInt32());
        }

        viewModel.ProtocolChecksumAlgorithm = "None";
        viewModel.ApplyProtocolChecksumCommand.Execute(null);
        using JsonDocument removed = JsonDocument.Parse(viewModel.ProfileJson);
        JsonElement finalSettings = removed.RootElement.GetProperty("protocol").GetProperty("settings");
        Assert.False(finalSettings.TryGetProperty("checksum", out _));
        Assert.Equal("kept", finalSettings.GetProperty("vendorOption").GetString());
    }

    /// <summary>Packet size includes checksum bytes, new fields append after them, and invalid overlaps are not committed.</summary>
    [Fact]
    public void ProtocolDesignerTracksPacketLengthAndRejectsOverlappingFieldEdits()
    {
        WorkspaceViewModel viewModel = new(null!, null!, null!, null!, null!);
        WorkspaceProfileDocument profile = new("packet.json", "packet.json", """
            {"protocol":{"plugin":"protocol.packet","settings":{"packetLength":2,"fields":[{"name":"data","offset":0,"type":"uint8"}],"checksum":{"algorithm":"sum8","offset":1}}}}
            """);
        viewModel.Profiles.Add(profile);
        viewModel.SelectedProfile = profile;

        Assert.Equal(2, viewModel.ProtocolPacketLength);
        viewModel.AddProtocolFieldCommand.Execute(null);
        Assert.Equal(2, viewModel.ProtocolFields[1].OffsetValue);
        Assert.Equal(3, viewModel.ProtocolPacketLength);
        using (JsonDocument updated = JsonDocument.Parse(viewModel.ProfileJson))
        {
            JsonElement settings = updated.RootElement.GetProperty("protocol").GetProperty("settings");
            Assert.Equal(3, settings.GetProperty("packetLength").GetInt32());
            Assert.Equal(2, settings.GetProperty("fields")[1].GetProperty("offset").GetInt32());
        }

        string validJson = viewModel.ProfileJson;
        viewModel.ProtocolFields[1].OffsetValue = 1;
        Assert.Equal(validJson, viewModel.ProfileJson);
        Assert.Contains("overlap", viewModel.ProtocolDesignerStatus, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Graphical constant and calculated-length field edits synchronize while preserving unknown field properties.</summary>
    [Fact]
    public void ProtocolDesignerSynchronizesConstantAndLengthFieldSources()
    {
        WorkspaceViewModel viewModel = new(null!, null!, null!, null!, null!);
        WorkspaceProfileDocument profile = new("packet.json", "packet.json", """
            {"protocol":{"plugin":"protocol.packet","settings":{"fields":[
              {"name":"start","offset":0,"type":"uint8","source":"constant","constantValue":2,"vendorField":"retain"},
              {"name":"length","offset":1,"type":"uint8","source":"length","lengthOf":"payload"},
              {"name":"payload","offset":2,"type":"bytes","length":3}
            ]}}}
            """);
        viewModel.Profiles.Add(profile);
        viewModel.SelectedProfile = profile;

        Assert.Equal("constant", viewModel.ProtocolFields[0].SourceValue);
        Assert.Equal("length", viewModel.ProtocolFields[1].SourceValue);
        viewModel.ProtocolFields[0].ConstantValueText = "126";
        viewModel.ProtocolFields[1].LengthOfValue = "payload";

        using JsonDocument document = JsonDocument.Parse(viewModel.ProfileJson);
        JsonElement fields = document.RootElement.GetProperty("protocol").GetProperty("settings").GetProperty("fields");
        Assert.Equal(126, fields[0].GetProperty("constantValue").GetInt32());
        Assert.Equal("retain", fields[0].GetProperty("vendorField").GetString());
        Assert.Equal("length", fields[1].GetProperty("source").GetString());
        Assert.Equal("payload", fields[1].GetProperty("lengthOf").GetString());
        string validJson = viewModel.ProfileJson;
        viewModel.ProtocolFields[0].ConstantValueText = "999";
        Assert.Equal(validJson, viewModel.ProfileJson);
        Assert.Contains("not saved", viewModel.ProtocolDesignerStatus, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Invalid custom CRC settings do not overwrite the valid profile JSON.</summary>
    [Fact]
    public void ProtocolDesignerRejectsInvalidCustomChecksumWithoutChangingJson()
    {
        WorkspaceViewModel viewModel = new(null!, null!, null!, null!, null!)
        {
            ProfileJson = """{"protocol":{"plugin":"protocol.packet","settings":{"fields":[{"name":"data","offset":0,"type":"uint8"}]}}}"""
        };
        WorkspaceProfileDocument profile = new("packet.json", "packet.json", viewModel.ProfileJson);
        viewModel.Profiles.Add(profile);
        viewModel.SelectedProfile = profile;
        string validJson = viewModel.ProfileJson;
        viewModel.ProtocolChecksumAlgorithm = "crc";
        viewModel.ProtocolChecksumWidth = 8;
        viewModel.ProtocolChecksumPolynomial = 0x101;

        viewModel.ApplyProtocolChecksumCommand.Execute(null);

        Assert.Equal(validJson, viewModel.ProfileJson);
        Assert.Contains("not applied", viewModel.ProtocolDesignerStatus, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Delimiter framing markers round-trip through their registered schema while invalid HEX is rejected.</summary>
    [Fact]
    public void ProtocolDesignerAppliesDelimiterFramingSettingsAndRejectsInvalidMarkers()
    {
        WorkspaceViewModel viewModel = new(null!, null!, null!, null!, null!);
        WorkspaceProfileDocument profile = new("framed.json", "framed.json", """
            {"framing":{"plugin":"framing.delimiter","settings":{"startBytes":"02","endBytes":"03","maximumFrameSize":1024,"futureSetting":"preserve"}},"vendor":{"keep":true}}
            """);
        viewModel.Profiles.Add(profile);
        viewModel.SelectedProfile = profile;
        viewModel.FramingStartBytes = "aa 55";
        viewModel.FramingEndBytes = "7e";
        viewModel.FramingMaximumFrameSize = 2048;
        viewModel.ApplyDelimiterFramingCommand.Execute(null);

        using (JsonDocument document = JsonDocument.Parse(viewModel.ProfileJson))
        {
            JsonElement root = document.RootElement;
            JsonElement settings = root.GetProperty("framing").GetProperty("settings");
            Assert.Equal("AA55", settings.GetProperty("startBytes").GetString());
            Assert.Equal("7E", settings.GetProperty("endBytes").GetString());
            Assert.Equal(2048, settings.GetProperty("maximumFrameSize").GetInt32());
            Assert.Equal("preserve", settings.GetProperty("futureSetting").GetString());
            Assert.True(root.GetProperty("vendor").GetProperty("keep").GetBoolean());
        }

        string validJson = viewModel.ProfileJson;
        viewModel.FramingStartBytes = "G1";
        viewModel.ApplyDelimiterFramingCommand.Execute(null);
        Assert.Equal(validJson, viewModel.ProfileJson);
        Assert.Contains("not applied", viewModel.ProtocolDesignerStatus, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Length-prefix framing settings round-trip and reject schema-invalid widths without changing JSON.</summary>
    [Fact]
    public void ProtocolDesignerAppliesLengthPrefixFramingSettingsAndRejectsInvalidWidth()
    {
        WorkspaceViewModel viewModel = new(null!, null!, null!, null!, null!);
        WorkspaceProfileDocument profile = new("framed.json", "framed.json", """
            {"framing":{"plugin":"framing.length-prefix","settings":{"lengthFieldOffset":1,"lengthFieldWidth":4,"byteOrder":"littleEndian","lengthIncludesPrefix":true,"maximumFrameSize":4096,"futureSetting":"preserve"}}}
            """);
        viewModel.Profiles.Add(profile);
        viewModel.SelectedProfile = profile;
        Assert.Equal(4, viewModel.FramingLengthFieldWidth);
        Assert.Equal("littleEndian", viewModel.FramingLengthByteOrder);
        Assert.True(viewModel.FramingLengthIncludesPrefix);

        viewModel.FramingLengthFieldOffset = 2;
        viewModel.FramingLengthFieldWidth = 2;
        viewModel.FramingLengthByteOrder = "bigEndian";
        viewModel.FramingLengthIncludesPrefix = false;
        viewModel.FramingLengthMaximumFrameSize = 8192;
        viewModel.ApplyLengthPrefixFramingCommand.Execute(null);

        using (JsonDocument document = JsonDocument.Parse(viewModel.ProfileJson))
        {
            JsonElement settings = document.RootElement.GetProperty("framing").GetProperty("settings");
            Assert.Equal(2, settings.GetProperty("lengthFieldOffset").GetInt32());
            Assert.Equal(2, settings.GetProperty("lengthFieldWidth").GetInt32());
            Assert.Equal("bigEndian", settings.GetProperty("byteOrder").GetString());
            Assert.False(settings.GetProperty("lengthIncludesPrefix").GetBoolean());
            Assert.Equal(8192, settings.GetProperty("maximumFrameSize").GetInt32());
            Assert.Equal("preserve", settings.GetProperty("futureSetting").GetString());
        }

        string validJson = viewModel.ProfileJson;
        viewModel.FramingLengthFieldWidth = 3;
        viewModel.ApplyLengthPrefixFramingCommand.Execute(null);
        Assert.Equal(validJson, viewModel.ProfileJson);
        Assert.Contains("not applied", viewModel.ProtocolDesignerStatus, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Time-gap framing settings round-trip and enforce the registered schema's bounds.</summary>
    [Fact]
    public void ProtocolDesignerAppliesTimeGapFramingSettingsAndRejectsInvalidGap()
    {
        WorkspaceViewModel viewModel = new(null!, null!, null!, null!, null!);
        WorkspaceProfileDocument profile = new("framed.json", "framed.json", """
            {"framing":{"plugin":"framing.time-gap","settings":{"gapMilliseconds":10,"maximumFrameSize":2048,"futureSetting":"preserve"}}}
            """);
        viewModel.Profiles.Add(profile);
        viewModel.SelectedProfile = profile;
        Assert.Equal(10, viewModel.FramingGapMilliseconds);
        Assert.Equal(2048, viewModel.FramingTimeGapMaximumFrameSize);

        viewModel.FramingGapMilliseconds = 25;
        viewModel.FramingTimeGapMaximumFrameSize = 4096;
        viewModel.ApplyTimeGapFramingCommand.Execute(null);
        using (JsonDocument document = JsonDocument.Parse(viewModel.ProfileJson))
        {
            JsonElement settings = document.RootElement.GetProperty("framing").GetProperty("settings");
            Assert.Equal(25, settings.GetProperty("gapMilliseconds").GetInt32());
            Assert.Equal(4096, settings.GetProperty("maximumFrameSize").GetInt32());
            Assert.Equal("preserve", settings.GetProperty("futureSetting").GetString());
        }

        string validJson = viewModel.ProfileJson;
        viewModel.FramingGapMilliseconds = 0;
        viewModel.ApplyTimeGapFramingCommand.Execute(null);
        Assert.Equal(validJson, viewModel.ProfileJson);
        Assert.Contains("not applied", viewModel.ProtocolDesignerStatus, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Fixed-length framing round-trips its exact size and rejects invalid frame lengths.</summary>
    [Fact]
    public void ProtocolDesignerAppliesFixedLengthFramingSettingsAndRejectsInvalidLength()
    {
        WorkspaceViewModel viewModel = new(null!, null!, null!, null!, null!);
        WorkspaceProfileDocument profile = new("framed.json", "framed.json", """
            {"framing":{"plugin":"framing.fixed","settings":{"frameLength":64,"futureSetting":"preserve"}}}
            """);
        viewModel.Profiles.Add(profile);
        viewModel.SelectedProfile = profile;
        Assert.Equal(64, viewModel.FramingFixedLength);

        viewModel.FramingFixedLength = 512;
        viewModel.ApplyFixedLengthFramingCommand.Execute(null);
        using (JsonDocument document = JsonDocument.Parse(viewModel.ProfileJson))
        {
            JsonElement settings = document.RootElement.GetProperty("framing").GetProperty("settings");
            Assert.Equal(512, settings.GetProperty("frameLength").GetInt32());
            Assert.Equal("preserve", settings.GetProperty("futureSetting").GetString());
        }

        string validJson = viewModel.ProfileJson;
        viewModel.FramingFixedLength = 0;
        viewModel.ApplyFixedLengthFramingCommand.Execute(null);
        Assert.Equal(validJson, viewModel.ProfileJson);
        Assert.Contains("not applied", viewModel.ProtocolDesignerStatus, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Escaped-delimiter marker settings round-trip and reject malformed or duplicate bytes.</summary>
    [Fact]
    public void ProtocolDesignerAppliesEscapedDelimiterSettingsAndRejectsInvalidMarkers()
    {
        WorkspaceViewModel viewModel = new(null!, null!, null!, null!, null!);
        WorkspaceProfileDocument profile = new("framed.json", "framed.json", """
            {"framing":{"plugin":"framing.escaped-delimiter","settings":{"startByte":"02","endByte":"03","escapeByte":"10","escapeXor":32,"maximumFrameSize":1024,"futureSetting":"preserve"}}}
            """);
        viewModel.Profiles.Add(profile);
        viewModel.SelectedProfile = profile;
        Assert.Equal("02", viewModel.FramingEscapedStartByte);
        Assert.Equal("03", viewModel.FramingEscapedEndByte);
        Assert.Equal("10", viewModel.FramingEscapeByte);

        viewModel.FramingEscapedStartByte = "aa";
        viewModel.FramingEscapedEndByte = "bb";
        viewModel.FramingEscapeByte = "7e";
        viewModel.FramingEscapeXor = 85;
        viewModel.FramingEscapedMaximumFrameSize = 4096;
        viewModel.ApplyEscapedDelimiterFramingCommand.Execute(null);
        using (JsonDocument document = JsonDocument.Parse(viewModel.ProfileJson))
        {
            JsonElement settings = document.RootElement.GetProperty("framing").GetProperty("settings");
            Assert.Equal("AA", settings.GetProperty("startByte").GetString());
            Assert.Equal("BB", settings.GetProperty("endByte").GetString());
            Assert.Equal("7E", settings.GetProperty("escapeByte").GetString());
            Assert.Equal(85, settings.GetProperty("escapeXor").GetInt32());
            Assert.Equal(4096, settings.GetProperty("maximumFrameSize").GetInt32());
            Assert.Equal("preserve", settings.GetProperty("futureSetting").GetString());
        }

        string validJson = viewModel.ProfileJson;
        viewModel.FramingEscapeByte = "AA";
        viewModel.ApplyEscapedDelimiterFramingCommand.Execute(null);
        Assert.Equal(validJson, viewModel.ProfileJson);
        Assert.Contains("not applied", viewModel.ProtocolDesignerStatus, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Invalid raw JSON does not discard the last valid graphical packet model.</summary>
    [Fact]
    public void InvalidProtocolJsonRetainsLastValidGraphicalFields()
    {
        WorkspaceViewModel viewModel = new(null!, null!, null!, null!, null!);
        viewModel.ProfileJson = """{"protocol":{"plugin":"protocol.packet","settings":{"fields":[{"name":"counter","offset":0,"type":"uint16","byteOrder":"bigEndian"}]}}}""";
        Assert.Single(viewModel.ProtocolFields);

        viewModel.ProfileJson = "{ invalid";

        Assert.Single(viewModel.ProtocolFields);
        Assert.Contains("not refreshed", viewModel.ProtocolDesignerStatus, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Changing a non-packet adapter is explicit and preserves the rest of the profile.</summary>
    [Fact]
    public void ProtocolDesignerRequiresExplicitAdapterChange()
    {
        WorkspaceViewModel viewModel = new(null!, null!, null!, null!, null!);
        WorkspaceProfileDocument profile = new("http.json", "http.json", """
            {"protocol":{"plugin":"protocol.http","settings":{"keep":7}},"rules":[{"id":"status"}]}
            """);
        viewModel.Profiles.Add(profile);
        viewModel.SelectedProfile = profile;

        viewModel.AddProtocolFieldCommand.Execute(null);
        Assert.Equal("protocol.http", viewModel.ProtocolAdapterId);
        Assert.Empty(viewModel.ProtocolFields);

        viewModel.ProtocolAdapterId = "protocol.packet";
        viewModel.AddProtocolFieldCommand.Execute(null);

        using JsonDocument document = JsonDocument.Parse(viewModel.ProfileJson);
        JsonElement root = document.RootElement;
        Assert.Equal("protocol.packet", root.GetProperty("protocol").GetProperty("plugin").GetString());
        Assert.Equal(7, root.GetProperty("protocol").GetProperty("settings").GetProperty("keep").GetInt32());
        Assert.Equal("status", root.GetProperty("rules")[0].GetProperty("id").GetString());
        Assert.Single(root.GetProperty("protocol").GetProperty("settings").GetProperty("fields").EnumerateArray());
    }

    /// <summary>HTTP endpoint settings graphically update only loopback transport fields and preserve other settings.</summary>
    [Fact]
    public void HttpEndpointSettingsSynchronizeAndRejectNonLoopbackAddress()
    {
        WorkspaceViewModel viewModel = new(null!, null!, null!, null!, null!);
        WorkspaceProfileDocument profile = new("http.json", "http.json", """
            {"id":"http-Simulator","transport":{"plugin":"transport.http","settings":{"host":"127.0.0.1","port":0,"maximumRequestBodyBytes":2048}},"rules":[{"id":"keep"}]}
            """);
        viewModel.Profiles.Add(profile);
        viewModel.SelectedProfile = profile;

        Assert.Equal("127.0.0.1", viewModel.HttpBindHost);
        Assert.Equal(0, viewModel.HttpBindPort);
        viewModel.HttpBindHost = "::1";
        viewModel.HttpBindPort = 8123;
        viewModel.ApplyHttpEndpointSettingsCommand.Execute(null);

        using JsonDocument applied = JsonDocument.Parse(viewModel.ProfileJson);
        JsonElement settings = applied.RootElement.GetProperty("transport").GetProperty("settings");
        Assert.Equal("::1", settings.GetProperty("host").GetString());
        Assert.Equal(8123, settings.GetProperty("port").GetInt32());
        Assert.Equal(2048, settings.GetProperty("maximumRequestBodyBytes").GetInt32());
        Assert.Equal("keep", applied.RootElement.GetProperty("rules")[0].GetProperty("id").GetString());

        string previousJson = viewModel.ProfileJson;
        viewModel.HttpBindHost = "0.0.0.0";
        viewModel.ApplyHttpEndpointSettingsCommand.Execute(null);
        Assert.Equal(previousJson, viewModel.ProfileJson);
        Assert.Contains("loopback", viewModel.HttpEndpointSettingsStatus, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Changing the selected HTTP profile follows its own active runtime endpoint.</summary>
    [Fact]
    public void SelectingHttpProfileUpdatesActiveEndpointTarget()
    {
        WorkspaceViewModel viewModel = new(null!, null!, null!, null!, null!);
        WorkspaceProfileDocument first = new("first.json", "first.json", """{"id":"first","transport":{"plugin":"transport.http"}}""");
        WorkspaceProfileDocument second = new("second.json", "second.json", """{"id":"second","transport":{"plugin":"transport.http"}}""");
        viewModel.Profiles.Add(first);
        viewModel.Profiles.Add(second);
        StudioSimulatorSnapshot firstSimulator = new("first", "First", "Running", "http://127.0.0.1:30101/", ImmutableDictionary<string, JsonElement>.Empty, [], []);
        StudioSimulatorSnapshot secondSimulator = new("second", "Second", "Running", "http://127.0.0.1:30202/", ImmutableDictionary<string, JsonElement>.Empty, [], []);
        viewModel.Session = new StudioSessionSnapshot(Guid.NewGuid(), "Running", [firstSimulator, secondSimulator], [], 0);

        viewModel.SelectedProfile = first;
        Assert.Equal("first", viewModel.HttpTestSimulatorId);
        Assert.Equal(firstSimulator.Endpoint, viewModel.HttpEndpoint);

        viewModel.SelectedProfile = second;

        Assert.Equal("second", viewModel.HttpTestSimulatorId);
        Assert.Equal(secondSimulator.Endpoint, viewModel.HttpEndpoint);
        Assert.Equal(secondSimulator.Endpoint, viewModel.HttpEffectiveEndpointPreview);
    }

    /// <summary>Exposes registered adapter encode/decode outcomes through the Protocol Designer commands.</summary>
    [Fact]
    public void ProtocolDesignerCommandsUsePreviewService()
    {
        using DefaultPluginSet plugins = DefaultPluginSet.Create();
        StudioProtocolPreviewService preview = new(plugins.Catalog, TimeProvider.System);
        WorkspaceViewModel viewModel = new(null!, null!, null!, null!, null!, preview)
        {
            ProfileJson = """{"protocol":{"plugin":"protocol.packet","settings":{"fields":[{"name":"value","offset":0,"type":"uint8"}]}}}""",
            ProtocolSampleJson = """{"value":42}"""
        };

        viewModel.EncodeProtocolSampleCommand.Execute(null);
        Assert.Equal("2A", viewModel.ProtocolPreviewHex);
        Assert.Equal("*", viewModel.ProtocolPreviewAscii);
        viewModel.ProtocolSampleHex = "2A";
        viewModel.DecodeProtocolSampleCommand.Execute(null);

        using JsonDocument decoded = JsonDocument.Parse(viewModel.ProtocolPreviewJson);
        Assert.Equal(42, decoded.RootElement.GetProperty("value").GetInt32());
        Assert.Contains("decoded", viewModel.ProtocolPreviewStatus, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Graphical packet field editing preserves sequential offsets and previews the encoded layout.</summary>
    [Fact]
    public void ProtocolDesignerEditsAndPreviewsSequentialOffsets()
    {
        using DefaultPluginSet plugins = DefaultPluginSet.Create();
        StudioProtocolPreviewService preview = new(plugins.Catalog, TimeProvider.System);
        WorkspaceViewModel viewModel = new(null!, null!, null!, null!, null!, preview)
        {
            ProfileJson = """
                {"protocol":{"plugin":"protocol.packet","settings":{"fields":[
                  {"name":"command","offset":0,"type":"uint8"},
                  {"name":"value","offsetMode":"sequential","type":"uint8"}
                ]}}}
                """,
            ProtocolSampleJson = """{"command":16,"value":32}"""
        };

        viewModel.ProtocolFields[1].NameValue = "payload";

        using JsonDocument profile = JsonDocument.Parse(viewModel.ProfileJson);
        JsonElement fields = profile.RootElement.GetProperty("protocol").GetProperty("settings").GetProperty("fields");
        Assert.Equal("sequential", fields[1].GetProperty("offsetMode").GetString());
        Assert.False(fields[1].TryGetProperty("offset", out _));
        viewModel.EncodeProtocolSampleCommand.Execute(null);
        Assert.Equal("1020", viewModel.ProtocolPreviewHex);
    }

    /// <summary>Graphical packet settings preserve payload-sized data and end-relative checksum placement in previews.</summary>
    [Fact]
    public void ProtocolDesignerPreviewsPayloadSizedPacketAndChecksum()
    {
        using DefaultPluginSet plugins = DefaultPluginSet.Create();
        StudioProtocolPreviewService preview = new(plugins.Catalog, TimeProvider.System);
        WorkspaceViewModel viewModel = new(null!, null!, null!, null!, null!, preview)
        {
            ProfileJson = """
                {"protocol":{"plugin":"protocol.packet","settings":{"packetLength":10,"fields":[
                  {"name":"length","offset":0,"type":"uint8","source":"length","lengthOf":"payload"},
                  {"name":"payload","offset":1,"type":"bytes","length":8,"lengthMode":"payload"}
                ],"checksum":{"algorithm":"xor8","offset":0,"offsetMode":"endRelative"}}}}
                """,
            ProtocolSampleJson = """{"payload":"AAEC"}"""
        };

        viewModel.EncodeProtocolSampleCommand.Execute(null);

        Assert.Equal("0300010200", viewModel.ProtocolPreviewHex);
        Assert.Contains("encoded and decoded", viewModel.ProtocolPreviewStatus, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Graphical end-relative field placement derives packetLength when the profile did not declare it.</summary>
    [Fact]
    public void ProtocolDesignerCreatesPacketLengthForEndRelativeField()
    {
        using DefaultPluginSet plugins = DefaultPluginSet.Create();
        StudioProtocolPreviewService preview = new(plugins.Catalog, TimeProvider.System);
        WorkspaceViewModel viewModel = new(null!, null!, null!, null!, null!, preview);
        WorkspaceProfileDocument profileDocument = new("packet.json", "packet.json", """
                {"protocol":{"plugin":"protocol.packet","settings":{"fields":[
                  {"name":"command","offset":0,"type":"uint8"},
                  {"name":"tail","offset":0,"type":"uint8"}
                ]}}}
                """);
        viewModel.Profiles.Add(profileDocument);
        viewModel.SelectedProfile = profileDocument;
        viewModel.ProtocolSampleJson = """{"command":16,"tail":32}""";

        viewModel.ProtocolFields[1].OffsetModeValue = "endRelative";

        using JsonDocument profile = JsonDocument.Parse(viewModel.ProfileJson);
        JsonElement settings = profile.RootElement.GetProperty("protocol").GetProperty("settings");
        Assert.Equal(2, settings.GetProperty("packetLength").GetInt32());
        viewModel.EncodeProtocolSampleCommand.Execute(null);
        Assert.Equal("1020", viewModel.ProtocolPreviewHex);
    }

    /// <summary>Graphical fault definitions use registered strategies and retain unknown portable profile data.</summary>
    [Fact]
    public void FaultDefinitionsSynchronizeWithRegisteredStrategiesAndPreserveUnknownData()
    {
        using DefaultPluginSet plugins = DefaultPluginSet.Create();
        StudioProtocolPreviewService preview = new(plugins.Catalog, TimeProvider.System);
        WorkspaceViewModel viewModel = new(null!, null!, null!, null!, null!, preview);
        WorkspaceProfileDocument profile = new("Simulator.json", "Simulator.json", """
            {"id":"simulator-a","vendorExtension":{"keep":true},"rules":[{"id":"charge"}],"faults":[{"id":"old-fault","enabled":false,"stage":"send","trigger":{"ruleId":"charge","vendorTrigger":9},"action":{"plugin":"fault.delay","settings":{"durationMs":25,"vendorSetting":"keep"},"vendorAction":true},"vendorFault":"keep"}]}
            """);
        viewModel.Profiles.Add(profile);
        viewModel.SelectedProfile = profile;

        StudioFaultDefinitionViewModel existing = Assert.Single(viewModel.FaultDefinitions);
        Assert.Contains(viewModel.AvailableFaultStrategies, descriptor => descriptor.Id == "fault.delay");
        existing.Enabled = true;
        existing.SettingsJson = "{\"durationMs\":50,\"vendorSetting\":\"keep\"}";
        viewModel.AddFaultDefinitionCommand.Execute(null);
        StudioFaultDefinitionViewModel added = viewModel.FaultDefinitions.Single(fault => fault.Id == "fault-1");
        added.Id = "new-corruption";
        added.StrategyId = "fault.corrupt";
        added.RuleId = "charge";
        added.Offset = 1;
        added.Xor = 3;

        using JsonDocument result = JsonDocument.Parse(viewModel.ProfileJson);
        JsonElement root = result.RootElement;
        Assert.True(root.GetProperty("vendorExtension").GetProperty("keep").GetBoolean());
        Assert.Equal(2, root.GetProperty("faults").GetArrayLength());
        JsonElement saved = root.GetProperty("faults")[0];
        Assert.True(saved.GetProperty("enabled").GetBoolean());
        Assert.True(saved.GetProperty("vendorFault").GetString() == "keep");
        Assert.Equal(9, saved.GetProperty("trigger").GetProperty("vendorTrigger").GetInt32());
        Assert.True(saved.GetProperty("action").GetProperty("vendorAction").GetBoolean());
        Assert.Equal("keep", saved.GetProperty("action").GetProperty("settings").GetProperty("vendorSetting").GetString());
        Assert.Equal("fault.corrupt", root.GetProperty("faults")[1].GetProperty("action").GetProperty("plugin").GetString());
        Assert.Equal(1, root.GetProperty("faults")[1].GetProperty("action").GetProperty("settings").GetProperty("offset").GetInt32());
        Assert.Equal(3, root.GetProperty("faults")[1].GetProperty("action").GetProperty("settings").GetProperty("xor").GetInt32());

        string savedJson = viewModel.ProfileJson;
        viewModel.ProfileJson = savedJson;
        Assert.Equal(2, viewModel.FaultDefinitions.Count);
        Assert.Equal("fault.corrupt", viewModel.FaultDefinitions[1].StrategyId);
        Assert.Equal(3, viewModel.FaultDefinitions[1].Xor);
        added = viewModel.FaultDefinitions[1];

        added.RuleId = "missing-rule";
        Assert.Equal(savedJson, viewModel.ProfileJson);
        Assert.Contains("unknown rule", viewModel.Status, StringComparison.OrdinalIgnoreCase);
        added.RuleId = "charge";

        added.Offset = 1_048_577;
        Assert.Contains("invalid", viewModel.Status, StringComparison.OrdinalIgnoreCase);
        added.Offset = 1;
        Assert.Empty(added.SettingsError);

        viewModel.RemoveFaultDefinitionCommand.Execute(added);
        using JsonDocument afterDelete = JsonDocument.Parse(viewModel.ProfileJson);
        Assert.Single(afterDelete.RootElement.GetProperty("faults").EnumerateArray());
    }

    /// <summary>New packet fields begin after the final encoded byte even when prior fields have fixed-width integer types.</summary>
    [Fact]
    public void ProtocolDesignerUsesEncodedFieldWidthsForNewOffsets()
    {
        WorkspaceViewModel viewModel = new(null!, null!, null!, null!, null!);
        WorkspaceProfileDocument profile = new("packet.json", "packet.json", """
            {"id":"packet","protocol":{"plugin":"protocol.packet","settings":{"fields":[{"name":"wide","offset":4,"type":"uint32"}]}}}
            """);
        viewModel.Profiles.Add(profile);
        viewModel.SelectedProfile = profile;

        viewModel.AddProtocolFieldCommand.Execute(null);

        Assert.Equal(8, viewModel.ProtocolFields[1].OffsetValue);
    }

    /// <summary>Graphical rule edits update canonical JSON without losing conditions, actions, or plugin data.</summary>
    [Fact]
    public void RuleDesignerPreservesExistingBehaviorAndSupportsRuleCommands()
    {
        WorkspaceViewModel viewModel = new(null!, null!, null!, null!, null!);
        WorkspaceProfileDocument profile = new("rules.json", "rules.json", """
            {"id":"web","custom":{"keep":true},"rules":[{"id":"health","priority":4,"match":{"method":"GET","path":"/health"},"conditions":[{"state":"Ready","extension":"preserved"}],"actions":[{"type":"setVariable","variable":"checks","value":1,"extension":{"keep":true}}],"response":{"statusCode":200,"body":"ok"}}]}
            """);
        viewModel.Profiles.Add(profile);
        viewModel.SelectedProfile = profile;
        Assert.Single(viewModel.Rules);
        viewModel.SelectedRule!.Conditions[0].Name = "Online";
        viewModel.SelectedRule.Actions[0].Variable = "requests";
        viewModel.SelectedRule!.Id = "health-check";
        viewModel.DuplicateRuleCommand.Execute(null);

        using JsonDocument document = JsonDocument.Parse(viewModel.ProfileJson);
        JsonElement root = document.RootElement;
        Assert.True(root.GetProperty("custom").GetProperty("keep").GetBoolean());
        Assert.Equal(2, root.GetProperty("rules").GetArrayLength());
        Assert.Equal("Online", root.GetProperty("rules")[0].GetProperty("conditions")[0].GetProperty("state").GetString());
        Assert.Equal("preserved", root.GetProperty("rules")[0].GetProperty("conditions")[0].GetProperty("extension").GetString());
        Assert.Equal("setVariable", root.GetProperty("rules")[1].GetProperty("actions")[0].GetProperty("type").GetString());
        Assert.Equal("requests", root.GetProperty("rules")[1].GetProperty("actions")[0].GetProperty("variable").GetString());
        Assert.True(root.GetProperty("rules")[1].GetProperty("actions")[0].GetProperty("extension").GetProperty("keep").GetBoolean());
        Assert.Equal(200, root.GetProperty("rules")[1].GetProperty("response").GetProperty("statusCode").GetInt32());
        Assert.NotEqual(root.GetProperty("rules")[0].GetProperty("id").GetString(), root.GetProperty("rules")[1].GetProperty("id").GetString());

        viewModel.SelectedRule!.ResponseFormat = "binary";
        viewModel.SelectedRule.ResponseEncoding = "hex";
        viewModel.SelectedRule.ResponseValue = "0A 0B";
        viewModel.SelectedRule.ResponseDelayMs = 50;
        viewModel.SelectedRule.ApplyFraming = false;
        using JsonDocument binaryProfile = JsonDocument.Parse(viewModel.ProfileJson);
        JsonElement response = binaryProfile.RootElement.GetProperty("rules")[1].GetProperty("response");
        Assert.Equal("hex", response.GetProperty("encoding").GetString());
        Assert.Equal("0A 0B", response.GetProperty("value").GetString());
        Assert.Equal(50, response.GetProperty("delayMs").GetInt32());
        Assert.False(response.GetProperty("applyFraming").GetBoolean());
    }

    /// <summary>State diagram, variable, and event edits synchronize to portable behavior JSON and preserve extensions.</summary>
    [Fact]
    public void StateEventDesignerSynchronizesGraphAndPreservesProfileFields()
    {
        WorkspaceViewModel viewModel = new(null!, null!, null!, null!, null!);
        WorkspaceProfileDocument profile = new("behavior.json", "behavior.json", """
            {"id":"counter","behavior":{"plugin":"behavior.generic","initialState":"Ready","states":["Ready","Done"],"variables":{"count":0},"extension":true},"rules":[{"id":"finish","match":{"type":"ascii","value":"done"},"conditions":[{"state":"Ready"}],"transitionTo":"Done"},{"id":"unrestricted","match":{"type":"ascii","value":"any"},"transitionTo":"Ready"}],"events":[{"id":"Reset","requiredState":"Ready","parameters":{},"actions":[{"type":"setState","value":"Done"}],"extension":"keep"}]}
            """);
        viewModel.Profiles.Add(profile);
        viewModel.SelectedProfile = profile;

        Assert.Equal("15111065706836454659", viewModel.BehaviorRandomSeed);
        viewModel.BehaviorRandomSeed = "42";
        using (JsonDocument seededProfile = JsonDocument.Parse(viewModel.ProfileJson))
            Assert.Equal(42UL, seededProfile.RootElement.GetProperty("behavior").GetProperty("randomSeed").GetUInt64());
        string lastValidSeededProfile = viewModel.ProfileJson;
        viewModel.BehaviorRandomSeed = "-1";
        Assert.Contains("unsigned integer", viewModel.BehaviorDesignerStatus, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(lastValidSeededProfile, viewModel.ProfileJson);
        viewModel.BehaviorRandomSeed = "15111065706836454659";
        Assert.Equal(2, viewModel.BehaviorStates.Count);
        Assert.Single(viewModel.BehaviorVariables);
        Assert.Single(viewModel.SimulatorEvents);
        Assert.Equal(4, viewModel.StateTransitions.Count);
        viewModel.SelectedBehaviorState!.Name = "Idle";
        viewModel.AddBehaviorVariableCommand.Execute(null);
        viewModel.AddStateTransitionCommand.Execute(null);
        Assert.True(viewModel.SimulatorEvents.Count == 2, viewModel.BehaviorDesignerStatus);

        using JsonDocument document = JsonDocument.Parse(viewModel.ProfileJson);
        JsonElement root = document.RootElement;
        Assert.Equal("Idle", root.GetProperty("behavior").GetProperty("states")[0].GetString());
        Assert.Equal("Idle", root.GetProperty("behavior").GetProperty("initialState").GetString());
        Assert.True(root.GetProperty("behavior").GetProperty("extension").GetBoolean());
        Assert.Equal("Idle", root.GetProperty("rules")[0].GetProperty("conditions")[0].GetProperty("state").GetString());
        Assert.Equal("Idle", root.GetProperty("events")[0].GetProperty("requiredState").GetString());
        Assert.Equal("keep", root.GetProperty("events")[0].GetProperty("extension").GetString());
        Assert.True(root.GetProperty("events").GetArrayLength() == 2, viewModel.BehaviorDesignerStatus + Environment.NewLine + viewModel.ProfileJson);
        Assert.Equal("integer", viewModel.BehaviorVariables[1].DataType);
        Assert.Contains("synchronized", viewModel.BehaviorDesignerStatus, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Graphical profile metadata edits synchronize safely into the canonical profile JSON draft.</summary>
    [Fact]
    public void ProfileMetadataEditorSynchronizesNameDescriptionAndEnabledState()
    {
        WorkspaceViewModel viewModel = new(null!, null!, null!, null!, null!);
        WorkspaceProfileDocument profile = new("metadata.json", "metadata.json", """
            {"id":"metadata","name":"Original","enabled":true,"extension":{"kept":true}}
            """);
        viewModel.Profiles.Add(profile);
        viewModel.SelectedProfile = profile;

        Assert.Equal("Original", viewModel.SelectedProfileName);
        Assert.Empty(viewModel.SelectedProfileDescription);
        Assert.True(viewModel.SelectedProfileEnabled);
        viewModel.SelectedProfileName = "Updated name";
        viewModel.SelectedProfileDescription = "Editable description";
        viewModel.SelectedProfileEnabled = false;

        using JsonDocument updated = JsonDocument.Parse(viewModel.ProfileJson);
        Assert.Equal("Updated name", updated.RootElement.GetProperty("name").GetString());
        Assert.Equal("Editable description", updated.RootElement.GetProperty("description").GetString());
        Assert.False(updated.RootElement.GetProperty("enabled").GetBoolean());
        Assert.True(updated.RootElement.GetProperty("extension").GetProperty("kept").GetBoolean());
        Assert.Equal(viewModel.ProfileJson, viewModel.SelectedProfile!.Json);

        string lastValidJson = viewModel.ProfileJson;
        viewModel.SelectedProfileName = "  ";
        Assert.Equal(lastValidJson, viewModel.ProfileJson);
        Assert.Contains("Profile name", viewModel.Status, StringComparison.Ordinal);
        viewModel.SelectedProfileName = "Updated name";
        viewModel.SelectedProfile = null;
        Assert.Equal("No profile selected", viewModel.SelectedProfileName);
        Assert.Empty(viewModel.SelectedProfileDescription);
        Assert.True(viewModel.SelectedProfileEnabled);
    }

    /// <summary>Applying a physical port updates only the selected serial profile settings.</summary>
    [Fact]
    public void ApplyingPhysicalPortPreservesOtherProfileConfiguration()
    {
        WorkspaceViewModel viewModel = new(null!, null!, null!, null!, null!);
        WorkspaceProfileDocument profile = new("serial.json", "serial.json", """
            {"id":"serial-Simulator","transport":{"plugin":"transport.serial","settings":{"baudRate":19200,"readTimeoutMs":150,"writeTimeoutMs":250,"dtrEnable":true,"rtsEnable":false,"readBufferSize":2048,"maximumWriteBytes":8192,"queueCapacity":32,"customSetting":"preserve"}},"extension":true}
            """);
        viewModel.Profiles.Add(profile);
        viewModel.SelectedProfile = profile;
        Assert.Equal(150, viewModel.SerialReadTimeoutMilliseconds);
        Assert.Equal(250, viewModel.SerialWriteTimeoutMilliseconds);
        Assert.True(viewModel.SerialDtrEnabled);
        Assert.Equal("Disabled", viewModel.SerialRtsMode);
        Assert.Equal(2048, viewModel.SerialReadBufferSize);
        Assert.Equal(8192, viewModel.SerialMaximumWriteBytes);
        Assert.Equal(32, viewModel.SerialQueueCapacity);
        viewModel.SelectedSerialPort = "COM42";
        viewModel.SerialBaudRate = 38400;
        viewModel.SerialReadTimeoutMilliseconds = 300;
        viewModel.SerialWriteTimeoutMilliseconds = 400;
        viewModel.SerialDtrEnabled = false;
        viewModel.SerialRtsMode = "Auto";
        viewModel.SerialReadBufferSize = 4096;
        viewModel.SerialMaximumWriteBytes = 16384;
        viewModel.SerialQueueCapacity = 128;

        viewModel.UseSelectedSerialPortCommand.Execute(null);

        using JsonDocument result = JsonDocument.Parse(viewModel.ProfileJson);
        JsonElement settings = result.RootElement.GetProperty("transport").GetProperty("settings");
        Assert.Equal("physical", settings.GetProperty("portMode").GetString());
        Assert.Equal("COM42", settings.GetProperty("portName").GetString());
        Assert.Equal(38400, settings.GetProperty("baudRate").GetInt32());
        Assert.Equal(300, settings.GetProperty("readTimeoutMs").GetInt32());
        Assert.Equal(400, settings.GetProperty("writeTimeoutMs").GetInt32());
        Assert.False(settings.GetProperty("dtrEnable").GetBoolean());
        Assert.False(settings.TryGetProperty("rtsEnable", out _));
        Assert.Equal(4096, settings.GetProperty("readBufferSize").GetInt32());
        Assert.Equal(16384, settings.GetProperty("maximumWriteBytes").GetInt32());
        Assert.Equal(128, settings.GetProperty("queueCapacity").GetInt32());
        Assert.Equal("preserve", settings.GetProperty("customSetting").GetString());
        Assert.True(result.RootElement.GetProperty("extension").GetBoolean());
    }

    /// <summary>Rejects out-of-range graphical serial timeout values without changing profile JSON.</summary>
    [Fact]
    public void ApplyingInvalidSerialTimeoutPreservesProfileJson()
    {
        WorkspaceViewModel viewModel = new(null!, null!, null!, null!, null!);
        WorkspaceProfileDocument profile = new("serial.json", "serial.json", """
            {"id":"serial-Simulator","transport":{"plugin":"transport.serial","settings":{"portMode":"virtual","readTimeoutMs":100}}}
            """);
        viewModel.Profiles.Add(profile);
        viewModel.SelectedProfile = profile;
        string originalJson = viewModel.ProfileJson;
        viewModel.SerialReadTimeoutMilliseconds = 600001;

        viewModel.ApplySerialSettingsCommand.Execute(null);

        Assert.Equal(originalJson, viewModel.ProfileJson);
        Assert.Contains("600,000 milliseconds", viewModel.SerialDiagnosticsStatus, StringComparison.Ordinal);
    }

    /// <summary>Clearing profile selection removes fault rows without treating the empty editor draft as malformed JSON.</summary>
    [Fact]
    public void ClearingSelectedProfileDoesNotReportFaultJsonError()
    {
        WorkspaceViewModel viewModel = new(null!, null!, null!, null!, null!);
        WorkspaceProfileDocument profile = new("profile.json", "profile.json", """{"id":"Simulator","faults":[]}""");
        viewModel.Profiles.Add(profile);
        viewModel.SelectedProfile = profile;

        viewModel.SelectedProfile = null;

        Assert.Empty(viewModel.FaultDefinitions);
        Assert.DoesNotContain("Fault definitions were not reloaded", viewModel.Status, StringComparison.Ordinal);
    }

    /// <summary>Rejects an RTS line value that conflicts with a handshake controlling RTS.</summary>
    [Fact]
    public void ApplyingRtsLineWithRtsHandshakePreservesProfileJson()
    {
        WorkspaceViewModel viewModel = new(null!, null!, null!, null!, null!);
        WorkspaceProfileDocument profile = new("serial.json", "serial.json", """
            {"id":"serial-Simulator","transport":{"plugin":"transport.serial","settings":{"portMode":"virtual","handshake":"None"}}}
            """);
        viewModel.Profiles.Add(profile);
        viewModel.SelectedProfile = profile;
        string originalJson = viewModel.ProfileJson;
        viewModel.SerialHandshake = "RequestToSend";
        viewModel.SerialRtsMode = "Enabled";

        viewModel.ApplySerialSettingsCommand.Execute(null);

        Assert.Equal(originalJson, viewModel.ProfileJson);
        Assert.Contains("handshake controls RTS", viewModel.SerialDiagnosticsStatus, StringComparison.Ordinal);
    }
}
