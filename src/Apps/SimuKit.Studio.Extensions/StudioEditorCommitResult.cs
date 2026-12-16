namespace SimuKit.Studio.Extensions;

/// <summary>Result of a host-controlled editor document commit.</summary>
public enum StudioEditorCommitResult
{
    /// <summary>The host validated and committed the draft.</summary>
    Committed,
    /// <summary>Validation rejected the draft.</summary>
    Invalid,
    /// <summary>The source changed after this editor document was opened.</summary>
    Conflict,
    /// <summary>The editor document was discarded or has already been disposed.</summary>
    Closed
}
