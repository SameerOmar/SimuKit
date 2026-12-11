// -----------------------------------------------------------------------
//  <copyright file="App.xaml.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Collections.Immutable;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using SimuKit.Abstractions.Plugins;
using SimuKit.Configuration;
using SimuKit.Studio.Core;
using SimuKit.Studio.ViewModels;

namespace SimuKit.Studio;

/// <summary>Windows WPF composition root for the framework-independent Studio services and view models.</summary>
public partial class App : System.Windows.Application
{
    private IHost? _host;

    /// <inheritdoc />
    protected override async void OnStartup(System.Windows.StartupEventArgs e)
    {
        base.OnStartup(e);
        _host = Host.CreateDefaultBuilder().ConfigureServices(services =>
        {
            services.AddSingleton<StudioPluginManagerService>(provider => new StudioPluginManagerService(
                () => provider.GetRequiredService<IStudioSimulationController>().GetSnapshot() is null));
            services.AddSingleton<IStudioPluginManager>(provider => provider.GetRequiredService<StudioPluginManagerService>());
            services.AddSingleton<IExtensionResolver>(provider => provider.GetRequiredService<StudioPluginManagerService>().Resolver);
            services.AddSingleton<WorkspaceStore>();
            services.AddSingleton<IStudioDialogs, WpfStudioDialogs>();
            services.AddSingleton<IStudioDispatcher, WpfStudioDispatcher>();
            services.AddSingleton<IStudioPublisher, StudioPublisher>();
            services.AddSingleton<TimeProvider>(TimeProvider.System);
            services.AddSingleton<IReadOnlyDictionary<Uri, JsonElement>>(_ => LoadSettingsSchemas());
            services.AddSingleton<SimulationConfigurationLoader>();
            services.AddSingleton<WorkspaceValidator>();
            services.AddSingleton<IStudioSimulationController, StudioSimulationController>();
            services.AddSingleton<StudioProtocolPreviewService>();
            services.AddSingleton<IStudioSerialDiagnosticsService, StudioSerialDiagnosticsService>();
            services.AddSingleton<StudioVirtualPortManagerService>();
            services.AddSingleton<StudioHttpRequestService>();
            services.AddSingleton<StudioReportService>();
            services.AddSingleton<StudioTraceExportService>();
            services.AddSingleton<WorkspaceViewModel>();
            services.AddSingleton<PluginManagerViewModel>();
            services.AddSingleton<ProviderManagerViewModel>();
            services.AddSingleton<ScenarioViewModel>();
            services.AddSingleton<PublisherViewModel>();
            services.AddSingleton<StudioShellViewModel>();
        }).Build();
        await _host.StartAsync().ConfigureAwait(true);
        MainWindow window = new(_host.Services.GetRequiredService<StudioShellViewModel>());
        MainWindow = window;
        window.Show();
        string demo = Path.Combine(AppContext.BaseDirectory, "profiles", "server-demo.json");
        if (File.Exists(demo)) await window.ViewModel.Workspace.LoadAsync(demo).ConfigureAwait(true);
    }

    /// <inheritdoc />
    protected override async void OnExit(System.Windows.ExitEventArgs e)
    {
        if (_host is not null)
        {
            await _host.StopAsync().ConfigureAwait(true);
            if (_host is IAsyncDisposable asyncHost) await asyncHost.DisposeAsync().ConfigureAwait(true);
            else _host.Dispose();
        }
        base.OnExit(e);
    }

    private static IReadOnlyDictionary<Uri, JsonElement> LoadSettingsSchemas()
    {
        ImmutableDictionary<Uri, JsonElement>.Builder schemas = ImmutableDictionary.CreateBuilder<Uri, JsonElement>();
        string root = Path.Combine(AppContext.BaseDirectory, "schemas");
        if (!Directory.Exists(root)) return schemas.ToImmutable();
        foreach (string path in Directory.EnumerateFiles(root, "*-settings.schema.json", SearchOption.TopDirectoryOnly))
        {
            using JsonDocument schema = JsonDocument.Parse(File.ReadAllText(path));
            if (schema.RootElement.TryGetProperty("$id", out JsonElement id) && Uri.TryCreate(id.GetString(), UriKind.Absolute, out Uri? uri))
                schemas[uri] = schema.RootElement.Clone();
        }
        return schemas.ToImmutable();
    }
}
