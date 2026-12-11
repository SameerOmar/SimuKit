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

        viewModel.SetProfileJson("{\"id\":\"device-a\",\"custom\":{\"flag\":true}}");

        using JsonDocument profile = JsonDocument.Parse(viewModel.ProfileJson);
        Assert.Equal("device-a", profile.RootElement.GetProperty("id").GetString());
        Assert.True(profile.RootElement.GetProperty("custom").GetProperty("flag").GetBoolean());
    }

    /// <summary>Updates one profile property without dropping other fields.</summary>
    [Fact]
    public void SetProfilePropertyRetainsOtherFields()
    {
        WorkspaceViewModel viewModel = new(null!, null!, null!, null!, null!);
        viewModel.ProfileJson = "{\"id\":\"device-a\",\"enabled\":false}";
        using JsonDocument replacement = JsonDocument.Parse("true");

        viewModel.SetProfileProperty("enabled", replacement.RootElement);

        using JsonDocument profile = JsonDocument.Parse(viewModel.ProfileJson);
        Assert.Equal("device-a", profile.RootElement.GetProperty("id").GetString());
        Assert.True(profile.RootElement.GetProperty("enabled").GetBoolean());
    }

    /// <summary>Shows configured profiles as stopped dashboard inventory before a runtime starts.</summary>
    [Fact]
    public void DashboardBuildsOfflineDeviceRowsFromProfiles()
    {
        WorkspaceViewModel viewModel = new(null!, null!, null!, null!, null!);
        WorkspaceProfileDocument profile = new("cash.json", "cash.json",
            """{"id":"cash-01","name":"Cash Acceptor","enabled":true,"transport":{"plugin":"transport.serial"}}""");
        viewModel.Profiles.Add(profile);

        StudioDashboardDeviceViewModel row = Assert.Single(viewModel.DashboardDevices);
        viewModel.SelectedDashboardDevice = row;

        Assert.Equal("cash-01", row.Id);
        Assert.Equal("Cash Acceptor", row.Name);
        Assert.Equal("Serial", row.Transport);
        Assert.Equal("Not allocated", row.Endpoint);
        Assert.Equal("Stopped", row.State);
        Assert.Equal(0, viewModel.DashboardRunningDeviceCount);
        Assert.Same(profile, viewModel.SelectedProfile);
    }

    /// <summary>Uses the current bounded runtime trace for the Dashboard event and message metrics.</summary>
    [Fact]
    public void DashboardMetricsComeFromActiveRuntimeSnapshot()
    {
        WorkspaceViewModel viewModel = new(null!, null!, null!, null!, null!);
        viewModel.Profiles.Add(new WorkspaceProfileDocument("cash.json", "cash.json",
            """{"id":"cash-01","name":"Cash Acceptor","transport":{"plugin":"transport.serial"}}"""));
        StudioDeviceSnapshot device = new("cash-01", "Cash Acceptor", "Enabled", "COM7",
            ImmutableDictionary<string, JsonElement>.Empty, ["InsertBanknote"], []);
        viewModel.Session = new StudioSessionSnapshot(Guid.NewGuid(), "Running", [device],
        [
            new StudioTraceSnapshot(1, DateTimeOffset.UnixEpoch, "cash-01", "StateCommitted", null, 0, null),
            new StudioTraceSnapshot(2, DateTimeOffset.UnixEpoch, "cash-01", "TransportReceived", null, 3, null)
        ], 0);

        StudioDashboardDeviceViewModel row = Assert.Single(viewModel.DashboardDevices);
        viewModel.SelectedDashboardDevice = row;

        Assert.True(row.IsRunning);
        Assert.Equal("Running", row.State);
        Assert.Equal("COM7", row.Endpoint);
        Assert.Equal(1, viewModel.DashboardRunningDeviceCount);
        Assert.Equal(1, viewModel.DashboardRuntimeEventCount);
        Assert.Equal(1, viewModel.DashboardMessageCount);
        Assert.Equal(2, viewModel.ReportTimeline.Count);
        Assert.Equal("1", viewModel.ReportMessageSummary);
        Assert.False(viewModel.ReportHasFailures);
        Assert.True(viewModel.CanOpenLiveTrace);
        Assert.Equal("cash-01", viewModel.SelectedDevice?.Id);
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
        viewModel.SelectedTrafficDevice = "cash-01";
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
            {"id":"packet-device","custom":{"keep":true},"protocol":{"plugin":"protocol.packet","settings":{"vendorOption":"retained","fields":[{"name":"data","offset":0,"type":"ascii","length":3}]}}}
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
            {"id":"http-device","transport":{"plugin":"transport.http","settings":{"host":"127.0.0.1","port":0,"maximumRequestBodyBytes":2048}},"rules":[{"id":"keep"}]}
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

    /// <summary>Graphical fault definitions use registered strategies and retain unknown portable profile data.</summary>
    [Fact]
    public void FaultDefinitionsSynchronizeWithRegisteredStrategiesAndPreserveUnknownData()
    {
        using DefaultPluginSet plugins = DefaultPluginSet.Create();
        StudioProtocolPreviewService preview = new(plugins.Catalog, TimeProvider.System);
        WorkspaceViewModel viewModel = new(null!, null!, null!, null!, null!, preview);
        WorkspaceProfileDocument profile = new("device.json", "device.json", """
            {"id":"device-a","vendorExtension":{"keep":true},"rules":[{"id":"charge"}],"faults":[{"id":"old-fault","enabled":false,"stage":"send","trigger":{"ruleId":"charge","vendorTrigger":9},"action":{"plugin":"fault.delay","settings":{"durationMs":25,"vendorSetting":"keep"},"vendorAction":true},"vendorFault":"keep"}]}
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

        Assert.Equal(2, viewModel.BehaviorStates.Count);
        Assert.Single(viewModel.BehaviorVariables);
        Assert.Single(viewModel.DeviceEvents);
        Assert.Equal(4, viewModel.StateTransitions.Count);
        viewModel.SelectedBehaviorState!.Name = "Idle";
        viewModel.AddBehaviorVariableCommand.Execute(null);
        viewModel.AddStateTransitionCommand.Execute(null);
        Assert.True(viewModel.DeviceEvents.Count == 2, viewModel.BehaviorDesignerStatus);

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

    /// <summary>Applying a physical port updates only the selected serial profile settings.</summary>
    [Fact]
    public void ApplyingPhysicalPortPreservesOtherProfileConfiguration()
    {
        WorkspaceViewModel viewModel = new(null!, null!, null!, null!, null!);
        WorkspaceProfileDocument profile = new("serial.json", "serial.json", """
            {"id":"serial-device","transport":{"plugin":"transport.serial","settings":{"baudRate":19200,"customSetting":"preserve"}},"extension":true}
            """);
        viewModel.Profiles.Add(profile);
        viewModel.SelectedProfile = profile;
        viewModel.SelectedSerialPort = "COM42";
        viewModel.SerialBaudRate = 38400;

        viewModel.UseSelectedSerialPortCommand.Execute(null);

        using JsonDocument result = JsonDocument.Parse(viewModel.ProfileJson);
        JsonElement settings = result.RootElement.GetProperty("transport").GetProperty("settings");
        Assert.Equal("physical", settings.GetProperty("portMode").GetString());
        Assert.Equal("COM42", settings.GetProperty("portName").GetString());
        Assert.Equal(38400, settings.GetProperty("baudRate").GetInt32());
        Assert.Equal("preserve", settings.GetProperty("customSetting").GetString());
        Assert.True(result.RootElement.GetProperty("extension").GetBoolean());
    }
}
