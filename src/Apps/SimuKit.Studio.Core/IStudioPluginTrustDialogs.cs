namespace SimuKit.Studio.Core;

/// <summary>Optional asynchronous trust prompts for desktop hosts that use native folder pickers.</summary>
public interface IStudioPluginTrustDialogs
{
    /// <summary>Selects a plugin discovery directory without blocking the UI thread.</summary>
    ValueTask<string?> SelectPluginDirectoryAsync(string? initialDirectory, CancellationToken cancellationToken = default);

    /// <summary>Requests explicit approval before executing the selected plugin assemblies.</summary>
    ValueTask<bool> ConfirmPluginTrustAsync(string directory, IReadOnlyList<string> pluginIds, CancellationToken cancellationToken = default);
}
