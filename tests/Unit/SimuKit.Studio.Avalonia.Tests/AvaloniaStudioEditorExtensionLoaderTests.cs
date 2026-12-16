using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using SimuKit.Studio.Avalonia;
using System.Runtime.CompilerServices;
using SimuKit.Studio.Avalonia.Contracts;
using SimuKit.Studio.Extensions;
using SimuKit.Studio.Hosting;
using SimuKit.UI.Avalonia.Controls;
using Xunit;

namespace SimuKit.Studio.Avalonia.Tests;

/// <summary>Trust, loading, contract pairing, and cleanup checks for Avalonia editor companions.</summary>
public sealed class AvaloniaStudioEditorExtensionLoaderTests
{
    private const string EditorId = "studio.test.dynamic";

    /// <summary>Checks dynamic loading defaults off and rejects directories without exact trust.</summary>
    [AvaloniaFact]
    public async Task LoaderIsDisabledByDefaultAndRejectsUntrustedDirectories()
    {
        AvaloniaStudioEditorExtensionSet empty = await AvaloniaStudioEditorExtensionLoader.LoadAsync(AvaloniaStudioEditorExtensionLoadOptions.Disabled).ConfigureAwait(true);
        await using (empty.ConfigureAwait(true))
        {
            Assert.Empty(empty.Contributions);
            Assert.Empty(empty.Presenters);
        }
        await Assert.ThrowsAsync<InvalidOperationException>(() => AvaloniaStudioEditorExtensionLoader.LoadAsync(
            new AvaloniaStudioEditorExtensionLoadOptions(discoveryDirectories: [Path.Combine(Path.GetTempPath(), "not-scanned")])).AsTask()).ConfigureAwait(true);

        string root = CreateTemporaryDirectory();
        try
        {
            AvaloniaStudioEditorExtensionLoadOptions options = new(true, [root], trustedEditorIds: [EditorId]);
            await Assert.ThrowsAsync<InvalidDataException>(() => AvaloniaStudioEditorExtensionLoader.LoadAsync(options).AsTask()).ConfigureAwait(true);
        }
        finally { DeleteTemporaryDirectory(root); }
    }

    /// <summary>Loads a companion from a trusted manifest and verifies its contribution/presenter pairing and disposal.</summary>
    [AvaloniaFact]
    public async Task LoaderCreatesPairedContributionAndPresenterFromTrustedManifest()
    {
        string root = CreateTemporaryDirectory();
        try
        {
            string companion = Path.Combine(root, "sample-editor");
            Directory.CreateDirectory(companion);
            string sourceAssembly = typeof(AvaloniaStudioEditorExtensionLoaderTests).Assembly.Location;
            string assemblyName = Path.GetFileName(sourceAssembly);
            File.Copy(sourceAssembly, Path.Combine(companion, assemblyName));
            string dependencies = Path.ChangeExtension(sourceAssembly, ".deps.json");
            if (File.Exists(dependencies)) File.Copy(dependencies, Path.Combine(companion, Path.GetFileName(dependencies)));
            string manifest = $$"""{"schemaVersion":1,"editorId":"{{EditorId}}","assembly":"{{assemblyName}}","contributionType":"{{typeof(LoaderTestContribution).FullName}}","presenterType":"{{typeof(LoaderTestPresenter).FullName}}"}""";
            File.WriteAllText(Path.Combine(companion, "studio-editor.json"), manifest);

            AvaloniaStudioEditorExtensionLoadOptions options = new(true, [root], [root], [EditorId]);
            WeakReference loadContext = await LoadAndDisposeCompanionAsync(options).ConfigureAwait(true);
            for (int attempt = 0; loadContext.IsAlive && attempt < 12; attempt++)
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();
                await Task.Delay(25).ConfigureAwait(true);
            }
            Assert.False(loadContext.IsAlive, "The collectible editor companion context should unload after its instances are released.");
        }
        finally { DeleteTemporaryDirectory(root); }
    }

    /// <summary>Verifies production Studio composition discovers, resolves, and releases a trusted companion.</summary>
    [AvaloniaFact]
    public async Task ProductionHostResolvesTrustedCompanionAndRequestsUnloadOnShutdown()
    {
        string root = CreateTemporaryDirectory();
        try
        {
            WriteTestManifest(root);
            AvaloniaStudioEditorExtensionLoadOptions options = new(true, [root], [root], [EditorId]);
            WeakReference loadContext = await CreateAndDisposeHostAsync(options).ConfigureAwait(true);
            for (int attempt = 0; loadContext.IsAlive && attempt < 12; attempt++)
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();
                await Task.Delay(25).ConfigureAwait(true);
            }
            Assert.False(loadContext.IsAlive, "The production host should release trusted editor contexts during shutdown.");
        }
        finally { DeleteTemporaryDirectory(root); }
    }

    /// <summary>Builds an independent sample consumer and verifies its companion resolves through production catalogs.</summary>
    [AvaloniaFact]
    public async Task ProductionCatalogsResolveAnIndependentlyCompiledSampleCompanion()
    {
        string root = CreateTemporaryDirectory();
        try
        {
            string repository = FindRepositoryRoot();
#if DEBUG
            const string configuration = "Debug";
#else
            const string configuration = "Release";
#endif
            string sampleOutput = Path.Combine(repository, "samples", "SimuKit.Studio.EditorCompanion.Sample", "bin", configuration, "net10.0");
            Assert.True(Directory.Exists(sampleOutput), $"Sample companion output was not built: {sampleOutput}");
            string companion = Path.Combine(root, "partner-editor");
            Directory.CreateDirectory(companion);
            foreach (string file in Directory.EnumerateFiles(sampleOutput))
                File.Copy(file, Path.Combine(companion, Path.GetFileName(file)));

            string manifestPath = Path.Combine(companion, "studio-editor.json");
            AvaloniaStudioEditorExtensionLoadOptions options = new(true, [root], [root], ["sample.partner.json"]);
            WeakReference context = await ResolveIndependentCompanionAsync(options, manifestPath).ConfigureAwait(true);
            for (int attempt = 0; context.IsAlive && attempt < 12; attempt++)
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();
                await Task.Delay(25).ConfigureAwait(true);
            }
            Assert.False(context.IsAlive, "The independently compiled companion context should unload after host shutdown.");
        }
        finally { DeleteTemporaryDirectory(root); }
    }

    /// <summary>Rejects an editor ID absent from the trust allowlist before opening its assembly.</summary>
    [AvaloniaFact]
    public async Task LoaderRejectsUntrustedEditorIdsBeforeLoadingTheAssembly()
    {
        string root = CreateTemporaryDirectory();
        try
        {
            Directory.CreateDirectory(Path.Combine(root, "sample-editor"));
            File.WriteAllText(Path.Combine(root, "sample-editor", "studio-editor.json"),
                """{"schemaVersion":1,"editorId":"studio.test.dynamic","assembly":"missing.dll","contributionType":"Missing.Contribution","presenterType":"Missing.Presenter"}""");
            AvaloniaStudioEditorExtensionLoadOptions options = new(true, [root], [root], ["studio.test.other"]);
            InvalidDataException error = await Assert.ThrowsAsync<InvalidDataException>(() => AvaloniaStudioEditorExtensionLoader.LoadAsync(options).AsTask()).ConfigureAwait(true);
            Assert.Contains("not explicitly trusted", error.Message, StringComparison.Ordinal);
        }
        finally { DeleteTemporaryDirectory(root); }
    }

    /// <summary>Rejects oversized, extensible, and escaping manifest inputs before assembly loading.</summary>
    [AvaloniaFact]
    public async Task LoaderRejectsOversizedUnknownAndPathEscapingManifests()
    {
        string root = CreateTemporaryDirectory();
        try
        {
            string companion = Path.Combine(root, "sample-editor");
            Directory.CreateDirectory(companion);
            string manifestPath = Path.Combine(companion, "studio-editor.json");
            AvaloniaStudioEditorExtensionLoadOptions options = new(true, [root], [root], [EditorId]);

            File.WriteAllText(manifestPath,
                """{"schemaVersion":1,"editorId":"studio.test.dynamic","assembly":"missing.dll","contributionType":"Missing.Contribution","presenterType":"Missing.Presenter","futureField":true}""");
            InvalidDataException unknownField = await Assert.ThrowsAsync<InvalidDataException>(() => AvaloniaStudioEditorExtensionLoader.LoadAsync(options).AsTask()).ConfigureAwait(true);
            Assert.Contains("Unknown editor manifest property", unknownField.Message, StringComparison.Ordinal);

            File.WriteAllText(manifestPath, "{}" + new string(' ', 32 * 1024));
            InvalidDataException oversized = await Assert.ThrowsAsync<InvalidDataException>(() => AvaloniaStudioEditorExtensionLoader.LoadAsync(options).AsTask()).ConfigureAwait(true);
            Assert.Contains("exceeds the 32768-byte limit", oversized.Message, StringComparison.Ordinal);

            File.WriteAllText(manifestPath,
                """{"schemaVersion":1,"editorId":"studio.test.dynamic","assembly":"../outside.dll","contributionType":"Missing.Contribution","presenterType":"Missing.Presenter"}""");
            InvalidDataException escapingPath = await Assert.ThrowsAsync<InvalidDataException>(() => AvaloniaStudioEditorExtensionLoader.LoadAsync(options).AsTask()).ConfigureAwait(true);
            Assert.Contains("escapes its companion directory", escapingPath.Message, StringComparison.Ordinal);
        }
        finally { DeleteTemporaryDirectory(root); }
    }

    private static string CreateTemporaryDirectory()
    {
        string path = Path.Combine(Path.GetTempPath(), "simukit-studio-editor-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }

    private static string FindRepositoryRoot()
    {
        DirectoryInfo? current = new(AppContext.BaseDirectory);
        while (current is not null)
        {
            if (File.Exists(Path.Combine(current.FullName, "SimuKit.sln"))) return current.FullName;
            current = current.Parent;
        }
        throw new DirectoryNotFoundException("Could not locate SimuKit.sln from the Avalonia test output directory.");
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task<WeakReference> ResolveIndependentCompanionAsync(AvaloniaStudioEditorExtensionLoadOptions options, string manifestPath)
    {
        Assert.True(File.Exists(manifestPath), $"The built companion manifest was not deployed: {manifestPath}");
        IHost host = StudioComposition.CreateHost(options);
        await using (((IAsyncDisposable)host).ConfigureAwait(true))
        {
            await host.StartAsync().ConfigureAwait(true);
            StudioEditorCatalog editorCatalog = host.Services.GetRequiredService<StudioEditorCatalog>();
            Assert.True(editorCatalog.TryResolve("sample.partner.json", out IStudioEditorContribution? contribution));
            IStudioEditorSchemaContribution schema = Assert.IsAssignableFrom<IStudioEditorSchemaContribution>(contribution);
            Assert.Contains("Partner-provided document label", schema.DocumentSchemaJson, StringComparison.Ordinal);
            AvaloniaStudioEditorPresenterCatalog presenterCatalog = host.Services.GetRequiredService<AvaloniaStudioEditorPresenterCatalog>();
            Assert.True(presenterCatalog.TryResolve("sample.partner.json", out IAvaloniaStudioEditorPresenter? presenter));
            Assert.Equal("sample.partner.json", presenter?.EditorId);
            Assert.Contains("SimuKit.Studio.EditorCompanion.Sample", presenter!.GetType().Assembly.Location, StringComparison.Ordinal);
            AvaloniaStudioEditorExtensionSet extensions = host.Services.GetRequiredService<AvaloniaStudioEditorExtensionSet>();
            WeakReference context = Assert.Single(extensions.LoadContextReferences);
            await host.StopAsync().ConfigureAwait(true);
            return context;
        }
    }

    private static void WriteTestManifest(string root)
    {
        string companion = Path.Combine(root, "sample-editor");
        Directory.CreateDirectory(companion);
        string sourceAssembly = typeof(AvaloniaStudioEditorExtensionLoaderTests).Assembly.Location;
        string assemblyName = Path.GetFileName(sourceAssembly);
        File.Copy(sourceAssembly, Path.Combine(companion, assemblyName));
        string dependencies = Path.ChangeExtension(sourceAssembly, ".deps.json");
        if (File.Exists(dependencies)) File.Copy(dependencies, Path.Combine(companion, Path.GetFileName(dependencies)));
        string manifest = $$"""{"schemaVersion":1,"editorId":"{{EditorId}}","assembly":"{{assemblyName}}","contributionType":"{{typeof(LoaderTestContribution).FullName}}","presenterType":"{{typeof(LoaderTestPresenter).FullName}}"}""";
        File.WriteAllText(Path.Combine(companion, "studio-editor.json"), manifest);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task<WeakReference> LoadAndDisposeCompanionAsync(AvaloniaStudioEditorExtensionLoadOptions options)
    {
        AvaloniaStudioEditorExtensionSet extensions = await AvaloniaStudioEditorExtensionLoader.LoadAsync(options).ConfigureAwait(false);
        await using (extensions.ConfigureAwait(false))
        {
        IStudioEditorContribution contribution = Assert.Single(extensions.Contributions);
        IAvaloniaStudioEditorPresenter presenter = Assert.Single(extensions.Presenters);
        Assert.Equal(EditorId, contribution.Descriptor.Id);
        Assert.Equal(EditorId, presenter.EditorId);
        WeakReference context = Assert.Single(extensions.LoadContextReferences);
        await extensions.DisposeAsync().ConfigureAwait(false);
        Assert.Throws<ObjectDisposedException>(() => _ = extensions.Presenters);
        return context;
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task<WeakReference> CreateAndDisposeHostAsync(AvaloniaStudioEditorExtensionLoadOptions options)
    {
        IHost host = StudioComposition.CreateHost(options);
        await using (((IAsyncDisposable)host).ConfigureAwait(false))
        {
            await host.StartAsync().ConfigureAwait(false);
            StudioEditorCatalog editorCatalog = host.Services.GetRequiredService<StudioEditorCatalog>();
            Assert.True(editorCatalog.TryResolve(EditorId, out IStudioEditorContribution? contribution));
            Assert.Equal(EditorId, contribution?.Descriptor.Id);
            AvaloniaStudioEditorPresenterCatalog presenterCatalog = host.Services.GetRequiredService<AvaloniaStudioEditorPresenterCatalog>();
            Assert.True(presenterCatalog.TryResolve(EditorId, out IAvaloniaStudioEditorPresenter? presenter));
            Assert.Equal(EditorId, presenter?.EditorId);
            AvaloniaStudioEditorExtensionSet extensions = host.Services.GetRequiredService<AvaloniaStudioEditorExtensionSet>();
            WeakReference context = Assert.Single(extensions.LoadContextReferences);
            await host.StopAsync().ConfigureAwait(false);
            return context;
        }
    }

    private static void DeleteTemporaryDirectory(string path)
    {
        string temporaryRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.GetTempPath())) + Path.DirectorySeparatorChar;
        string fullPath = Path.GetFullPath(path);
        if (!fullPath.StartsWith(temporaryRoot, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
            throw new InvalidOperationException("Refusing to remove a test directory outside the temporary directory.");
        if (Directory.Exists(fullPath)) Directory.Delete(fullPath, recursive: true);
    }
}

/// <summary>Public fixture contribution loaded through a copied test assembly.</summary>
public sealed class LoaderTestContribution : IStudioEditorContribution
{
    /// <inheritdoc />
    public StudioEditorDescriptor Descriptor { get; } = new("studio.test.dynamic", "Dynamic test editor", "test-document");
}

/// <summary>Public fixture presenter loaded through a copied test assembly.</summary>
public sealed class LoaderTestPresenter : IAvaloniaStudioEditorPresenter, IAsyncDisposable
{
    /// <inheritdoc />
    public string EditorId => "studio.test.dynamic";

    /// <inheritdoc />
    public Control CreateView(IStudioEditorDocumentSession document)
    {
        ArgumentNullException.ThrowIfNull(document);
        return new TextBlock { Text = document.DocumentId };
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
