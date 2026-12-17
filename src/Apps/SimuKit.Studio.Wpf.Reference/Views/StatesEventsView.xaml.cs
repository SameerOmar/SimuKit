using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using SimuKit.Studio.ViewModels;

namespace SimuKit.Studio.Views;

/// <summary>Interactive production state diagram and event editor.</summary>
public partial class StatesEventsView : UserControl
{
    /// <summary>Loads the state and event designer visual tree.</summary>
    public StatesEventsView() => InitializeComponent();

    private void StateNode_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is Thumb { DataContext: StudioBehaviorStateViewModel state } && DataContext is StudioShellViewModel shell)
            shell.Workspace.SelectedBehaviorState = state;
    }

    private void StateNode_DragDelta(object sender, DragDeltaEventArgs e)
    {
        if (sender is Thumb { DataContext: StudioBehaviorStateViewModel state })
        {
            state.X = Math.Max(0, state.X + e.HorizontalChange);
            state.Y = Math.Max(0, state.Y + e.VerticalChange);
        }
    }
}
