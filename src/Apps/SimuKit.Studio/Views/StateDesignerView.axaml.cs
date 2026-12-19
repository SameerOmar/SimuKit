using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SimuKit.Studio.ViewModels;
using System.Collections.Specialized;
using System.ComponentModel;

namespace SimuKit.Studio.Views;

/// <summary>Production Avalonia state, variable and event designer.</summary>
public partial class StateDesignerView : UserControl
{
    private StudioBehaviorStateViewModel? _draggedState;
    private Point _dragOrigin;
    private double _stateOriginX;
    private double _stateOriginY;
    private double _diagramScale = 1;
    private Vector _diagramOffset;
    private Point _panOrigin;
    private Vector _panOffsetOrigin;
    private bool _isPanning;
    private WorkspaceViewModel? _observedWorkspace;

    /// <summary>Creates an unbound state designer.</summary>
    public StateDesignerView() => AvaloniaXamlLoader.Load(this);

    /// <summary>Creates a state designer bound to the production shell.</summary>
    public StateDesignerView(StudioShellViewModel shell) : this() => DataContext = shell;

    private void ZoomInStateDiagram(object? sender, RoutedEventArgs e) => ZoomDiagram(1.2);

    private void ZoomOutStateDiagram(object? sender, RoutedEventArgs e) => ZoomDiagram(1 / 1.2);

    private void ResetStateDiagramView(object? sender, RoutedEventArgs e)
    {
        _diagramScale = 1;
        _diagramOffset = default;
        ApplyDiagramTransform();
    }

    private void ZoomDiagram(double factor)
    {
        Canvas? canvas = this.FindControl<Canvas>("StateDiagramCanvas");
        if (canvas is null) return;
        double nextScale = Math.Clamp(_diagramScale * factor, 0.5, 2.5);
        if (Math.Abs(nextScale - _diagramScale) < double.Epsilon) return;
        Point center = new(canvas.Bounds.Width / 2, canvas.Bounds.Height / 2);
        double ratio = nextScale / _diagramScale;
        _diagramOffset = new Vector(center.X - (center.X - _diagramOffset.X) * ratio,
            center.Y - (center.Y - _diagramOffset.Y) * ratio);
        _diagramScale = nextScale;
        ApplyDiagramTransform();
    }

    private void ApplyDiagramTransform()
    {
        Canvas? canvas = this.FindControl<Canvas>("StateDiagramCanvas");
        if (canvas is null) return;
        TransformGroup transform = new();
        transform.Children.Add(new ScaleTransform(_diagramScale, _diagramScale));
        transform.Children.Add(new TranslateTransform(_diagramOffset.X, _diagramOffset.Y));
        canvas.RenderTransform = transform;
        canvas.RenderTransformOrigin = new RelativePoint(0, 0, RelativeUnit.Relative);
        if (this.FindControl<TextBlock>("StateDiagramZoomLabel") is { } label)
            label.Text = $"{_diagramScale:P0}";
    }

    private void DiagramPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is not Canvas canvas) return;
        PointerPointProperties properties = e.GetCurrentPoint(canvas).Properties;
        if (!properties.IsMiddleButtonPressed && !properties.IsRightButtonPressed) return;
        _isPanning = true;
        _panOrigin = e.GetPosition(canvas);
        _panOffsetOrigin = _diagramOffset;
        e.Pointer.Capture(canvas);
        e.Handled = true;
    }

    private void DiagramPointerMoved(object? sender, PointerEventArgs e)
    {
        if (!_isPanning || sender is not Canvas canvas || e.Pointer.Captured != canvas) return;
        Point current = e.GetPosition(canvas);
        Vector delta = current - _panOrigin;
        _diagramOffset = new Vector(
            Math.Clamp(_panOffsetOrigin.X + delta.X, -canvas.Bounds.Width, canvas.Bounds.Width),
            Math.Clamp(_panOffsetOrigin.Y + delta.Y, -canvas.Bounds.Height, canvas.Bounds.Height));
        ApplyDiagramTransform();
        e.Handled = true;
    }

    private void DiagramPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (!_isPanning || sender is not Canvas canvas) return;
        if (e.Pointer.Captured == canvas) e.Pointer.Capture(null);
        _isPanning = false;
        e.Handled = true;
    }

    /// <inheritdoc />
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _observedWorkspace = (DataContext as StudioShellViewModel)?.Workspace;
        if (_observedWorkspace is not null)
        {
            _observedWorkspace.BehaviorStates.CollectionChanged += BehaviorStatesChanged;
            _observedWorkspace.StateTransitions.CollectionChanged += StateTransitionsChanged;
            foreach (StudioBehaviorStateViewModel state in _observedWorkspace.BehaviorStates) state.PropertyChanged += StateChanged;
        }
        Dispatcher.UIThread.Post(RebuildStateGraph);
    }

    /// <inheritdoc />
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        if (_observedWorkspace is not null)
        {
            _observedWorkspace.BehaviorStates.CollectionChanged -= BehaviorStatesChanged;
            _observedWorkspace.StateTransitions.CollectionChanged -= StateTransitionsChanged;
            foreach (StudioBehaviorStateViewModel state in _observedWorkspace.BehaviorStates) state.PropertyChanged -= StateChanged;
            _observedWorkspace = null;
        }
        base.OnDetachedFromVisualTree(e);
    }

    private void BehaviorStatesChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.OldItems is not null) foreach (StudioBehaviorStateViewModel state in e.OldItems) state.PropertyChanged -= StateChanged;
        if (e.NewItems is not null) foreach (StudioBehaviorStateViewModel state in e.NewItems) state.PropertyChanged += StateChanged;
        Dispatcher.UIThread.Post(RebuildStateGraph);
    }

    private void StateTransitionsChanged(object? sender, NotifyCollectionChangedEventArgs e) => Dispatcher.UIThread.Post(RebuildStateGraph);

    private void StateChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (sender is not StudioBehaviorStateViewModel state) return;
        if (e.PropertyName is nameof(StudioBehaviorStateViewModel.X) or nameof(StudioBehaviorStateViewModel.Y))
        {
            Canvas? canvas = this.FindControl<Canvas>("StateDiagramCanvas");
            Border? node = canvas?.Children.OfType<Border>().FirstOrDefault(item => ReferenceEquals(item.DataContext, state));
            if (node is not null)
            {
                Canvas.SetLeft(node, state.X);
                Canvas.SetTop(node, state.Y);
            }
        }
        else if (e.PropertyName is nameof(StudioBehaviorStateViewModel.Name) or nameof(StudioBehaviorStateViewModel.IsInitial) or nameof(StudioBehaviorStateViewModel.IsSelected))
            Dispatcher.UIThread.Post(RebuildStateGraph);
    }

    private void RebuildStateGraph()
    {
        Canvas? canvas = this.FindControl<Canvas>("StateDiagramCanvas");
        if (canvas is null || _observedWorkspace is null) return;
        canvas.Children.Clear();
        foreach (StudioBehaviorTransitionViewModel transition in _observedWorkspace.StateTransitions)
        {
            StateTransitionConnector connector = new() { Transition = transition, Width = Math.Max(canvas.Bounds.Width, 1100), Height = Math.Max(canvas.Bounds.Height, 250), IsHitTestVisible = false };
            canvas.Children.Add(connector);
        }
        foreach (StudioBehaviorStateViewModel state in _observedWorkspace.BehaviorStates)
        {
            Border node = new()
            {
                Width = 118, Height = 54, CornerRadius = new CornerRadius(6), Padding = new Thickness(8),
                Background = new SolidColorBrush(Color.Parse(state.IsSelected ? "#24354A" : "#1B2431")),
                BorderBrush = new SolidColorBrush(Color.Parse(state.IsInitial ? "#1478F2" : "#384454")),
                BorderThickness = new Thickness(state.IsInitial ? 2 : 1), DataContext = state
            };
            StackPanel content = new() { VerticalAlignment = global::Avalonia.Layout.VerticalAlignment.Center, Spacing = 3 };
            content.Children.Add(new TextBlock { Text = state.Name, HorizontalAlignment = global::Avalonia.Layout.HorizontalAlignment.Center, FontWeight = FontWeight.SemiBold });
            if (state.IsInitial)
            {
                TextBlock initialLabel = new() { Text = "Initial state", HorizontalAlignment = global::Avalonia.Layout.HorizontalAlignment.Center, Foreground = new SolidColorBrush(Color.Parse("#A4B2C5")) };
                App.BindFontSize(initialLabel, 10);
                content.Children.Add(initialLabel);
            }
            node.Child = content;
            node.PointerPressed += StateNodePointerPressed;
            node.PointerMoved += StateNodePointerMoved;
            node.PointerReleased += StateNodePointerReleased;
            Canvas.SetLeft(node, state.X);
            Canvas.SetTop(node, state.Y);
            ToolTip.SetTip(node, state.IsInitial ? $"{state.Name} · initial state" : state.Name);
            canvas.Children.Add(node);
        }
    }

    private void StateNodePointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is not Control control || control.DataContext is not StudioBehaviorStateViewModel state ||
            DataContext is not StudioShellViewModel shell || !e.GetCurrentPoint(control).Properties.IsLeftButtonPressed) return;
        foreach (StudioBehaviorStateViewModel item in shell.Workspace.BehaviorStates) item.IsSelected = ReferenceEquals(item, state);
        shell.Workspace.SelectedBehaviorState = state;
        _draggedState = state;
        _dragOrigin = e.GetPosition(StateDiagramCanvas);
        _stateOriginX = state.X;
        _stateOriginY = state.Y;
        e.Pointer.Capture(control);
        e.Handled = true;
    }

    private void StateNodePointerMoved(object? sender, PointerEventArgs e)
    {
        if (_draggedState is null || sender is not Control control || e.Pointer.Captured != control) return;
        Point current = e.GetPosition(StateDiagramCanvas);
        _draggedState.X = Math.Clamp(_stateOriginX + current.X - _dragOrigin.X, 0, Math.Max(0, StateDiagramCanvas.Bounds.Width - control.Bounds.Width));
        _draggedState.Y = Math.Clamp(_stateOriginY + current.Y - _dragOrigin.Y, 0, Math.Max(0, StateDiagramCanvas.Bounds.Height - control.Bounds.Height));
    }

    private void StateNodePointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (_draggedState is null) return;
        e.Pointer.Capture(null);
        _draggedState = null;
        e.Handled = true;
    }
}
