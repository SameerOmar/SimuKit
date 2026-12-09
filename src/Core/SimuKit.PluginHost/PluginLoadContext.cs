// -----------------------------------------------------------------------
//  <copyright file="PluginLoadContext.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Reflection;
using System.Runtime.Loader;
using SimuKit.Abstractions.Plugins;

namespace SimuKit.PluginHost;

internal sealed class PluginLoadContext : AssemblyLoadContext
{
    private static readonly Assembly ContractAssembly = typeof(ISimulatorPlugin).Assembly;
    private readonly AssemblyDependencyResolver _resolver;
    private readonly string _pluginDirectory;

    public PluginLoadContext(string entryAssemblyPath)
        : base($"SimuKitPlugin:{Path.GetFileNameWithoutExtension(entryAssemblyPath)}:{Guid.NewGuid():N}", isCollectible: true)
    {
        _pluginDirectory = Path.GetDirectoryName(Path.GetFullPath(entryAssemblyPath))!;
        _resolver = new AssemblyDependencyResolver(entryAssemblyPath);
    }

    protected override Assembly? Load(AssemblyName assemblyName)
    {
        if (StringComparer.Ordinal.Equals(assemblyName.Name, ContractAssembly.GetName().Name))
        {
            return ContractAssembly;
        }

        string? path = _resolver.ResolveAssemblyToPath(assemblyName);
        if (path is null)
        {
            return null;
        }

        EnsureDependencyPath(path, assemblyName.Name ?? "unknown");
        return LoadFromAssemblyPath(path);
    }

    protected override nint LoadUnmanagedDll(string unmanagedDllName)
    {
        string? path = _resolver.ResolveUnmanagedDllToPath(unmanagedDllName);
        if (path is null)
        {
            return nint.Zero;
        }

        EnsureDependencyPath(path, unmanagedDllName);
        return LoadUnmanagedDllFromPath(path);
    }

    public void ValidateDependencies(Assembly entryAssembly, string manifestPath, string pluginId)
    {
        foreach (AssemblyName dependency in entryAssembly.GetReferencedAssemblies())
        {
            if (StringComparer.Ordinal.Equals(dependency.Name, ContractAssembly.GetName().Name))
            {
                continue;
            }

            string? resolvedPath = _resolver.ResolveAssemblyToPath(dependency);
            if (resolvedPath is not null)
            {
                EnsureDependencyPath(resolvedPath, dependency.Name ?? "unknown", manifestPath, pluginId);
                continue;
            }

            try
            {
                _ = Default.LoadFromAssemblyName(dependency);
            }
            catch (Exception exception) when (exception is FileNotFoundException or FileLoadException or BadImageFormatException)
            {
                throw MissingDependency(dependency, manifestPath, pluginId, exception);
            }
        }
    }

    private static PluginHostException MissingDependency(AssemblyName dependency, string manifestPath, string pluginId, Exception? innerException = null)
    {
        return new(
            "PLUGIN_DEPENDENCY_MISSING",
            $"Plugin dependency '{dependency.Name}' could not be resolved from its dependency metadata or the host runtime.",
            pluginId,
            manifestPath,
            innerException);
    }

    private void EnsureDependencyPath(string path, string dependencyName, string? manifestPath = null, string? pluginId = null)
    {
        string fullPath = Path.GetFullPath(path);
        string root = Path.TrimEndingDirectorySeparator(_pluginDirectory);
        string prefix = root + Path.DirectorySeparatorChar;
        bool isWithinPlugin = PluginTrustPolicy.PathComparer.Equals(fullPath, root) ||
            fullPath.StartsWith(prefix, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
        if (!isWithinPlugin || !File.Exists(fullPath))
        {
            if (manifestPath is not null && pluginId is not null)
            {
                throw new PluginHostException(
                    "PLUGIN_DEPENDENCY_MISSING",
                    $"Plugin dependency '{dependencyName}' is missing or resolves outside the plugin directory.",
                    pluginId,
                    manifestPath);
            }

            throw new FileLoadException($"Plugin dependency '{dependencyName}' is missing or resolves outside the plugin directory.", fullPath);
        }

        FileSystemInfo? current = new FileInfo(fullPath) as FileSystemInfo;
        while (current is not null && IsWithin(current.FullName, root))
        {
            if ((current.Attributes & FileAttributes.ReparsePoint) != 0)
            {
                throw new FileLoadException($"Plugin dependency '{dependencyName}' traverses a reparse point.", fullPath);
            }

            if (PluginTrustPolicy.PathComparer.Equals(Path.TrimEndingDirectorySeparator(current.FullName), root))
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

    private static bool IsWithin(string candidate, string root)
    {
        string fullCandidate = Path.GetFullPath(candidate);
        string fullRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        string relative = Path.GetRelativePath(fullRoot, fullCandidate);
        return relative == "." ||
            (!Path.IsPathRooted(relative) && relative != ".." && !relative.StartsWith(".." + Path.DirectorySeparatorChar, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal));
    }
}
