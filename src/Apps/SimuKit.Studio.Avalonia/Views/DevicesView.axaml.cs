using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using SimuKit.Studio.ViewModels;

namespace SimuKit.Studio.Avalonia.Views;

/// <summary>Production workspace device inventory and runtime inspector.</summary>
public partial class DevicesView : UserControl
{
    /// <summary>Creates the view for Avalonia's compiled XAML resource loader.</summary>
    public DevicesView() => AvaloniaXamlLoader.Load(this);

    /// <summary>Creates the view bound to the production workspace and simulation services.</summary>
    public DevicesView(StudioShellViewModel shell) : this()
    {
        ArgumentNullException.ThrowIfNull(shell);
        DataContext = shell;
    }
}
