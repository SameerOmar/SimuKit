using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using SimuKit.Studio.ViewModels;

namespace SimuKit.Studio.Avalonia.Views;

/// <summary>Production report inspection and export screen.</summary>
public partial class TestSessionsView : UserControl
{
    /// <summary>Creates the view for XAML loading.</summary>
    public TestSessionsView() => AvaloniaXamlLoader.Load(this);

    /// <summary>Creates the view bound to the production shell.</summary>
    public TestSessionsView(StudioShellViewModel shell) : this() => DataContext = shell;
}
