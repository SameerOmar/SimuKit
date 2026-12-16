using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using SimuKit.Studio.ViewModels;

namespace SimuKit.Studio.Avalonia.Views;

/// <summary>Graphical protocol and packet-field designer backed by the shared Studio workspace model.</summary>
public partial class ProtocolDesignerView : UserControl
{
    /// <summary>Creates the protocol designer view.</summary>
    public ProtocolDesignerView() => AvaloniaXamlLoader.Load(this);

    /// <summary>Creates a protocol designer bound to the production Studio shell and protocol services.</summary>
    public ProtocolDesignerView(StudioShellViewModel shell) : this()
    {
        ArgumentNullException.ThrowIfNull(shell);
        DataContext = shell;
    }
}
