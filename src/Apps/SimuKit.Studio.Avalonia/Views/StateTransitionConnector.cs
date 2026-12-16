using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using SimuKit.Studio.ViewModels;
using System.ComponentModel;
using System.Globalization;

namespace SimuKit.Studio.Avalonia.Views;

/// <summary>Draws a state transition line, arrowhead and trigger label in the Avalonia diagram.</summary>
public sealed class StateTransitionConnector : Control
{
    private bool _isAttached;
    /// <summary>Transition represented by this connector.</summary>
    public static readonly StyledProperty<StudioBehaviorTransitionViewModel?> TransitionProperty =
        AvaloniaProperty.Register<StateTransitionConnector, StudioBehaviorTransitionViewModel?>(nameof(Transition));

    /// <summary>Gets or sets the transition represented by this connector.</summary>
    public StudioBehaviorTransitionViewModel? Transition
    {
        get => GetValue(TransitionProperty);
        set => SetValue(TransitionProperty, value);
    }

    static StateTransitionConnector() => TransitionProperty.Changed.AddClassHandler<StateTransitionConnector>((control, args) => control.TransitionChanged(args));

    private void TransitionChanged(AvaloniaPropertyChangedEventArgs args)
    {
        if (_isAttached && args.OldValue is StudioBehaviorTransitionViewModel oldTransition) oldTransition.PropertyChanged -= TransitionPropertyChanged;
        if (_isAttached && args.NewValue is StudioBehaviorTransitionViewModel newTransition) newTransition.PropertyChanged += TransitionPropertyChanged;
        InvalidateVisual();
    }

    /// <inheritdoc />
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _isAttached = true;
        if (Transition is { } transition) transition.PropertyChanged += TransitionPropertyChanged;
    }

    /// <inheritdoc />
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        if (Transition is { } transition) transition.PropertyChanged -= TransitionPropertyChanged;
        _isAttached = false;
        base.OnDetachedFromVisualTree(e);
    }

    private void TransitionPropertyChanged(object? sender, PropertyChangedEventArgs e) => InvalidateVisual();

    /// <inheritdoc />
    public override void Render(DrawingContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        base.Render(context);
        if (Transition is not { } transition) return;
        Point start = new(transition.Source.X + 118, transition.Source.Y + 27);
        Point end = new(transition.Target.X, transition.Target.Y + 27);
        if (Math.Abs(start.X - end.X) < 2 && Math.Abs(start.Y - end.Y) < 2) return;
        Vector direction = end - start;
        Vector normal = direction.Length > 0 ? new Vector(-direction.Y, direction.X).Normalize() : new Vector(0, 1);
        double laneOffset = transition.Lane * 8;
        start += normal * laneOffset;
        end += normal * laneOffset;
        Pen pen = new(Brush.Parse("#719BCC"), 2);
        context.DrawLine(pen, start, end);
        direction = end - start;
        if (direction.Length > 0)
        {
            direction = direction.Normalize();
            Vector arrowNormal = new(-direction.Y, direction.X);
            Point tip = end;
            Point basePoint = end - direction * 9;
            StreamGeometry arrow = new();
            using (StreamGeometryContext geometry = arrow.Open())
            {
                geometry.BeginFigure(tip, true);
                geometry.LineTo(basePoint + arrowNormal * 4);
                geometry.LineTo(basePoint - arrowNormal * 4);
                geometry.EndFigure(true);
            }
            context.DrawGeometry(pen.Brush, null, arrow);
        }
        if (transition.ShowLabel)
        {
            FormattedText label = new(transition.Trigger, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
                new Typeface("Segoe UI"), 10, Brush.Parse("#A4B2C5"));
            Point labelPosition = new((start.X + end.X - label.Width) / 2, (start.Y + end.Y) / 2 - 16 - transition.LabelLane * 11);
            context.DrawText(label, labelPosition);
        }
    }
}
