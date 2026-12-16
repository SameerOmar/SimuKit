using System.Text.Json;

namespace SimuKit.Studio.Extensions;

/// <summary>An isolated, disposable JSON working copy provided to one editor contribution.</summary>
public interface IStudioEditorDocumentSession : IAsyncDisposable
{
    /// <summary>Gets the host-defined identity of the edited document.</summary>
    string DocumentId { get; }

    /// <summary>Gets the source revision captured when the working copy was opened.</summary>
    long BaseRevision { get; }

    /// <summary>Gets a detached copy of the last valid draft.</summary>
    JsonElement Draft { get; }

    /// <summary>Gets whether the draft differs from the source snapshot.</summary>
    bool IsDirty { get; }

    /// <summary>Attempts to replace the draft from JSON; invalid JSON leaves the last valid draft intact.</summary>
    bool TrySetDraft(string json, out string? error);

    /// <summary>Sets a JSON value by Pointer, creating missing object parents while requiring existing array indices and retaining unknown siblings.</summary>
    bool TrySetProperty(string propertyName, JsonElement value, out string? error);

    /// <summary>Runs host validation without committing.</summary>
    ValueTask<StudioEditorValidationResult> ValidateAsync(CancellationToken cancellationToken = default);

    /// <summary>Validates and asks the host to commit the draft.</summary>
    ValueTask<StudioEditorCommitResult> CommitAsync(CancellationToken cancellationToken = default);

    /// <summary>Discards changes and closes the working copy.</summary>
    void Discard();
}
