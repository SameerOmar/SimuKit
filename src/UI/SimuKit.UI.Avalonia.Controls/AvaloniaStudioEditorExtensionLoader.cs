using System.Reflection;
using System.Runtime.Loader;
using System.Text.Json;
using System.Text.Json.Serialization;
using Avalonia.Controls;
using SimuKit.Studio.Avalonia.Contracts;
using SimuKit.Studio.Extensions;

namespace SimuKit.UI.Avalonia.Controls;

/// <summary>Discovers and loads explicitly trusted Avalonia Studio editor companion manifests.</summary>
public static class AvaloniaStudioEditorExtensionLoader
{
    private const string ManifestName = "studio-editor.json";
    private const int MaximumManifestBytes = 32 * 1024;
    private static readonly string[] SharedAssemblyNames =
    [
        typeof(IStudioEditorContribution).Assembly.GetName().Name!,
        typeof(IAvaloniaStudioEditorPresenter).Assembly.GetName().Name!,
        typeof(Control).Assembly.GetName().Name!,
        "Avalonia.Base",
        "Avalonia.Markup.Xaml"
    ];

    /// <summary>Loads trusted companion manifests from the configured root and its immediate subdirectories.</summary>
    /// <remarks>Companions execute with the Studio process permissions. A collectible load context is not a security boundary.</remarks>
    public static async ValueTask<AvaloniaStudioEditorExtensionSet> LoadAsync(AvaloniaStudioEditorExtensionLoadOptions options,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (!options.DynamicLoadingEnabled)
        {
            if (!options.DiscoveryDirectories.IsEmpty)
                throw new InvalidOperationException("Dynamic editor loading is disabled; discovery directories cannot be scanned.");
            return new AvaloniaStudioEditorExtensionSet([], [], []);
        }

        List<IStudioEditorContribution> contributions = [];
        List<IAvaloniaStudioEditorPresenter> presenters = [];
        List<AssemblyLoadContext> contexts = [];
        HashSet<string> discoveredIds = new(StringComparer.Ordinal);
        try
        {
            foreach (string root in options.DiscoveryDirectories)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!options.TrustedDirectories.Contains(root))
                    throw new InvalidDataException($"Editor extension discovery directory '{root}' is not explicitly trusted.");
                if (!Directory.Exists(root)) throw new DirectoryNotFoundException($"Trusted editor extension directory '{root}' does not exist.");
                EnsurePathHasNoReparsePoints(root, root);

                List<string> manifests = [];
                string rootManifest = Path.Combine(root, ManifestName);
                if (File.Exists(rootManifest)) manifests.Add(rootManifest);
                foreach (string directory in Directory.EnumerateDirectories(root).Order(StringComparer.Ordinal))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    EnsurePathHasNoReparsePoints(directory, root);
                    string candidate = Path.Combine(directory, ManifestName);
                    if (File.Exists(candidate)) manifests.Add(candidate);
                }

                foreach (string manifestPath in manifests)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    EnsurePathHasNoReparsePoints(manifestPath, root);
                    CompanionManifest manifest = await ReadManifestAsync(manifestPath, cancellationToken).ConfigureAwait(false);
                    ValidateEditorId(manifest.EditorId, manifestPath);
                    if (!options.TrustedEditorIds.Contains(manifest.EditorId))
                        throw new InvalidDataException($"Editor '{manifest.EditorId}' is not explicitly trusted ({manifestPath}).");
                    if (!discoveredIds.Add(manifest.EditorId))
                        throw new InvalidDataException($"Multiple companion manifests target editor '{manifest.EditorId}'.");

                    string companionDirectory = Path.GetDirectoryName(manifestPath)!;
                    string assemblyPath = ResolveAssemblyPath(companionDirectory, root, manifest.Assembly, manifestPath);
                    CompanionLoadContext loadContext = new(assemblyPath, companionDirectory);
                    contexts.Add(loadContext);
                    Assembly assembly = loadContext.LoadFromAssemblyPath(assemblyPath);
                    Type contributionType = ResolvePublicType(assembly, manifest.ContributionType, typeof(IStudioEditorContribution), manifestPath);
                    Type presenterType = ResolvePublicType(assembly, manifest.PresenterType, typeof(IAvaloniaStudioEditorPresenter), manifestPath);
                    IStudioEditorContribution contribution = (IStudioEditorContribution)CreateInstance(contributionType, manifestPath);
                    contributions.Add(contribution);
                    IAvaloniaStudioEditorPresenter presenter = (IAvaloniaStudioEditorPresenter)CreateInstance(presenterType, manifestPath);
                    presenters.Add(presenter);
                    if (!StringComparer.Ordinal.Equals(contribution.Descriptor?.Id, manifest.EditorId))
                        throw new InvalidDataException($"Contribution ID does not match editor ID '{manifest.EditorId}' ({manifestPath}).");
                    if (!StringComparer.Ordinal.Equals(presenter.EditorId, manifest.EditorId))
                        throw new InvalidDataException($"Presenter ID does not match editor ID '{manifest.EditorId}' ({manifestPath}).");
                }
            }

            return new AvaloniaStudioEditorExtensionSet(contributions.ToArray(), presenters.ToArray(), contexts.ToArray());
        }
        catch
        {
            await DisposeFailedLoadAsync(presenters, contributions, contexts).ConfigureAwait(false);
            throw;
        }
    }

    private static async Task<CompanionManifest> ReadManifestAsync(string manifestPath, CancellationToken cancellationToken)
    {
        try
        {
            byte[] manifestBytes;
            FileStream stream = new(manifestPath, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, FileOptions.Asynchronous | FileOptions.SequentialScan);
            await using (stream.ConfigureAwait(false))
            {
                if (stream.Length > MaximumManifestBytes)
                    throw new InvalidDataException($"Editor manifest exceeds the {MaximumManifestBytes}-byte limit ({manifestPath}).");
                manifestBytes = new byte[checked((int)stream.Length)];
                await stream.ReadExactlyAsync(manifestBytes, cancellationToken).ConfigureAwait(false);
                byte[] extra = new byte[1];
                if (await stream.ReadAsync(extra, cancellationToken).ConfigureAwait(false) != 0)
                    throw new InvalidDataException($"Editor manifest exceeds the {MaximumManifestBytes}-byte limit ({manifestPath}).");
            }
            using JsonDocument document = JsonDocument.Parse(manifestBytes, new JsonDocumentOptions { MaxDepth = 8 });
            if (document.RootElement.ValueKind != JsonValueKind.Object) throw new InvalidDataException($"Editor manifest must be a JSON object ({manifestPath}).");
            foreach (JsonProperty property in document.RootElement.EnumerateObject())
                if (property.Name is not ("schemaVersion" or "editorId" or "assembly" or "contributionType" or "presenterType"))
                    throw new InvalidDataException($"Unknown editor manifest property '{property.Name}' ({manifestPath}).");
            CompanionManifest? manifest = document.RootElement.Deserialize<CompanionManifest>(new JsonSerializerOptions { UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow });
            if (manifest is null || manifest.SchemaVersion != 1 || string.IsNullOrWhiteSpace(manifest.EditorId) ||
                string.IsNullOrWhiteSpace(manifest.Assembly) || string.IsNullOrWhiteSpace(manifest.ContributionType) ||
                string.IsNullOrWhiteSpace(manifest.PresenterType))
                throw new InvalidDataException($"Editor manifest is incomplete or has an unsupported schema version ({manifestPath}).");
            return manifest;
        }
        catch (JsonException exception) { throw new InvalidDataException($"Editor manifest is invalid JSON ({manifestPath}).", exception); }
    }

    private static string ResolveAssemblyPath(string companionDirectory, string trustedRoot, string relativeAssembly, string manifestPath)
    {
        if (Path.IsPathRooted(relativeAssembly)) throw new InvalidDataException($"Editor assembly path must be relative ({manifestPath}).");
        string extensionRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(companionDirectory));
        string candidate = Path.GetFullPath(Path.Combine(extensionRoot, relativeAssembly));
        EnsureWithin(candidate, extensionRoot, "Editor assembly path escapes its companion directory", manifestPath);
        EnsureWithin(extensionRoot, trustedRoot, "Editor companion directory escapes its trusted root", manifestPath);
        EnsurePathHasNoReparsePoints(candidate, trustedRoot);
        if (!File.Exists(candidate)) throw new FileNotFoundException("Editor companion assembly was not found.", candidate);
        return candidate;
    }

    private static Type ResolvePublicType(Assembly assembly, string typeName, Type contract, string manifestPath)
    {
        Type? type = assembly.GetType(typeName, throwOnError: false, ignoreCase: false);
        if (type is null || !type.IsPublic || type.IsAbstract || type.ContainsGenericParameters || !contract.IsAssignableFrom(type))
            throw new InvalidDataException($"Editor companion type '{typeName}' must be a public, concrete implementation of '{contract.FullName}' ({manifestPath}).");
        if (type.GetConstructor(Type.EmptyTypes) is null)
            throw new InvalidDataException($"Editor companion type '{typeName}' must have a public parameterless constructor ({manifestPath}).");
        return type;
    }

    private static object CreateInstance(Type type, string manifestPath)
    {
        try { return Activator.CreateInstance(type) ?? throw new InvalidDataException($"Could not instantiate editor companion '{type.FullName}' ({manifestPath})."); }
        catch (TargetInvocationException exception) { throw new InvalidDataException($"Editor companion constructor failed ({manifestPath}).", exception.InnerException ?? exception); }
    }

    private static void ValidateEditorId(string editorId, string manifestPath)
    {
        if (editorId.Length > 128 || editorId.Any(character => !(character is >= 'a' and <= 'z' or >= '0' and <= '9' or '.' or '_' or '-')))
            throw new InvalidDataException($"Editor ID must use lowercase ASCII letters, digits, dots, underscores, or hyphens ({manifestPath}).");
    }

    private static void EnsureWithin(string candidate, string root, string error, string manifestPath)
    {
        string relative = Path.GetRelativePath(Path.GetFullPath(root), Path.GetFullPath(candidate));
        if (Path.IsPathRooted(relative) || relative == ".." || relative.StartsWith(".." + Path.DirectorySeparatorChar,
                OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
            throw new InvalidDataException($"{error} ({manifestPath}).");
    }

    private static void EnsurePathHasNoReparsePoints(string path, string trustedRoot)
    {
        string fullPath = Path.GetFullPath(path);
        string root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(trustedRoot));
        EnsureWithin(fullPath, root, "Editor extension path escapes its trusted directory", path);
        FileSystemInfo? current = Directory.Exists(fullPath) ? new DirectoryInfo(fullPath) : new FileInfo(fullPath);
        while (current is not null)
        {
            if ((current.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException($"Editor extension path traverses a reparse point ({path}).");
            if (AvaloniaStudioEditorExtensionLoadOptions.PathComparer.Equals(Path.TrimEndingDirectorySeparator(current.FullName), root)) break;
            current = current switch { FileInfo file => file.Directory, DirectoryInfo directory => directory.Parent, _ => null };
        }
    }

    private static async Task DisposeFailedLoadAsync(List<IAvaloniaStudioEditorPresenter> presenters,
        List<IStudioEditorContribution> contributions, List<AssemblyLoadContext> contexts)
    {
        HashSet<object> disposed = new(ReferenceEqualityComparer.Instance);
        foreach (object instance in presenters.Cast<object>().Concat(contributions.Cast<object>()).Reverse())
        {
            if (!disposed.Add(instance)) continue;
            try
            {
                if (instance is IAsyncDisposable asyncDisposable) await asyncDisposable.DisposeAsync().ConfigureAwait(false);
                else if (instance is IDisposable disposable) disposable.Dispose();
            }
            catch { /* Preserve the discovery error; unload is still requested below. */ }
        }
        foreach (AssemblyLoadContext context in contexts) context.Unload();
    }

    private sealed record CompanionManifest(
        [property: JsonPropertyName("schemaVersion")] int SchemaVersion,
        [property: JsonPropertyName("editorId")] string EditorId,
        [property: JsonPropertyName("assembly")] string Assembly,
        [property: JsonPropertyName("contributionType")] string ContributionType,
        [property: JsonPropertyName("presenterType")] string PresenterType);

    private sealed class CompanionLoadContext : AssemblyLoadContext
    {
        private static readonly Dictionary<string, Assembly> SharedAssemblies = SharedAssemblyNames
            .Select(name => AssemblyLoadContext.Default.LoadFromAssemblyName(new AssemblyName(name)))
            .DistinctBy(assembly => assembly.GetName().Name, StringComparer.Ordinal)
            .ToDictionary(assembly => assembly.GetName().Name!, StringComparer.Ordinal);
        private readonly AssemblyDependencyResolver _resolver;
        private readonly string _companionDirectory;

        public CompanionLoadContext(string assemblyPath, string companionDirectory)
            : base($"SimuKitStudioEditor:{Path.GetFileNameWithoutExtension(assemblyPath)}:{Guid.NewGuid():N}", isCollectible: true)
        {
            _resolver = new AssemblyDependencyResolver(assemblyPath);
            _companionDirectory = Path.TrimEndingDirectorySeparator(Path.GetFullPath(companionDirectory));
        }

        protected override Assembly? Load(AssemblyName assemblyName)
        {
            if (assemblyName.Name is not null && SharedAssemblies.TryGetValue(assemblyName.Name, out Assembly? shared)) return shared;
            string? path = _resolver.ResolveAssemblyToPath(assemblyName);
            if (path is null || !File.Exists(path)) return null;
            EnsureWithin(path, _companionDirectory, "Editor dependency resolves outside its companion directory", path);
            EnsurePathHasNoReparsePoints(path, _companionDirectory);
            return LoadFromAssemblyPath(path);
        }

        protected override nint LoadUnmanagedDll(string unmanagedDllName)
        {
            string? path = _resolver.ResolveUnmanagedDllToPath(unmanagedDllName);
            if (path is null || !File.Exists(path)) return nint.Zero;
            EnsureWithin(path, _companionDirectory, "Editor native dependency resolves outside its companion directory", path);
            EnsurePathHasNoReparsePoints(path, _companionDirectory);
            return LoadUnmanagedDllFromPath(path);
        }
    }
}
