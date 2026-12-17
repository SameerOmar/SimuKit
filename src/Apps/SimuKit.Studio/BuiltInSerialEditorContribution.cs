using SimuKit.Studio.Extensions;

namespace SimuKit.Studio;

/// <summary>Declares the built-in serial editor for trusted static composition.</summary>
internal sealed class BuiltInSerialEditorContribution : IStudioEditorContribution
{
    /// <inheritdoc />
    public StudioEditorDescriptor Descriptor { get; } = new("studio.editor.serial", "Serial Simulator Editor", "simulator-profile", 10);
}
