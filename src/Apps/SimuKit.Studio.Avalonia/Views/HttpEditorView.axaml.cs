using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using SimuKit.Studio.ViewModels;

namespace SimuKit.Studio.Avalonia.Views;

/// <summary>HTTP endpoint configuration and active-simulation request inspector.</summary>
public partial class HttpEditorView : UserControl
{
    /// <summary>Creates the HTTP editor view.</summary>
    public HttpEditorView() => AvaloniaXamlLoader.Load(this);

    /// <summary>Creates the HTTP editor bound to the production Studio shell.</summary>
    public HttpEditorView(StudioShellViewModel shell) : this()
    {
        ArgumentNullException.ThrowIfNull(shell);
        DataContext = shell;
    }
}
