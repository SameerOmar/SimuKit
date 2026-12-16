using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using SimuKit.Studio.ViewModels;

namespace SimuKit.Studio.Avalonia.Views;

/// <summary>Production extension catalog, schema form and explicit trust screen.</summary>
public partial class PluginsView : UserControl
{
    /// <summary>Creates the view for XAML loading.</summary>
    public PluginsView() => AvaloniaXamlLoader.Load(this);

    /// <summary>Creates the view bound to host-discovered production extensions.</summary>
    public PluginsView(StudioShellViewModel shell) : this()
    {
        ArgumentNullException.ThrowIfNull(shell);
        DataContext = shell;
    }
}
