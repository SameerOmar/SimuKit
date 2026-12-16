namespace SimuKit.Studio.Extensions;

/// <summary>Optional portable JSON Schema for a contribution's document-level graphical fallback.</summary>
/// <remarks>The schema describes document properties. Supported scalar properties are generated recursively through object properties; arrays and unsupported types remain editable in advanced JSON.</remarks>
public interface IStudioEditorSchemaContribution : IStudioEditorContribution
{
    /// <summary>Gets the JSON Schema document used to generate fallback fields.</summary>
    string DocumentSchemaJson { get; }
}
