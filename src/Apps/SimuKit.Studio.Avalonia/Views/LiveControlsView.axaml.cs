using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using SimuKit.Studio.ViewModels;

namespace SimuKit.Studio.Avalonia.Views;

/// <summary>Live runtime device state and control surface.</summary>
public partial class LiveControlsView : UserControl
{
    /// <summary>Creates the view for Avalonia XAML loading.</summary>
    public LiveControlsView() => AvaloniaXamlLoader.Load(this);

    /// <summary>Creates the view bound to the production Studio shell and simulation services.</summary>
    public LiveControlsView(StudioShellViewModel shell) : this()
    {
        ArgumentNullException.ThrowIfNull(shell);
        DataContext = shell;
    }
}
