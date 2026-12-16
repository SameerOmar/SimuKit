using System.Collections.Immutable;

namespace SimuKit.UI.Avalonia.Controls;

/// <summary>Explicit trust and discovery policy for executable Avalonia Studio editor companions.</summary>
public sealed class AvaloniaStudioEditorExtensionLoadOptions
{
    /// <summary>Creates an editor-extension trust policy. Disk loading is disabled by default.</summary>
    public AvaloniaStudioEditorExtensionLoadOptions(
        bool dynamicLoadingEnabled = false,
        IEnumerable<string>? discoveryDirectories = null,
        IEnumerable<string>? trustedDirectories = null,
        IEnumerable<string>? trustedEditorIds = null)
    {
        DynamicLoadingEnabled = dynamicLoadingEnabled;
        DiscoveryDirectories = NormalizeDirectories(discoveryDirectories);
        TrustedDirectories = NormalizeDirectories(trustedDirectories).ToImmutableHashSet(PathComparer);
        TrustedEditorIds = (trustedEditorIds ?? []).ToImmutableHashSet(StringComparer.Ordinal);
    }

    /// <summary>Whether in-process loading of companion assemblies is explicitly enabled.</summary>
    public bool DynamicLoadingEnabled { get; }

    /// <summary>Gets the exact directories to scan for <c>studio-editor.json</c> manifests.</summary>
    public ImmutableArray<string> DiscoveryDirectories { get; }

    /// <summary>Gets the directories explicitly approved for executable extension loading.</summary>
    public ImmutableHashSet<string> TrustedDirectories { get; }

    /// <summary>Gets the editor IDs explicitly approved for executable extension loading.</summary>
    public ImmutableHashSet<string> TrustedEditorIds { get; }

    /// <summary>Gets the policy that permits no dynamic editor loading.</summary>
    public static AvaloniaStudioEditorExtensionLoadOptions Disabled { get; } = new();

    internal static StringComparer PathComparer => OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    private static ImmutableArray<string> NormalizeDirectories(IEnumerable<string>? directories) =>
        (directories ?? []).Where(path => !string.IsNullOrWhiteSpace(path))
            .Select(path => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path)))
            .Distinct(PathComparer)
            .ToImmutableArray();
}
