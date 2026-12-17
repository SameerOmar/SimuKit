using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using SimuKit.Studio.ViewModels;

namespace SimuKit.Studio.Views;

/// <summary>Production workspace simulator inventory and runtime inspector.</summary>
public partial class SimulatorsView : UserControl
{
    /// <summary>Creates the view for Avalonia's compiled XAML resource loader.</summary>
    public SimulatorsView() => AvaloniaXamlLoader.Load(this);

    /// <summary>Creates the view bound to the production workspace and simulation services.</summary>
    public SimulatorsView(StudioShellViewModel shell) : this()
    {
        ArgumentNullException.ThrowIfNull(shell);
        DataContext = shell;
    }
}
