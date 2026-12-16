using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using SimuKit.Studio.ViewModels;

namespace SimuKit.Studio.Avalonia.Views;

/// <summary>Production Avalonia manager for provider availability, virtual port pairs and owned leases.</summary>
public partial class VirtualPortsView : UserControl
{
    /// <summary>Creates the view for XAML loading.</summary>
    public VirtualPortsView() => AvaloniaXamlLoader.Load(this);

    /// <summary>Creates the view bound to the production provider manager.</summary>
    public VirtualPortsView(StudioShellViewModel shell) : this()
    {
        ArgumentNullException.ThrowIfNull(shell);
        DataContext = shell;
    }
}
