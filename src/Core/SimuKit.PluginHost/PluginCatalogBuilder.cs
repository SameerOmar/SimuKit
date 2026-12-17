// -----------------------------------------------------------------------
//  <copyright file="PluginCatalogBuilder.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Collections.Immutable;
using System.Reflection;
using SimuKit.Abstractions.Plugins;

namespace SimuKit.PluginHost;

/// <summary>Stages explicit plugin registrations and produces an immutable resolver.</summary>
public sealed class PluginCatalogBuilder
{
    private readonly PluginHostOptions _options;
    private readonly List<PluginStage> _plugins = [];
    private readonly List<PluginLoadContext> _loadContexts = [];
    private bool _built;

    /// <summary>Creates a builder for one host composition root.</summary>
    public PluginCatalogBuilder(PluginHostOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        _options = options;
    }

    /// <summary>Registers an explicitly supplied, trusted in-process plugin.</summary>
    public PluginCatalogBuilder AddPlugin(ISimulatorPlugin plugin)
    {
        EnsureMutable();
        ArgumentNullException.ThrowIfNull(plugin);
        PluginStage stage = StagePlugin(plugin, expectedManifest: null, file: null);
        EnsureNoDuplicateRegistrations(_plugins.Append(stage));
        _plugins.Add(stage);
        return this;
    }

    /// <summary>
    /// Discovers manifests at the trusted root and its immediate plugin directories,
    /// then stages all registrations transactionally.
    /// </summary>
    public async ValueTask<PluginCatalogBuilder> AddPluginsFromDirectoryAsync(
        string directory,
        CancellationToken cancellationToken = default)
    {
        EnsureMutable();
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        PluginTrustPolicy trust = _options.TrustPolicy;
        if (!trust.DynamicLoadingEnabled)
        {
            throw new PluginHostException("PLUGIN_TRUST_REQUIRED", "Dynamic plugin loading is disabled by host policy.");
        }

        string fullRoot;
        try
        {
            fullRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory));
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            throw new PluginHostException("PLUGIN_PATH_INVALID", "Plugin discovery directory is invalid.", file: directory, innerException: exception);
        }

        if (!trust.TrustedDirectories.Contains(fullRoot))
        {
            throw new PluginHostException("PLUGIN_DIRECTORY_UNTRUSTED", "Plugin discovery directory is not explicitly trusted.", file: fullRoot);
        }

        if (!Directory.Exists(fullRoot))
        {
            throw new PluginHostException("PLUGIN_DIRECTORY_MISSING", "Trusted plugin discovery directory does not exist.", file: fullRoot);
        }

        EnsureNoReparsePoint(fullRoot, fullRoot);
        EnsureNoReparsePoint(fullRoot, Path.GetPathRoot(fullRoot)!);
        List<string> manifestPaths = new List<string>();
        string rootManifest = Path.Combine(fullRoot, "plugin.json");
        if (File.Exists(rootManifest))
        {
            manifestPaths.Add(rootManifest);
        }

        foreach (string? child in Directory.EnumerateDirectories(fullRoot).Order(StringComparer.Ordinal))
        {
            cancellationToken.ThrowIfCancellationRequested();
            EnsureNoReparsePoint(child, fullRoot);
            string manifestPath = Path.Combine(child, "plugin.json");
            if (File.Exists(manifestPath))
            {
                manifestPaths.Add(manifestPath);
            }
        }

        List<PluginStage> staged = new List<PluginStage>();
        List<PluginLoadContext> contexts = new List<PluginLoadContext>();
        try
        {
            List<(string Path, PluginManifest Manifest)> manifests = new List<(string Path, PluginManifest Manifest)>();
            HashSet<string> manifestIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (string manifestPath in manifestPaths)
            {
                cancellationToken.ThrowIfCancellationRequested();
                EnsureNoReparsePoint(manifestPath, fullRoot);
                PluginManifest manifest = await PluginManifest.ReadAsync(manifestPath, cancellationToken).ConfigureAwait(false);
                EnsureTrustedManifest(manifest, manifestPath, fullRoot, trust);
                EnsureManifestCompatible(manifest, manifestPath);
                if (!manifestIds.Add(manifest.Id))
                {
                    throw new PluginHostException("PLUGIN_DUPLICATE", "Discovery directory contains multiple manifests for the same plugin ID.", manifest.Id, manifestPath);
                }

                manifests.Add((manifestPath, manifest));
            }

            foreach ((string? manifestPath, PluginManifest? manifest) in manifests)
            {
                cancellationToken.ThrowIfCancellationRequested();
                string pluginDirectory = Path.GetDirectoryName(manifestPath)!;
                string assemblyPath = ResolveEntryAssembly(pluginDirectory, manifest, fullRoot, manifestPath);
                PluginLoadContext loadContext = new PluginLoadContext(assemblyPath);
                contexts.Add(loadContext);
                ISimulatorPlugin plugin = LoadPlugin(loadContext, assemblyPath, manifest, manifestPath);
                staged.Add(StagePlugin(plugin, manifest, manifestPath));
            }

            EnsureNoDuplicateRegistrations(_plugins.Concat(staged));
            _plugins.AddRange(staged);
            _loadContexts.AddRange(contexts);
            return this;
        }
        catch
        {
            foreach (PluginLoadContext context in contexts)
            {
                context.Unload();
            }

            throw;
        }
    }

    /// <summary>Freezes all staged registrations and returns a catalog.</summary>
    public PluginCatalog Build()
    {
        EnsureMutable();
        EnsureNoDuplicateRegistrations(_plugins);
        _built = true;
        ImmutableDictionary<ExtensionKey, StagedRegistration> entries = _plugins.SelectMany(plugin => plugin.Registrations).ToImmutableDictionary(
            registration => new ExtensionKey(registration.ContractType, registration.Id));
        ImmutableArray<PluginDescriptor> descriptors = _plugins.Select(plugin => plugin.Descriptor).ToImmutableArray();
        PluginLoadContext[] loadContexts = _loadContexts.ToArray();
        _plugins.Clear();
        _loadContexts.Clear();
        return new PluginCatalog(entries, descriptors, loadContexts);
    }

    private PluginStage StagePlugin(ISimulatorPlugin plugin, PluginManifest? expectedManifest, string? file)
    {
        PluginDescriptor descriptor = plugin.Descriptor ?? throw new PluginHostException("PLUGIN_DESCRIPTOR_MISSING", "Plugin did not provide a descriptor.", file: file);
        PluginIdValidator.Validate(descriptor.Id, file);
        if (descriptor.MinimumContractVersion > _options.ContractVersion ||
            (descriptor.MaximumContractVersion is not null && descriptor.MaximumContractVersion < _options.ContractVersion) ||
            (descriptor.MaximumContractVersion is null && descriptor.MinimumContractVersion.Major != _options.ContractVersion.Major))
        {
            throw new PluginHostException("PLUGIN_VERSION_INCOMPATIBLE", "Plugin does not support the host contract version.", descriptor.Id, file);
        }

        if (expectedManifest is not null && !expectedManifest.Matches(descriptor))
        {
            throw new PluginHostException("PLUGIN_MANIFEST_MISMATCH", "Runtime plugin descriptor does not match its manifest.", descriptor.Id, file);
        }

        StagingRegistry registry = new StagingRegistry(descriptor.Id, file);
        try
        {
            plugin.Register(registry);
            if (registry.Registrations.Count == 0)
            {
                throw new PluginHostException("PLUGIN_NO_EXTENSIONS", "Plugin registered no extensions.", descriptor.Id, file);
            }

            return new PluginStage(descriptor, registry.Registrations.ToImmutableArray());
        }
        catch (PluginHostException)
        {
            throw;
        }
        catch (Exception exception)
        {
            throw new PluginHostException("PLUGIN_REGISTER_FAILED", "Plugin registration failed; staged entries were discarded.", descriptor.Id, file, exception);
        }
    }

    private static void EnsureNoDuplicateRegistrations(IEnumerable<PluginStage> plugins)
    {
        HashSet<string> seenPlugins = new HashSet<string>(StringComparer.Ordinal);
        HashSet<ExtensionKey> seenExtensions = new HashSet<ExtensionKey>();
        foreach (PluginStage plugin in plugins)
        {
            if (!seenPlugins.Add(plugin.Descriptor.Id))
            {
                throw new PluginHostException("PLUGIN_DUPLICATE", "A plugin with this identifier is already registered.", plugin.Descriptor.Id);
            }

            foreach (StagedRegistration registration in plugin.Registrations)
            {
                if (!seenExtensions.Add(new ExtensionKey(registration.ContractType, registration.Id)))
                {
                    throw new PluginHostException("PLUGIN_EXTENSION_DUPLICATE", "An extension with this contract and identifier is already registered.", plugin.Descriptor.Id);
                }
            }
        }
    }

    private static void EnsureTrustedManifest(PluginManifest manifest, string manifestPath, string root, PluginTrustPolicy trust)
    {
        PluginIdValidator.Validate(manifest.Id, manifestPath);
        if (!trust.TrustedPluginIds.Contains(manifest.Id))
        {
            throw new PluginHostException("PLUGIN_NOT_ALLOWLISTED", "Plugin ID is not explicitly allowlisted for execution.", manifest.Id, manifestPath);
        }

        string manifestDirectory = Path.GetDirectoryName(Path.GetFullPath(manifestPath))!;
        if (!IsWithin(manifestDirectory, root))
        {
            throw new PluginHostException("PLUGIN_PATH_INVALID", "Plugin manifest resolves outside its trusted directory.", manifest.Id, manifestPath);
        }
    }

    private void EnsureManifestCompatible(PluginManifest manifest, string manifestPath)
    {
        if (manifest.MinimumContractVersion > _options.ContractVersion ||
            (manifest.MaximumContractVersion is not null && manifest.MaximumContractVersion < _options.ContractVersion) ||
            (manifest.MaximumContractVersion is null && manifest.MinimumContractVersion.Major != _options.ContractVersion.Major))
        {
            throw new PluginHostException("PLUGIN_VERSION_INCOMPATIBLE", "Manifest does not declare support for the host contract version.", manifest.Id, manifestPath);
        }

        if (!manifest.SupportsCurrentPlatform())
        {
            throw new PluginHostException("PLUGIN_PLATFORM_INCOMPATIBLE", "Manifest does not declare support for this operating system.", manifest.Id, manifestPath);
        }
    }

    private static string ResolveEntryAssembly(string pluginDirectory, PluginManifest manifest, string root, string manifestPath)
    {
        if (Path.IsPathRooted(manifest.EntryAssembly) || manifest.EntryAssembly.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).Any(part => part == ".."))
        {
            throw new PluginHostException("PLUGIN_PATH_INVALID", "Plugin entry assembly must be a relative path without parent traversal.", manifest.Id, manifestPath);
        }

        string assemblyPath = Path.GetFullPath(Path.Combine(pluginDirectory, manifest.EntryAssembly));
        if (!IsWithin(assemblyPath, pluginDirectory) || !File.Exists(assemblyPath))
        {
            throw new PluginHostException("PLUGIN_ENTRY_MISSING", "Plugin entry assembly is missing or outside its manifest directory.", manifest.Id, manifestPath);
        }

        EnsureNoReparsePoint(assemblyPath, root);

        return assemblyPath;
    }

    private static ISimulatorPlugin LoadPlugin(PluginLoadContext context, string assemblyPath, PluginManifest manifest, string manifestPath)
    {
        try
        {
            Assembly assembly = context.LoadFromAssemblyPath(assemblyPath);
            context.ValidateDependencies(assembly, manifestPath, manifest.Id);
            Type? type = assembly.GetType(manifest.EntryType, throwOnError: false, ignoreCase: false);
            if (type is null || !(type.IsPublic || type.IsNestedPublic) || !typeof(ISimulatorPlugin).IsAssignableFrom(type) || type.IsAbstract || type.IsInterface)
            {
                throw new PluginHostException("PLUGIN_ENTRY_TYPE_INVALID", "Manifest entry type is missing or does not implement the shared plugin contract.", manifest.Id, manifestPath);
            }

            if (Activator.CreateInstance(type) is not ISimulatorPlugin plugin)
            {
                throw new PluginHostException("PLUGIN_ENTRY_CONSTRUCTION_FAILED", "Manifest entry type requires an accessible parameterless constructor.", manifest.Id, manifestPath);
            }

            return plugin;
        }
        catch (PluginHostException)
        {
            throw;
        }
        catch (Exception exception) when (exception is FileNotFoundException or FileLoadException or BadImageFormatException or TypeLoadException or MissingMethodException or TargetInvocationException or ArgumentException)
        {
            throw new PluginHostException("PLUGIN_LOAD_FAILED", "Trusted plugin could not be loaded. Check its entry assembly and dependencies.", manifest.Id, manifestPath, exception);
        }
    }

    private static bool IsWithin(string candidate, string root)
    {
        string fullCandidate = Path.GetFullPath(candidate);
        string fullRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        string relative = Path.GetRelativePath(fullRoot, fullCandidate);
        return relative == "." ||
            (!Path.IsPathRooted(relative) && relative != ".." && !relative.StartsWith(".." + Path.DirectorySeparatorChar, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal));
    }

    private static void EnsureNoReparsePoint(string path, string trustedRoot)
    {
        string fullPath = Path.GetFullPath(path);
        FileSystemInfo? current = File.Exists(fullPath) ? new FileInfo(fullPath) as FileSystemInfo : new DirectoryInfo(fullPath);
        while (current is not null && IsWithin(current.FullName, trustedRoot))
        {
            if (current.Exists && (current.Attributes & FileAttributes.ReparsePoint) != 0)
            {
                throw new PluginHostException("PLUGIN_PATH_REPARSE_POINT", "Plugin paths cannot traverse symbolic links or reparse points.", file: fullPath);
            }

            if (PluginTrustPolicy.PathComparer.Equals(Path.TrimEndingDirectorySeparator(current.FullName), Path.TrimEndingDirectorySeparator(Path.GetFullPath(trustedRoot))))
            {
                break;
            }

            current = current switch
            {
                FileInfo fileInfo => fileInfo.Directory,
                DirectoryInfo directoryInfo => directoryInfo.Parent,
                _ => null
            };
        }
    }

    private void EnsureMutable()
    {
        if (_built)
        {
            throw new InvalidOperationException("Plugin catalog builder has already been frozen.");
        }
    }

    private sealed record PluginStage(PluginDescriptor Descriptor, ImmutableArray<StagedRegistration> Registrations);
}
