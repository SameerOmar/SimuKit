using Avalonia.Controls;
using SimuKit.Studio.Contracts;
using SimuKit.Studio.Extensions;
using SimuKit.Studio.ViewModels;
using SimuKit.Studio.Views;

namespace SimuKit.Studio;

/// <summary>Avalonia presenter for the built-in graphical Serial profile editor.</summary>
internal sealed class BuiltInSerialEditorPresenter(
    StudioShellViewModel shell,
    SerialEditorDocumentSessionFactory sessionFactory) : IAvaloniaStudioEditorPresenter
{
    public string EditorId => "studio.editor.serial";

    public Control CreateView(IStudioEditorDocumentSession document)
    {
        ArgumentNullException.ThrowIfNull(document);
        return new SerialEditorView(shell, document, sessionFactory);
    }
}
