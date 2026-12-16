using SimuKit.Studio.Extensions;

namespace SimuKit.Studio.Avalonia;

/// <summary>Declares the built-in serial editor for trusted static composition.</summary>
internal sealed class BuiltInSerialEditorContribution : IStudioEditorContribution
{
    /// <inheritdoc />
    public StudioEditorDescriptor Descriptor { get; } = new("studio.editor.serial", "Serial Device Editor", "device-profile", 10);
}
