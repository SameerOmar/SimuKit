using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using SimuKit.Studio.ViewModels;

namespace SimuKit.Studio.Avalonia.Views;

/// <summary>Production scenario workflow editor.</summary>
public partial class ScenariosView : UserControl
{
    /// <summary>Creates the view for XAML loading.</summary>
    public ScenariosView() => AvaloniaXamlLoader.Load(this);

    /// <summary>Creates the view bound to the production shell.</summary>
    public ScenariosView(StudioShellViewModel shell) : this() => DataContext = shell;
}
