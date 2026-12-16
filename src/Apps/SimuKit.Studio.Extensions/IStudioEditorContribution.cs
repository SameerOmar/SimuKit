namespace SimuKit.Studio.Extensions;

/// <summary>Describes one editor capability without exposing a desktop UI framework.</summary>
public interface IStudioEditorContribution
{
    /// <summary>Gets the stable metadata used for navigation and presenter matching.</summary>
    StudioEditorDescriptor Descriptor { get; }
}
