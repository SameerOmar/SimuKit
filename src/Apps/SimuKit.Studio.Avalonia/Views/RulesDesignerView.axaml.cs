using Avalonia.Controls;
using SimuKit.Studio.ViewModels;

namespace SimuKit.Studio.Avalonia.Views;

/// <summary>Graphical rule, condition, action and response editor for the selected profile.</summary>
public partial class RulesDesignerView : UserControl
{
    /// <summary>Creates an empty rules editor view for Avalonia resource loading.</summary>
    public RulesDesignerView() => InitializeComponent();

    /// <summary>Creates the graphical rule editor bound to the production Studio shell.</summary>
    public RulesDesignerView(StudioShellViewModel shell)
    {
        ArgumentNullException.ThrowIfNull(shell);
        InitializeComponent();
        DataContext = shell;
    }
}
