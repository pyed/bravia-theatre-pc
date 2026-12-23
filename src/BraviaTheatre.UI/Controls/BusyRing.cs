using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace BraviaTheatre.UI.Controls;

/// <summary>A turning arc while the app looks for the soundbar. It moves only while it is on screen.</summary>
public sealed class BusyRing : FrameworkElement
{
    private const double Thickness = 2;

    public static readonly DependencyProperty StrokeProperty = DependencyProperty.Register(
        nameof(Stroke), typeof(Brush), typeof(BusyRing),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    private readonly RotateTransform _rotation = new();

    public BusyRing()
    {
        RenderTransformOrigin = new Point(0.5, 0.5);
        RenderTransform = _rotation;
        IsHitTestVisible = false;
        IsVisibleChanged += (_, _) => Turn(IsVisible);
    }

    public Brush? Stroke
    {
        get => (Brush?)GetValue(StrokeProperty);
        set => SetValue(StrokeProperty, value);
    }

    private void Turn(bool visible) => _rotation.BeginAnimation(RotateTransform.AngleProperty, visible && Motion.IsEnabled
        ? new DoubleAnimation(0, 360, TimeSpan.FromSeconds(1)) { RepeatBehavior = RepeatBehavior.Forever }
        : null);

    protected override void OnRender(DrawingContext drawingContext)
    {
        var radius = (Math.Min(ActualWidth, ActualHeight) - Thickness) / 2;
        if (radius <= 0 || Stroke == null) return;

        // Three quarters of a circle, starting at the top.
        var centre = new Point(ActualWidth / 2, ActualHeight / 2);
        var arc = new StreamGeometry();
        using (var context = arc.Open())
        {
            context.BeginFigure(new Point(centre.X, centre.Y - radius), isFilled: false, isClosed: false);
            context.ArcTo(new Point(centre.X - radius, centre.Y), new Size(radius, radius), 0,
                isLargeArc: true, SweepDirection.Clockwise, isStroked: true, isSmoothJoin: true);
        }
        arc.Freeze();

        drawingContext.DrawGeometry(null, new Pen(Stroke, Thickness)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round
        }, arc);
    }
}
