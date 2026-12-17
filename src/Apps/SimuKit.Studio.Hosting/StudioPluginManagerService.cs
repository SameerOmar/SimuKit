// -----------------------------------------------------------------------
//  <copyright file="StudioPluginManagerService.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Text.Json;
using SimuKit.Abstractions.Plugins;
using SimuKit.Defaults;
using SimuKit.PluginHost;
using SimuKit.Studio.Core;
using SimuKit.VirtualPort.Providers;

namespace SimuKit.Studio;

/// <summary>Portable Studio composition service for built-in and explicitly trusted runtime plugins.</summary>
public sealed class StudioPluginManagerService : IStudioPluginManager, IDisposable
{
    private readonly DefaultPluginSet _defaults;
    private readonly Func<bool> _isRuntimeStopped;
    private PluginCatalog? _trustedCatalog;
    private int _disposed;

    /// <summary>Creates the built-in plugin catalog and configures trusted plugin replacement policy.</summary>
    public StudioPluginManagerService(Func<bool> isRuntimeStopped)
    {
        _isRuntimeStopped = isRuntimeStopped;
        _defaults = DefaultPluginSet.Create(null, [new SerialLoomVirtualPortPlugin(), new SocatVirtualPortPlugin()]);
        Resolver = new SwitchingExtensionResolver(_defaults.Catalog);
    }

    /// <summary>Resolves built-in and explicitly trusted runtime extensions.</summary>
    public SwitchingExtensionResolver Resolver { get; }

    /// <inheritdoc />
    public IReadOnlyList<PluginDescriptor> Plugins => _defaults.Catalog.Plugins.Concat(_trustedCatalog?.Plugins ?? []).OrderBy(item => item.Id, StringComparer.Ordinal).ToArray();

    /// <inheritdoc />
    public IReadOnlyList<ExtensionDescriptor> Extensions =>
        Resolver.Describe<ITransportAdapter>().Concat(Resolver.Describe<IProtocolAdapter>())
            .Concat(Resolver.Describe<IFramingAdapter>()).Concat(Resolver.Describe<ISimulatorBehaviorAdapter>())
            .Concat(Resolver.Describe<IVirtualSerialPortProvider>()).OrderBy(item => item.Id, StringComparer.Ordinal).ToArray();

    /// <inheritdoc />
    public IReadOnlyList<string> InspectDirectory(string directory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        string root = Path.GetFullPath(directory);
        if (!Directory.Exists(root)) throw new DirectoryNotFoundException("Plugin directory does not exist.");
        string[] manifests = Directory.EnumerateFiles(root, "plugin.json", SearchOption.TopDirectoryOnly)
            .Concat(Directory.EnumerateDirectories(root).Select(child => Path.Combine(child, "plugin.json")).Where(File.Exists))
            .Order(StringComparer.Ordinal).ToArray();
        List<string> pluginIds = [];
        foreach (string manifest in manifests)
        {
            FileInfo info = new(manifest);
            if (info.Length > 1_048_576) throw new InvalidDataException("Plugin manifest exceeds the 1 MiB size limit.");
            using JsonDocument document = JsonDocument.Parse(File.ReadAllText(manifest));
            string id = document.RootElement.GetProperty("id").GetString() ?? throw new InvalidDataException("Plugin manifest ID cannot be empty.");
            if (string.IsNullOrWhiteSpace(id) || pluginIds.Contains(id, StringComparer.Ordinal)) throw new InvalidDataException("Plugin directory contains an empty or duplicate plugin ID.");
            pluginIds.Add(id);
        }
        return pluginIds;
    }

    /// <inheritdoc />
    public async Task TrustAndLoadAsync(string directory, IReadOnlyCollection<string> inspectedPluginIds, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        if (!_isRuntimeStopped()) throw new InvalidOperationException("Stop the current simulation before loading or replacing trusted plugins.");
        IReadOnlyList<string> current = InspectDirectory(directory);
        if (current.Count == 0 || !current.Order(StringComparer.Ordinal).SequenceEqual(inspectedPluginIds.Order(StringComparer.Ordinal), StringComparer.Ordinal))
            throw new InvalidDataException("Plugin manifests changed after the trust confirmation. Inspect and approve them again.");

        string root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory));
        PluginHostOptions options = new(new Version(1, 0), new PluginTrustPolicy(dynamicLoadingEnabled: true,
            trustedPluginIds: current, trustedDirectories: [root]));
        PluginCatalogBuilder builder = new(options);
        await builder.AddPluginsFromDirectoryAsync(root, cancellationToken).ConfigureAwait(false);
        PluginCatalog loaded = builder.Build();
        PluginCatalog? previous = _trustedCatalog;
        Resolver.SetTrustedResolver(loaded);
        _trustedCatalog = loaded;
        previous?.Dispose();
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        Resolver.SetTrustedResolver(null);
        _trustedCatalog?.Dispose();
        _defaults.Dispose();
    }
}
