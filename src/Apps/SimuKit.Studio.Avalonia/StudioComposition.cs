using System.Collections.Immutable;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SimuKit.Abstractions.Plugins;
using SimuKit.Configuration;
using SimuKit.Studio.Core;
using SimuKit.Studio.Avalonia.Contracts;
using SimuKit.Studio.Extensions;
using SimuKit.Studio.Hosting;
using SimuKit.Studio.ViewModels;
using SimuKit.UI.Avalonia.Controls;

namespace SimuKit.Studio.Avalonia;

/// <summary>Builds the shared Studio service graph for the Avalonia application and headless UI tests.</summary>
public static class StudioComposition
{
    /// <summary>Creates the production Studio host with real runtime services and Avalonia UI adapters.</summary>
    public static IHost CreateHost() => CreateHost(new StudioUserSettingsService());

    /// <summary>Creates a production host using a preloaded per-user settings store.</summary>
    public static IHost CreateHost(IStudioUserSettingsService settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (!Enum.TryParse(settings.Current.LoggingLevel, ignoreCase: true, out LogLevel minimumLevel))
            minimumLevel = LogLevel.Information;
        return Host.CreateDefaultBuilder().ConfigureLogging(logging => logging.SetMinimumLevel(minimumLevel))
            .ConfigureServices((context, services) =>
            {
                RegisterEditorServices(services, CreateEditorExtensionOptions(context.Configuration));
                RegisterApplicationServices(services, settings);
            }).Build();
    }

    /// <summary>Creates the Studio host with the supplied explicit editor companion trust policy.</summary>
    public static IHost CreateHost(AvaloniaStudioEditorExtensionLoadOptions editorExtensions) =>
        Host.CreateDefaultBuilder().ConfigureServices(services =>
        {
            RegisterEditorServices(services, editorExtensions);
            RegisterApplicationServices(services, new StudioUserSettingsService());
        }).Build();

    private static void RegisterEditorServices(IServiceCollection services, AvaloniaStudioEditorExtensionLoadOptions options)
    {
        services.AddSingleton<AvaloniaStudioEditorExtensionHost>(_ => new AvaloniaStudioEditorExtensionHost(options));
        services.AddSingleton<IHostedService>(provider => provider.GetRequiredService<AvaloniaStudioEditorExtensionHost>());
        services.AddSingleton<AvaloniaStudioEditorExtensionSet>(provider => provider.GetRequiredService<AvaloniaStudioEditorExtensionHost>().Extensions ??
            throw new InvalidOperationException("Editor companions are available after the Studio host starts."));
        services.AddSingleton<IStudioEditorContribution, BuiltInSerialEditorContribution>();
        services.AddSingleton<StudioEditorCatalog>(provider => new StudioEditorCatalog(
            provider.GetServices<IStudioEditorContribution>().Concat(provider.GetRequiredService<AvaloniaStudioEditorExtensionSet>().Contributions)));
        services.AddSingleton<SerialEditorDocumentSessionFactory>();
        services.AddSingleton<IAvaloniaStudioEditorPresenter, BuiltInSerialEditorPresenter>();
        services.AddSingleton<AvaloniaStudioEditorPresenterCatalog>(provider => new AvaloniaStudioEditorPresenterCatalog(
            provider.GetRequiredService<StudioEditorCatalog>().Contributions,
            provider.GetServices<IAvaloniaStudioEditorPresenter>().Concat(provider.GetRequiredService<AvaloniaStudioEditorExtensionSet>().Presenters)));
    }

    private static void RegisterApplicationServices(IServiceCollection services, IStudioUserSettingsService settings)
    {
        services.AddSingleton<StudioPluginManagerService>(provider => new StudioPluginManagerService(
            () => provider.GetRequiredService<IStudioSimulationController>().GetSnapshot() is null));
        services.AddSingleton<IStudioPluginManager>(provider => provider.GetRequiredService<StudioPluginManagerService>());
        services.AddSingleton<IExtensionResolver>(provider => provider.GetRequiredService<StudioPluginManagerService>().Resolver);
        services.AddSingleton<WorkspaceStore>();
        services.AddSingleton(settings);
        services.AddSingleton<IStudioDialogs, AvaloniaStudioDialogs>();
        services.AddSingleton<IStudioDispatcher, AvaloniaStudioDispatcher>();
        services.AddSingleton<IStudioPublisher, StudioPublisher>();
        services.AddSingleton<TimeProvider>(TimeProvider.System);
        services.AddSingleton<IReadOnlyDictionary<Uri, JsonElement>>(_ => LoadSettingsSchemas());
        services.AddSingleton<SimulationConfigurationLoader>();
        services.AddSingleton<WorkspaceValidator>();
        services.AddSingleton<IStudioSimulationController, StudioSimulationController>();
        services.AddSingleton<StudioProtocolPreviewService>();
        services.AddSingleton<StudioRulePreviewService>();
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
        services.AddSingleton<StudioSettingsViewModel>();
        services.AddSingleton<StudioShellViewModel>();
    }

    private static AvaloniaStudioEditorExtensionLoadOptions CreateEditorExtensionOptions(IConfiguration configuration)
    {
        bool enabled = bool.TryParse(configuration["Studio:EditorExtensions:DynamicLoadingEnabled"], out bool parsed) && parsed;
        return new AvaloniaStudioEditorExtensionLoadOptions(
            dynamicLoadingEnabled: enabled,
            discoveryDirectories: ReadValues(configuration.GetSection("Studio:EditorExtensions:DiscoveryDirectories")),
            trustedDirectories: ReadValues(configuration.GetSection("Studio:EditorExtensions:TrustedDirectories")),
            trustedEditorIds: ReadValues(configuration.GetSection("Studio:EditorExtensions:TrustedEditorIds")));
    }

    private static IEnumerable<string> ReadValues(IConfigurationSection section) =>
        section.GetChildren().Select(child => child.Value).Where(value => !string.IsNullOrWhiteSpace(value)).Cast<string>();

    private static IReadOnlyDictionary<Uri, JsonElement> LoadSettingsSchemas()
    {
        ImmutableDictionary<Uri, JsonElement>.Builder result = ImmutableDictionary.CreateBuilder<Uri, JsonElement>();
        string root = Path.Combine(AppContext.BaseDirectory, "schemas");
        if (!Directory.Exists(root)) return result.ToImmutable();
        foreach (string path in Directory.EnumerateFiles(root, "*-settings.schema.json"))
        {
            using JsonDocument schema = JsonDocument.Parse(File.ReadAllText(path));
            if (schema.RootElement.TryGetProperty("$id", out JsonElement id) &&
                Uri.TryCreate(id.GetString(), UriKind.Absolute, out Uri? uri)) result[uri] = schema.RootElement.Clone();
        }
        return result.ToImmutable();
    }
}

internal sealed class AvaloniaStudioEditorExtensionHost(AvaloniaStudioEditorExtensionLoadOptions options) : IHostedService, IAsyncDisposable
{
    private AvaloniaStudioEditorExtensionSet? _extensions;

    public AvaloniaStudioEditorExtensionSet? Extensions => Volatile.Read(ref _extensions);

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        AvaloniaStudioEditorExtensionSet extensions = await AvaloniaStudioEditorExtensionLoader.LoadAsync(options, cancellationToken).ConfigureAwait(false);
        if (Interlocked.CompareExchange(ref _extensions, extensions, null) is not null)
        {
            await extensions.DisposeAsync().ConfigureAwait(false);
            throw new InvalidOperationException("Editor companion loading was started more than once.");
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public async ValueTask DisposeAsync()
    {
        AvaloniaStudioEditorExtensionSet? extensions = Interlocked.Exchange(ref _extensions, null);
        if (extensions is not null) await extensions.DisposeAsync().ConfigureAwait(false);
    }
}
