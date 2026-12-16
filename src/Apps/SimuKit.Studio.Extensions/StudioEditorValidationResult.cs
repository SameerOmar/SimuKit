namespace SimuKit.Studio.Extensions;

/// <summary>Validation outcome for an isolated editor document.</summary>
/// <param name="Diagnostics">Human-readable validation diagnostics.</param>
public sealed record StudioEditorValidationResult(IReadOnlyList<string> Diagnostics)
{
    /// <summary>Gets whether the document can be committed.</summary>
    public bool IsValid => Diagnostics.Count == 0;
}
