using System.Text.Json;

namespace SimuKit.Studio.Extensions;

/// <summary>Host-owned validation and commit boundary for isolated editor documents.</summary>
public interface IStudioEditorDocumentHost
{
    /// <summary>Validates a draft before it can be committed.</summary>
    ValueTask<StudioEditorValidationResult> ValidateAsync(string documentId, JsonElement draft, CancellationToken cancellationToken);

    /// <summary>Commits a validated draft only when its source revision still matches.</summary>
    ValueTask<StudioEditorCommitResult> CommitAsync(string documentId, long expectedRevision, JsonElement draft, CancellationToken cancellationToken);
}
