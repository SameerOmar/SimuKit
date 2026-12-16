using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using SimuKit.Studio.ViewModels;

namespace SimuKit.Studio.Avalonia.Views;

/// <summary>Production workspace and device profile management route.</summary>
public partial class ProfilesView : UserControl
{
    /// <summary>Creates the view for Avalonia's compiled XAML resource loader.</summary>
    public ProfilesView() => AvaloniaXamlLoader.Load(this);

    /// <summary>Creates the view bound to the production workspace services and commands.</summary>
    public ProfilesView(StudioShellViewModel shell) : this()
    {
        ArgumentNullException.ThrowIfNull(shell);
        DataContext = shell;
    }
}
