using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using SimuKit.Studio.ViewModels;

namespace SimuKit.Studio.Avalonia.Views;

/// <summary>Production Avalonia editor for saved fault definitions and runtime instances.</summary>
public partial class FaultInjectionView : UserControl
{
    /// <summary>Creates the view for XAML loading.</summary>
    public FaultInjectionView() => AvaloniaXamlLoader.Load(this);

    /// <summary>Creates the fault screen bound to the production workspace and simulation services.</summary>
    public FaultInjectionView(StudioShellViewModel shell) : this()
    {
        ArgumentNullException.ThrowIfNull(shell);
        DataContext = shell;
    }
}
