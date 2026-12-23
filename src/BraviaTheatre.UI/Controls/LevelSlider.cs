using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace BraviaTheatre.UI.Controls;

/// <summary>
/// A slider that can be taken hold of anywhere: a press moves the level there, and the drag goes on
/// from that point. The theme's slider jumped to a press on its track and then ignored the drag, so
/// every drag had to start on the thumb.
/// </summary>
/// <remarks>
/// It draws itself, so the level can glide to a value that comes from the soundbar while a drag
/// stays under the pointer. Keyboard and automation behavior are those of <see cref="Slider"/>.
/// </remarks>
public sealed class LevelSlider : Slider
{
    private const double RailThickness = 4;
    // At the full width, the rail's end showed past the thumb's curve.
    private const double RailInset = 1;
    private const double ThumbRadius = 10;
    private const double RestingDotRadius = 5.5;
    private const double HoveredDotRadius = 7;
    private const double PressedDotRadius = 4.5;
    private const double OriginMarkHeight = 10;

    /// <summary>Where the fill starts, for a level that goes both ways; NaN fills from the left end.</summary>
    public static readonly DependencyProperty OriginProperty = DependencyProperty.Register(
        nameof(Origin), typeof(double), typeof(LevelSlider),
        new FrameworkPropertyMetadata(double.NaN, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty IsMutedProperty = DependencyProperty.Register(
        nameof(IsMuted), typeof(bool), typeof(LevelSlider), new FrameworkPropertyMetadata(false));

    public static readonly DependencyProperty ThumbBrushProperty = DependencyProperty.Register(
        nameof(ThumbBrush), typeof(Brush), typeof(LevelSlider),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ShowsThumbProperty = DependencyProperty.Register(
        nameof(ShowsThumb), typeof(bool), typeof(LevelSlider),
        new FrameworkPropertyMetadata(true, FrameworkPropertyMetadataOptions.AffectsRender));

    private static readonly DependencyProperty ShownValueProperty = DependencyProperty.Register(
        nameof(ShownValue), typeof(double), typeof(LevelSlider),
        new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.AffectsRender));

    private static readonly DependencyProperty DotRadiusProperty = DependencyProperty.Register(
        nameof(DotRadius), typeof(double), typeof(LevelSlider),
        new FrameworkPropertyMetadata(RestingDotRadius, FrameworkPropertyMetadataOptions.AffectsRender));

    static LevelSlider()
    {
        // The rail and the fill, in the style's terms.
        BackgroundProperty.OverrideMetadata(typeof(LevelSlider),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
        ForegroundProperty.OverrideMetadata(typeof(LevelSlider),
            new FrameworkPropertyMetadata(SystemColors.HighlightBrush,
                FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.Inherits));
        BorderBrushProperty.OverrideMetadata(typeof(LevelSlider),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
        MinimumProperty.OverrideMetadata(typeof(LevelSlider),
            new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.AffectsRender));
        MaximumProperty.OverrideMetadata(typeof(LevelSlider),
            new FrameworkPropertyMetadata(10d, FrameworkPropertyMetadataOptions.AffectsRender));
    }

    public LevelSlider()
    {
        // Touch waits for a possible press-and-hold before it reports a press, which made a drag lag.
        Stylus.SetIsPressAndHoldEnabled(this, false);
        Stylus.SetIsFlicksEnabled(this, false);
    }

    /// <summary>Raised when a drag ends for any reason, so the owner can show the soundbar's value.</summary>
    public event EventHandler? DragEnded;

    public double Origin
    {
        get => (double)GetValue(OriginProperty);
        set => SetValue(OriginProperty, value);
    }

    public bool IsMuted
    {
        get => (bool)GetValue(IsMutedProperty);
        set => SetValue(IsMutedProperty, value);
    }

    public Brush? ThumbBrush
    {
        get => (Brush?)GetValue(ThumbBrushProperty);
        set => SetValue(ThumbBrushProperty, value);
    }

    /// <summary>False for a level that is only shown, with nothing to take hold of.</summary>
    public bool ShowsThumb
    {
        get => (bool)GetValue(ShowsThumbProperty);
        set => SetValue(ShowsThumbProperty, value);
    }

    /// <summary>End jumps to full volume from anywhere, which is too easy to press by accident.</summary>
    public bool IgnoresEndKey { get; set; }

    public bool IsDragging { get; private set; }

    private double ShownValue => (double)GetValue(ShownValueProperty);
    private double DotRadius => (double)GetValue(DotRadiusProperty);

    protected override void OnMaximizeValue()
    {
        if (!IgnoresEndKey) base.OnMaximizeValue();
    }

    protected override void OnValueChanged(double oldValue, double newValue)
    {
        base.OnValueChanged(oldValue, newValue);
        if (IsDragging || !IsVisible)
            Motion.Set(this, ShownValueProperty, newValue);
        else
            Motion.To(this, ShownValueProperty, newValue, 140);
    }

    // Before the bubbling event: Slider marks that one handled when it takes the focus, so the first
    // press on a slider without the focus never reached OnMouseLeftButtonDown.
    protected override void OnPreviewMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnPreviewMouseLeftButtonDown(e);
        if (e.Handled || !CaptureMouse()) return;

        e.Handled = true;
        Focus();
        BeginDrag();
        MoveTo(e.GetPosition(this).X);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (IsDragging) MoveTo(e.GetPosition(this).X);
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (!IsDragging) return;
        e.Handled = true;
        ReleaseMouseCapture();
    }

    // A drag can end without a mouse-up, for example when the flyout hides in the middle of it.
    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        EndDrag();
    }

    protected override void OnMouseEnter(MouseEventArgs e)
    {
        base.OnMouseEnter(e);
        AnimateDot();
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        AnimateDot();
    }

    internal void BeginDrag()
    {
        IsDragging = true;
        AnimateDot();
    }

    private void EndDrag()
    {
        if (!IsDragging) return;
        IsDragging = false;
        AnimateDot();
        DragEnded?.Invoke(this, EventArgs.Empty);
    }

    private void AnimateDot() => Motion.To(this, DotRadiusProperty,
        IsDragging ? PressedDotRadius : IsMouseOver ? HoveredDotRadius : RestingDotRadius, 120);

    private void MoveTo(double x) => SetCurrentValue(ValueProperty, Math.Round(ValueAt(x, ActualWidth, Minimum, Maximum)));

    /// <summary>The value under a point; the thumb's centre travels between its two ends.</summary>
    internal static double ValueAt(double x, double width, double minimum, double maximum)
    {
        var travel = width - (2 * ThumbRadius);
        return travel <= 0
            ? minimum
            : minimum + (Math.Clamp((x - ThumbRadius) / travel, 0, 1) * (maximum - minimum));
    }

    internal static double PositionOf(double value, double width, double minimum, double maximum)
    {
        var travel = Math.Max(0, width - (2 * ThumbRadius));
        return maximum <= minimum
            ? ThumbRadius
            : ThumbRadius + (Math.Clamp((value - minimum) / (maximum - minimum), 0, 1) * travel);
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        var width = ActualWidth;
        var middle = ActualHeight / 2;

        // The whole height takes the pointer, not only what is painted.
        drawingContext.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, width, ActualHeight));

        if (!ShowsThumb)
        {
            var share = Maximum > Minimum ? Math.Clamp((ShownValue - Minimum) / (Maximum - Minimum), 0, 1) : 0;
            DrawBar(drawingContext, Background, 0, width, middle);
            DrawBar(drawingContext, Foreground, 0, share * width, middle);
            return;
        }

        var thumb = PositionOf(ShownValue, width, Minimum, Maximum);
        var hasOrigin = !double.IsNaN(Origin);
        var start = hasOrigin ? PositionOf(Origin, width, Minimum, Maximum) : RailInset;

        DrawBar(drawingContext, Background, RailInset, width - RailInset, middle);
        if (hasOrigin)
        {
            drawingContext.DrawRoundedRectangle(Background, null,
                new Rect(start - 1, middle - (OriginMarkHeight / 2), 2, OriginMarkHeight), 1, 1);
        }
        DrawBar(drawingContext, Foreground, Math.Min(start, thumb), Math.Max(start, thumb), middle);

        var centre = new Point(thumb, middle);
        drawingContext.DrawEllipse(ThumbBrush, new Pen(BorderBrush, 1), centre, ThumbRadius - 0.5, ThumbRadius - 0.5);
        drawingContext.DrawEllipse(Foreground, null, centre, DotRadius, DotRadius);
    }

    private static void DrawBar(DrawingContext drawingContext, Brush? brush, double left, double right, double middle) =>
        drawingContext.DrawRoundedRectangle(brush, null,
            new Rect(left, middle - (RailThickness / 2), Math.Max(0, right - left), RailThickness),
            RailThickness / 2,
            RailThickness / 2);
}
