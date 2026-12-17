// -----------------------------------------------------------------------
//  <copyright file="ArchitectureBoundaryTests.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Text.Json;
using System.Xml.Linq;
using Xunit;

namespace SimuKit.ArchitectureTests;

/// <summary>Guards the initial project dependency boundaries.</summary>
public sealed class ArchitectureBoundaryTests
{
    private static readonly string RepositoryRoot = FindRepositoryRoot();

    /// <summary>Confirms the engine references only the canonical portable contracts.</summary>
    [Fact]
    public void EngineTargetsPortableDotNetAndReferencesOnlyAbstractions()
    {
        XDocument project = LoadProject("src/Core/SimuKit.Engine/SimuKit.Engine.csproj");
        Dictionary<string, string> properties = LoadProject("Directory.Build.props").Root!.Elements("PropertyGroup").SelectMany(group => group.Elements())
            .ToDictionary(element => element.Name.LocalName, element => element.Value, StringComparer.OrdinalIgnoreCase);

        Assert.Equal("net10.0", properties["TargetFramework"]);
        Assert.DoesNotContain(project.Descendants(), element => element.Name.LocalName == "TargetFramework");
        string[] references = project.Descendants("ProjectReference")
            .Select(element => element.Attribute("Include")?.Value ?? throw new InvalidOperationException("Project reference has no Include."))
            .ToArray();
        Assert.Equal(["../SimuKit.Abstractions/SimuKit.Abstractions.csproj"], references);
        Assert.DoesNotContain(project.Descendants(), element =>
            element.Name.LocalName == "PackageReference" &&
            (element.Attribute("Include")?.Value.Contains("Windows", StringComparison.OrdinalIgnoreCase) ?? false));
    }

    /// <summary>Confirms the public contracts have no framework or plugin dependencies.</summary>
    [Fact]
    public void AbstractionsHaveNoProjectOrPackageReferences()
    {
        XDocument project = LoadProject("src/Core/SimuKit.Abstractions/SimuKit.Abstractions.csproj");

        Assert.Empty(project.Descendants("ProjectReference"));
        Assert.Empty(project.Descendants("PackageReference"));
        Assert.DoesNotContain(project.Descendants(), element =>
            element.Name.LocalName is "UseWPF" or "TargetFramework" ||
            element.Name.LocalName == "PackageReference");
    }

    /// <summary>Confirms PluginHost depends only on canonical contracts and the BCL.</summary>
    [Fact]
    public void PluginHostReferencesOnlyAbstractions()
    {
        XDocument project = LoadProject("src/Core/SimuKit.PluginHost/SimuKit.PluginHost.csproj");
        string[] references = project.Descendants("ProjectReference")
            .Select(element => element.Attribute("Include")?.Value ?? throw new InvalidOperationException("Project reference has no Include."))
            .ToArray();

        Assert.Equal(["../SimuKit.Abstractions/SimuKit.Abstractions.csproj"], references);
        Assert.Empty(project.Descendants("PackageReference"));
        Assert.DoesNotContain(project.Descendants(), element => element.Name.LocalName == "UseWPF");
    }

    /// <summary>Confirms the independent sample plugin consumes only the public contract assembly.</summary>
    [Fact]
    public void SamplePluginReferencesOnlyAbstractions()
    {
        XDocument project = LoadProject("samples/SimuKit.SamplePlugin/SimuKit.SamplePlugin.csproj");
        string[] references = project.Descendants("ProjectReference")
            .Select(element => element.Attribute("Include")?.Value ?? throw new InvalidOperationException("Project reference has no Include."))
            .ToArray();

        Assert.Equal(["../../src/Core/SimuKit.Abstractions/SimuKit.Abstractions.csproj"], references);
        Assert.Empty(project.Descendants("PackageReference"));
        Assert.DoesNotContain(project.Descendants(), element => element.Name.LocalName == "UseWPF");
    }

    /// <summary>Confirms the CLI is an explicit composition root and has no WPF reference.</summary>
    [Fact]
    public void CliIsCompositionRootWithoutWpfDependency()
    {
        XDocument project = LoadProject("src/Apps/SimuKit.Cli/SimuKit.Cli.csproj");
        string[] references = project.Descendants("ProjectReference")
            .Select(element => element.Attribute("Include")?.Value ?? throw new InvalidOperationException("Project reference has no Include."))
            .ToArray();

        Assert.Contains("../../Composition/SimuKit.Defaults/SimuKit.Defaults.csproj", references);
        Assert.Contains("../../Core/SimuKit.Engine/SimuKit.Engine.csproj", references);
        Assert.DoesNotContain(references, reference => reference.Contains("Studio", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(project.Descendants(), element => element.Name.LocalName == "UseWPF");
    }

    /// <summary>Confirms server wire contracts remain BCL-only and the remote client has no server or WPF dependency.</summary>
    [Fact]
    public void ServerContractsAndClientRemainFrameworkIndependent()
    {
        XDocument contracts = LoadProject("src/Apps/SimuKit.Server.Contracts/SimuKit.Server.Contracts.csproj");
        XDocument client = LoadProject("src/Apps/SimuKit.Server.Client/SimuKit.Server.Client.csproj");

        Assert.Empty(contracts.Descendants("ProjectReference"));
        Assert.Empty(contracts.Descendants("PackageReference"));
        string[] clientReferences = client.Descendants("ProjectReference")
            .Select(element => element.Attribute("Include")?.Value ?? throw new InvalidOperationException("Project reference has no Include."))
            .ToArray();
        Assert.Equal(["../SimuKit.Server.Contracts/SimuKit.Server.Contracts.csproj"], clientReferences);
        Assert.Empty(client.Descendants("PackageReference"));
        Assert.DoesNotContain(client.Descendants(), element => element.Name.LocalName is "UseWPF" or "FrameworkReference");
    }

    /// <summary>Confirms the ASP.NET server is a headless composition root over existing runtime APIs.</summary>
    [Fact]
    public void ServerIsHeadlessCompositionRoot()
    {
        XDocument project = LoadProject("src/Apps/SimuKit.Server/SimuKit.Server.csproj");
        string[] references = project.Descendants("ProjectReference")
            .Select(element => element.Attribute("Include")?.Value ?? throw new InvalidOperationException("Project reference has no Include."))
            .ToArray();

        Assert.Contains("../../Composition/SimuKit.Defaults/SimuKit.Defaults.csproj", references);
        Assert.Contains("../../Core/SimuKit.Engine/SimuKit.Engine.csproj", references);
        Assert.DoesNotContain(references, reference => reference.Contains("Studio", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(project.Descendants(), element => element.Name.LocalName == "UseWPF");
    }

    /// <summary>Confirms Configuration depends only on contracts and its schema validator.</summary>
    [Fact]
    public void ConfigurationReferencesOnlyAbstractionsAndJsonSchemaValidator()
    {
        XDocument project = LoadProject("src/Core/SimuKit.Configuration/SimuKit.Configuration.csproj");
        string[] projectReferences = project.Descendants("ProjectReference")
            .Select(element => element.Attribute("Include")?.Value ?? throw new InvalidOperationException("Project reference has no Include."))
            .ToArray();
        string[] packageReferences = project.Descendants("PackageReference")
            .Select(element => element.Attribute("Include")?.Value ?? throw new InvalidOperationException("Package reference has no Include."))
            .ToArray();

        Assert.Equal(["../SimuKit.Abstractions/SimuKit.Abstractions.csproj"], projectReferences);
        Assert.Equal(["JsonSchema.Net"], packageReferences);
        Assert.DoesNotContain(project.Descendants(), element => element.Name.LocalName == "UseWPF");
    }

    /// <summary>Confirms the generic behavior plugin depends only on the canonical contracts.</summary>
    [Fact]
    public void GenericBehaviorPluginReferencesOnlyAbstractions()
    {
        XDocument project = LoadProject("src/Plugins/SimuKit.Behavior.Generic/SimuKit.Behavior.Generic.csproj");
        string[] references = project.Descendants("ProjectReference")
            .Select(element => element.Attribute("Include")?.Value ?? throw new InvalidOperationException("Project reference has no Include."))
            .ToArray();

        Assert.Equal(["../../Core/SimuKit.Abstractions/SimuKit.Abstractions.csproj"], references);
        Assert.Equal(["Jint"], project.Descendants("PackageReference")
            .Select(element => element.Attribute("Include")?.Value ?? throw new InvalidOperationException("Package reference has no Include."))
            .ToArray());
        Assert.DoesNotContain(project.Descendants(), element => element.Name.LocalName == "UseWPF");
    }

    /// <summary>Confirms reference codec/framer and memory transport plugins depend only on contracts.</summary>
    [Fact]
    public void ReferencePluginsHaveNoEngineOrUiDependency()
    {
        foreach (string? path in new[]
        {
            "src/Plugins/SimuKit.Reference/SimuKit.Reference.csproj",
            "src/Plugins/SimuKit.Transport.InMemory/SimuKit.Transport.InMemory.csproj"
        })
        {
            XDocument project = LoadProject(path);
            string[] references = project.Descendants("ProjectReference")
                .Select(element => element.Attribute("Include")?.Value ?? throw new InvalidOperationException("Project reference has no Include."))
                .ToArray();
            Assert.Equal(["../../Core/SimuKit.Abstractions/SimuKit.Abstractions.csproj"], references);
            Assert.Empty(project.Descendants("PackageReference"));
            Assert.DoesNotContain(project.Descendants(), element => element.Name.LocalName == "UseWPF");
        }
    }

    /// <summary>Confirms serial depends on portable contracts and System.IO.Ports, never a concrete provider.</summary>
    [Fact]
    public void SerialTransportResolvesProvidersOnlyThroughTheContract()
    {
        XDocument project = LoadProject("src/Plugins/SimuKit.Transport.Serial/SimuKit.Transport.Serial.csproj");
        Assert.Equal(["../../Core/SimuKit.Abstractions/SimuKit.Abstractions.csproj"], project.Descendants("ProjectReference").Select(e => e.Attribute("Include")!.Value));
        Assert.Equal(["System.IO.Ports"], project.Descendants("PackageReference").Select(e => e.Attribute("Include")!.Value));
        Assert.DoesNotContain(project.Descendants("ProjectReference"), e => e.Attribute("Include")!.Value.Contains("Virtual", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Confirms the serial settings schema is valid JSON and matches the extension descriptor's local schema URI.</summary>
    [Fact]
    public void SerialSettingsSchemaMatchesTheTransportDescriptor()
    {
        using JsonDocument schema = JsonDocument.Parse(File.ReadAllText(Path.Combine(RepositoryRoot, "schemas/transport-serial-settings.schema.json")));
        Assert.Equal("urn:simukit:settings:transport-serial:v1", schema.RootElement.GetProperty("$id").GetString());
        Assert.Equal("object", schema.RootElement.GetProperty("type").GetString());
        Assert.True(schema.RootElement.GetProperty("properties").TryGetProperty("baudRate", out _));
    }

    /// <summary>Confirms virtual-port providers remain optional portable plugins, isolated from Engine and concrete transports.</summary>
    [Fact]
    public void VirtualPortProvidersReferenceOnlyContractsAndSystemSerialApi()
    {
        XDocument project = LoadProject("src/Plugins/SimuKit.VirtualPort.Providers/SimuKit.VirtualPort.Providers.csproj");
        Assert.Equal(["../../Core/SimuKit.Abstractions/SimuKit.Abstractions.csproj"], project.Descendants("ProjectReference").Select(e => e.Attribute("Include")!.Value));
        Assert.Equal(["System.IO.Ports"], project.Descendants("PackageReference").Select(e => e.Attribute("Include")!.Value));
        Assert.DoesNotContain(project.Descendants("ProjectReference"), e => e.Attribute("Include")!.Value.Contains("Engine", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Checks all shipped provider settings fixtures are valid JSON with stable local schema identifiers.</summary>
    [Fact]
    public void VirtualPortProviderSchemasHaveStableIdentifiers()
    {
        Dictionary<string, string> expected = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["virtualport-existing-settings.schema.json"] = "urn:simukit:settings:virtualport-existing:v1",
            ["virtualport-serialloom-settings.schema.json"] = "urn:simukit:settings:virtualport-serialloom:v1",
            ["virtualport-socat-settings.schema.json"] = "urn:simukit:settings:virtualport-socat:v1"
        };
        foreach ((string? file, string? id) in expected)
        {
            using JsonDocument schema = JsonDocument.Parse(File.ReadAllText(Path.Combine(RepositoryRoot, "schemas", file)));
            Assert.Equal(id, schema.RootElement.GetProperty("$id").GetString());
        }
    }

    /// <summary>Confirms HTTP server dependencies are isolated to the transport plugin and shipped schemas match plugin IDs.</summary>
    [Fact]
    public void HttpPluginDependenciesAndSchemasStayAtThePluginBoundary()
    {
        XDocument transport = LoadProject("src/Plugins/SimuKit.Transport.Http/SimuKit.Transport.Http.csproj");
        Assert.Equal(["../../Core/SimuKit.Abstractions/SimuKit.Abstractions.csproj"], transport.Descendants("ProjectReference").Select(element => element.Attribute("Include")!.Value));
        Assert.Equal(["Microsoft.AspNetCore.App"], transport.Descendants("FrameworkReference").Select(element => element.Attribute("Include")!.Value));
        XDocument protocol = LoadProject("src/Plugins/SimuKit.Protocol.Http/SimuKit.Protocol.Http.csproj");
        Assert.Equal(["../../Core/SimuKit.Abstractions/SimuKit.Abstractions.csproj"], protocol.Descendants("ProjectReference").Select(element => element.Attribute("Include")!.Value));
        Assert.Empty(protocol.Descendants("FrameworkReference"));

        foreach ((string? file, string? id) in new[]
        {
            ("transport-http-settings.schema.json", "urn:simukit:settings:transport-http:v1"),
            ("protocol-http-settings.schema.json", "urn:simukit:settings:protocol-http:v1")
        })
        {
            using JsonDocument schema = JsonDocument.Parse(File.ReadAllText(Path.Combine(RepositoryRoot, "schemas", file)));
            Assert.Equal(id, schema.RootElement.GetProperty("$id").GetString());
        }
    }

    /// <summary>Confirms network implementations stay in one plugin and schemas match registered IDs.</summary>
    [Fact]
    public void NetworkTransportsStayAtThePluginBoundary()
    {
        XDocument network = LoadProject("src/Plugins/SimuKit.Transport.Network/SimuKit.Transport.Network.csproj");
        Assert.Equal(["../../Core/SimuKit.Abstractions/SimuKit.Abstractions.csproj"], network.Descendants("ProjectReference").Select(element => element.Attribute("Include")!.Value));
        Assert.Equal(["Microsoft.AspNetCore.App"], network.Descendants("FrameworkReference").Select(element => element.Attribute("Include")!.Value));

        foreach ((string file, string id) in new[]
        {
            ("transport-tcp-settings.schema.json", "urn:simukit:settings:transport-tcp:v1"),
            ("transport-udp-settings.schema.json", "urn:simukit:settings:transport-udp:v1"),
            ("transport-websocket-settings.schema.json", "urn:simukit:settings:transport-websocket:v1")
        })
        {
            using JsonDocument schema = JsonDocument.Parse(File.ReadAllText(Path.Combine(RepositoryRoot, "schemas", file)));
            Assert.Equal(id, schema.RootElement.GetProperty("$id").GetString());
            Assert.Equal("https://json-schema.org/draft/2020-12/schema", schema.RootElement.GetProperty("$schema").GetString());
        }

        XDocument engine = LoadProject("src/Core/SimuKit.Engine/SimuKit.Engine.csproj");
        Assert.DoesNotContain(engine.Descendants("ProjectReference"), element => element.Attribute("Include")!.Value.Contains("Network", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Confirms P10 framing and packet schema documents have stable local identifiers.</summary>
    [Fact]
    public void ConfigurableProtocolAndFramingSchemasHaveStableIdentifiers()
    {
        Dictionary<string, string> expected = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["protocol-packet-settings.schema.json"] = "urn:simukit:settings:protocol-packet-settings:v1",
            ["framing-length-prefix-settings.schema.json"] = "urn:simukit:settings:framing-length-prefix-settings:v1",
            ["framing-time-gap-settings.schema.json"] = "urn:simukit:settings:framing-time-gap-settings:v1",
            ["framing-escaped-delimiter-settings.schema.json"] = "urn:simukit:settings:framing-escaped-delimiter-settings:v1"
        };
        foreach ((string? file, string? id) in expected)
        {
            using JsonDocument schema = JsonDocument.Parse(File.ReadAllText(Path.Combine(RepositoryRoot, "schemas", file)));
            Assert.Equal(id, schema.RootElement.GetProperty("$id").GetString());
            Assert.Equal("https://json-schema.org/draft/2020-12/schema", schema.RootElement.GetProperty("$schema").GetString());
        }
    }

    /// <summary>Confirms concrete extensions are combined only by the composition package.</summary>
    [Fact]
    public void DefaultCompositionDoesNotReferenceEngineOrStudio()
    {
        XDocument project = LoadProject("src/Composition/SimuKit.Defaults/SimuKit.Defaults.csproj");
        Assert.DoesNotContain(project.Descendants("ProjectReference"), element =>
            element.Attribute("Include")?.Value.Contains("SimuKit.Engine", StringComparison.OrdinalIgnoreCase) == true ||
            element.Attribute("Include")?.Value.Contains("Studio", StringComparison.OrdinalIgnoreCase) == true);
        Assert.DoesNotContain(project.Descendants(), element => element.Name.LocalName == "UseWPF");
    }

    /// <summary>Confirms the external consumer compiles against only the public contract assembly.</summary>
    [Fact]
    public void ExternalConsumerReferencesOnlyAbstractions()
    {
        XDocument project = LoadProject("tests/ContractConsumer/SimuKit.ExternalContractConsumer.csproj");
        string[] references = project.Descendants("ProjectReference")
            .Select(element => element.Attribute("Include")?.Value ?? throw new InvalidOperationException("Project reference has no Include."))
            .ToArray();

        Assert.Equal(["../../src/Core/SimuKit.Abstractions/SimuKit.Abstractions.csproj"], references);
        Assert.Empty(project.Descendants("PackageReference"));
    }

    /// <summary>Confirms Avalonia is portable and WPF remains isolated to the preserved migration reference.</summary>
    [Fact]
    public void StudioTargetsPortableFrameworkAndWpfRemainsIsolated()
    {
        XDocument project = LoadProject("src/Apps/SimuKit.Studio/SimuKit.Studio.csproj");
        Dictionary<string, string> properties = project.Root!.Elements("PropertyGroup").SelectMany(group => group.Elements())
            .ToDictionary(element => element.Name.LocalName, element => element.Value, StringComparer.OrdinalIgnoreCase);

        Assert.Equal("net10.0", properties["TargetFramework"]);
        Assert.DoesNotContain(project.Descendants(), element => element.Name.LocalName is "UseWPF" or "UseWindowsForms");

        string[] wpfProjects = Directory.EnumerateFiles(RepositoryRoot, "*.csproj", SearchOption.AllDirectories)
            .Where(path => !Path.GetRelativePath(RepositoryRoot, path).StartsWith($"design{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase))
            .Where(path => XDocument.Load(path).Descendants().Any(element =>
                element.Name.LocalName == "UseWPF" && bool.TryParse(element.Value, out bool enabled) && enabled))
            .Select(Path.GetFullPath)
            .ToArray();

        Assert.Equal([Path.GetFullPath(Path.Combine(RepositoryRoot, "src/Apps/SimuKit.Studio.Wpf.Reference/SimuKit.Studio.Wpf.Reference.csproj"))], wpfProjects);
        string solution = File.ReadAllText(Path.Combine(RepositoryRoot, "SimuKit.sln"));
        Assert.DoesNotContain("SimuKit-Studio.Mockup.csproj", solution, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("SimuKit.Studio.csproj", solution, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Confirms desktop framework references stay in the presentation layer.</summary>
    [Fact]
    public void AvaloniaReferencesDoNotLeakIntoCoreRuntimeOrTestingProjects()
    {
        string[] portableProjects = Directory.EnumerateFiles(RepositoryRoot, "*.csproj", SearchOption.AllDirectories)
            .Where(path => path.Contains($"{Path.DirectorySeparatorChar}Core{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase) ||
                path.Contains($"{Path.DirectorySeparatorChar}Plugins{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase) ||
                path.Contains($"{Path.DirectorySeparatorChar}SDK{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase) ||
                path.Contains($"{Path.DirectorySeparatorChar}Features{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase))
            .ToArray();

        foreach (string path in portableProjects)
        {
            XDocument project = XDocument.Load(path);
            Assert.DoesNotContain(project.Descendants(), element => element.Name.LocalName == "PackageReference" &&
                element.Attribute("Include")?.Value.StartsWith("Avalonia", StringComparison.OrdinalIgnoreCase) == true);
        }
    }

    /// <summary>Confirms Studio services and view models stay portable and plugin-independent.</summary>
    [Fact]
    public void StudioCoreAndViewModelsHaveNoWpfOrConcretePluginReferences()
    {
        foreach (string path in new[] { "src/Apps/SimuKit.Studio.Core/SimuKit.Studio.Core.csproj", "src/Apps/SimuKit.Studio.ViewModels/SimuKit.Studio.ViewModels.csproj" })
        {
            XDocument project = LoadProject(path);
            Assert.DoesNotContain(project.Descendants(), element => element.Name.LocalName is "UseWPF" or "FrameworkReference");
            Assert.DoesNotContain(project.Descendants("ProjectReference"), element =>
            {
                string include = element.Attribute("Include")?.Value ?? string.Empty;
                return include.Contains("Plugins/SimuKit.", StringComparison.OrdinalIgnoreCase) || include.Contains("SimuKit.Defaults", StringComparison.OrdinalIgnoreCase);
            });
        }
    }

    /// <summary>Confirms the preserved WPF reference composition registers canonical validation dependencies.</summary>
    [Fact]
    public void StudioCompositionRegistersConfigurationLoaderForWorkspaceValidation()
    {
        string app = File.ReadAllText(Path.Combine(RepositoryRoot, "src/Apps/SimuKit.Studio.Wpf.Reference/App.xaml.cs"));

        Assert.Contains("services.AddSingleton<SimulationConfigurationLoader>();", app, StringComparison.Ordinal);
        Assert.Contains("services.AddSingleton<WorkspaceValidator>();", app, StringComparison.Ordinal);
    }

    /// <summary>Confirms the Studio shell exposes keyboard and UI automation affordances.</summary>
    [Fact]
    public void StudioShellDeclaresKeyboardShortcutsAndAccessibleNames()
    {
        string xaml = File.ReadAllText(Path.Combine(RepositoryRoot, "src/Apps/SimuKit.Studio.Wpf.Reference/MainWindow.xaml"));
        string plugins = File.ReadAllText(Path.Combine(RepositoryRoot, "src/Apps/SimuKit.Studio.Wpf.Reference/Views/PluginsView.xaml"));
        Assert.Contains("Modifiers=\"Control\"", xaml, StringComparison.Ordinal);
        Assert.Contains("AutomationProperties.Name", xaml, StringComparison.Ordinal);
        Assert.Contains("PasswordBox", plugins, StringComparison.Ordinal);
    }

    /// <summary>Confirms read-only Studio report and endpoint fields do not use a TwoWay binding.</summary>
    [Fact]
    public void StudioReadOnlyTextFieldsUseOneWayBindings()
    {
        string reports = File.ReadAllText(Path.Combine(RepositoryRoot, "src/Apps/SimuKit.Studio.Wpf.Reference/Views/TestSessionsView.xaml"));
        string dashboard = File.ReadAllText(Path.Combine(RepositoryRoot, "src/Apps/SimuKit.Studio.Wpf.Reference/Views/DashboardView.xaml"));

        Assert.Contains("Binding Workspace.ReportJson, Mode=OneWay", reports, StringComparison.Ordinal);
        Assert.Contains("Binding=\"{Binding Endpoint}\"", dashboard, StringComparison.Ordinal);
        Assert.Contains("IsReadOnly=\"True\"", dashboard, StringComparison.Ordinal);
    }

    /// <summary>Confirms the dashboard is the initial dark shell and displays live workspace snapshots.</summary>
    [Fact]
    public void StudioDashboardUsesLiveWorkspaceData()
    {
        string xaml = File.ReadAllText(Path.Combine(RepositoryRoot, "src/Apps/SimuKit.Studio.Wpf.Reference/MainWindow.xaml"));
        string dashboard = File.ReadAllText(Path.Combine(RepositoryRoot, "src/Apps/SimuKit.Studio.Wpf.Reference/Views/DashboardView.xaml"));
        string workspace = File.ReadAllText(Path.Combine(RepositoryRoot, "src/Apps/SimuKit.Studio.ViewModels/WorkspaceViewModel.cs"));
        string shell = File.ReadAllText(Path.Combine(RepositoryRoot, "src/Apps/SimuKit.Studio.ViewModels/StudioShellViewModel.cs"));
        string app = File.ReadAllText(Path.Combine(RepositoryRoot, "src/Apps/SimuKit.Studio.Wpf.Reference/App.xaml"));

        Assert.Contains("Background=\"#111923\"", xaml, StringComparison.Ordinal);
        Assert.Contains("WindowStyle=\"None\"", xaml, StringComparison.Ordinal);
        Assert.Contains("studioViews:DashboardView", xaml, StringComparison.Ordinal);
        Assert.Contains("Source=\"Resources/StudioTheme.xaml\"", app, StringComparison.Ordinal);
        Assert.Contains("ItemsSource=\"{Binding Workspace.DashboardSimulators}\"", dashboard, StringComparison.Ordinal);
        Assert.Contains("DashboardRunningSimulatorCount", workspace, StringComparison.Ordinal);
        Assert.Contains("DashboardRuntimeEventCount", workspace, StringComparison.Ordinal);
        Assert.Contains("ItemsSource=\"{Binding Workspace.VisibleTraffic}\"", dashboard, StringComparison.Ordinal);
        Assert.Contains("Communication monitor", dashboard, StringComparison.Ordinal);
        Assert.Contains("Workspace.TriggerEventCommand", dashboard, StringComparison.Ordinal);
        Assert.Contains("Workspace.ToggleFaultCommand", dashboard, StringComparison.Ordinal);
        Assert.DoesNotContain("Cash Acceptor", dashboard, StringComparison.Ordinal);
        Assert.DoesNotContain("COM10", dashboard, StringComparison.Ordinal);
        Assert.Contains("SelectedModule = Modules.First(module => module.Id == \"dashboard\")", shell, StringComparison.Ordinal);
    }

    /// <summary>Confirms every supplied non-dashboard design screen resolves to one production route.</summary>
    [Fact]
    public void StudioReferenceScreensResolveToProductionViews()
    {
        string xaml = File.ReadAllText(Path.Combine(RepositoryRoot, "src/Apps/SimuKit.Studio.Wpf.Reference/MainWindow.xaml"));
        (string View, string Route)[] routes =
        [
            ("SimulatorsView", "simulator-editor"), ("ProfilesView", "workspace"), ("SerialEditorView", "serial"),
            ("HttpEditorView", "http"), ("ProtocolDesignerView", "protocol"), ("RulesView", "rules"),
            ("StatesEventsView", "states"), ("LiveControlsView", "events"), ("FaultInjectionView", "faults"),
            ("ScenariosView", "scenarios"), ("PluginsView", "plugins"), ("VirtualPortsView", "ports"),
            ("TestSessionsView", "reports"), ("LogsTracesView", "traffic"), ("SettingsView", "settings")
        ];

        foreach ((string view, string route) in routes)
        {
            string viewPath = Path.Combine(RepositoryRoot, "src/Apps/SimuKit.Studio.Wpf.Reference/Views", $"{view}.xaml");
            Assert.True(File.Exists(viewPath), $"Missing production view {view}.");
            Assert.Contains($"studioViews:{view} Grid.Row=\"1\"", xaml, StringComparison.Ordinal);
            Assert.Contains($"ConverterParameter={route}", xaml, StringComparison.Ordinal);
        }

        Assert.DoesNotContain("Cash Acceptor", File.ReadAllText(Path.Combine(RepositoryRoot, "src/Apps/SimuKit.Studio.Wpf.Reference/Views/SimulatorsView.xaml")), StringComparison.Ordinal);
        Assert.DoesNotContain("COM10", File.ReadAllText(Path.Combine(RepositoryRoot, "src/Apps/SimuKit.Studio.Wpf.Reference/Views/SerialEditorView.xaml")), StringComparison.Ordinal);
    }

    /// <summary>Confirms cross-platform builds include the canonical Studio desktop and exclude the WPF reference.</summary>
    [Fact]
    public void HeadlessSolutionFilterIncludesCanonicalStudioAndExcludesWpfReference()
    {
        using JsonDocument filter = JsonDocument.Parse(File.ReadAllText(Path.Combine(RepositoryRoot, "SimuKit.Headless.slnf")));
        string[] projects = filter.RootElement.GetProperty("solution").GetProperty("projects")
            .EnumerateArray().Select(element => element.GetString()!).ToArray();

        Assert.Contains("src\\Core\\SimuKit.Engine\\SimuKit.Engine.csproj", projects);
        Assert.Contains("src\\Apps\\SimuKit.Studio\\SimuKit.Studio.csproj", projects);
        Assert.Contains("tests\\Unit\\SimuKit.Studio.Desktop.Tests\\SimuKit.Studio.Desktop.Tests.csproj", projects);
        Assert.DoesNotContain("src\\Apps\\SimuKit.Studio.Wpf.Reference\\SimuKit.Studio.Wpf.Reference.csproj", projects);
    }

    /// <summary>Ensures the core testing SDK uses public portable APIs and does not reference concrete plugins or WPF.</summary>
    [Fact]
    public void TestingSdkKeepsFrameworkAndCompositionAdaptersSeparate()
    {
        XDocument testing = LoadProject("src/SDK/SimuKit.Testing/SimuKit.Testing.csproj");
        Assert.Equal(
            ["../../Core/SimuKit.Abstractions/SimuKit.Abstractions.csproj", "../../Core/SimuKit.Configuration/SimuKit.Configuration.csproj", "../../Core/SimuKit.Engine/SimuKit.Engine.csproj"],
            testing.Descendants("ProjectReference").Select(element => element.Attribute("Include")!.Value).Order(StringComparer.Ordinal));
        Assert.Empty(testing.Descendants("PackageReference"));
        Assert.DoesNotContain(testing.Descendants(), element => element.Name.LocalName == "UseWPF");

        XDocument xunit = LoadProject("src/SDK/SimuKit.Testing.Xunit/SimuKit.Testing.Xunit.csproj");
        Assert.Equal(["../SimuKit.Testing/SimuKit.Testing.csproj"], xunit.Descendants("ProjectReference").Select(element => element.Attribute("Include")!.Value));
        Assert.Equal(["xunit"], xunit.Descendants("PackageReference").Select(element => element.Attribute("Include")!.Value));

        XDocument defaults = LoadProject("src/SDK/SimuKit.Testing.Defaults/SimuKit.Testing.Defaults.csproj");
        Assert.Contains(defaults.Descendants("ProjectReference"), element => element.Attribute("Include")!.Value.Contains("SimuKit.Defaults", StringComparison.Ordinal));
        Assert.Contains(defaults.Descendants("EmbeddedResource"), element => element.Attribute("Include")!.Value.Contains("settings.schema.json", StringComparison.Ordinal));
    }

    /// <summary>Confirms scenarios compose through the public Testing SDK and the versioned schema is local.</summary>
    [Fact]
    public void ScenarioFeatureUsesTestingSdkWithoutEngineOrPluginReferences()
    {
        XDocument scenarios = LoadProject("src/Features/SimuKit.Scenarios/SimuKit.Scenarios.csproj");
        Assert.Equal(["../../SDK/SimuKit.Testing/SimuKit.Testing.csproj"], scenarios.Descendants("ProjectReference").Select(element => element.Attribute("Include")!.Value));
        Assert.Empty(scenarios.Descendants("FrameworkReference"));
        Assert.DoesNotContain(scenarios.Descendants(), element => element.Name.LocalName == "UseWPF");

        using JsonDocument schema = JsonDocument.Parse(File.ReadAllText(Path.Combine(RepositoryRoot, "schemas/scenario.schema.json")));
        Assert.Equal("urn:simukit:scenario:v1", schema.RootElement.GetProperty("$id").GetString());
        Assert.Equal("https://json-schema.org/draft/2020-12/schema", schema.RootElement.GetProperty("$schema").GetString());
        using JsonDocument fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(RepositoryRoot, "profiles/scenarios/cash-payment.json")));
        Assert.Equal("1.0", fixture.RootElement.GetProperty("schemaVersion").GetString());
    }

    /// <summary>Confirms recording remains a framework-independent feature and its JSONL schema is valid.</summary>
    [Fact]
    public void RecordingFeatureDependsOnlyOnAbstractionsAndHasVersionedSchema()
    {
        XDocument recording = LoadProject("src/Features/SimuKit.Recording/SimuKit.Recording.csproj");
        string[] references = recording.Descendants("ProjectReference").Select(element => element.Attribute("Include")!.Value).ToArray();
        Assert.Equal(["../../Core/SimuKit.Abstractions/SimuKit.Abstractions.csproj"], references);
        Assert.Empty(recording.Descendants("PackageReference"));
        using JsonDocument schema = JsonDocument.Parse(File.ReadAllText(Path.Combine(RepositoryRoot, "schemas/recording.schema.json")));
        Assert.Equal("https://json-schema.org/draft/2020-12/schema", schema.RootElement.GetProperty("$schema").GetString());
        Assert.Equal("https://simukit.dev/schemas/recording.schema.json", schema.RootElement.GetProperty("$id").GetString());
    }

    private static XDocument LoadProject(string relativePath)
    {
        return XDocument.Load(Path.Combine(RepositoryRoot, relativePath.Replace('/', Path.DirectorySeparatorChar)));
    }

    private static string FindRepositoryRoot()
    {
        DirectoryInfo? directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "SimuKit.sln")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new DirectoryNotFoundException("Could not locate SimuKit.sln.");
    }
}
