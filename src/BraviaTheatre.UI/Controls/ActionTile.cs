using System;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace BraviaTheatre.UI.Controls;

/// <summary>A sound mode in the flyout: an icon over its name, filled with the accent color when on.</summary>
/// <remarks>The template gives every icon the same slot, so the names line up whatever the icon's size.</remarks>
[TemplatePart(Name = AccentPart, Type = typeof(UIElement))]
[TemplatePart(Name = ScalePart, Type = typeof(ScaleTransform))]
public sealed class ActionTile : ToggleButton
{
    private const string AccentPart = "PART_Accent";
    private const string ScalePart = "PART_Scale";

    public static readonly DependencyProperty LabelProperty = DependencyProperty.Register(
        nameof(Label), typeof(string), typeof(ActionTile), new PropertyMetadata(string.Empty));

    private UIElement? _accent;
    private ScaleTransform? _scale;

    /// <summary>
    /// Raised when the user asks for a change, by pointer, keyboard or screen reader. The tile does
    /// not flip by itself: it shows what the soundbar's state says, and a tile that flipped on every
    /// click stayed wrong when the command could not be sent.
    /// </summary>
    public event EventHandler? ToggleRequested;

    public string Label
    {
        get => (string)GetValue(LabelProperty);
        set => SetValue(LabelProperty, value);
    }

    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        _accent = GetTemplateChild(AccentPart) as UIElement;
        _scale = GetTemplateChild(ScalePart) as ScaleTransform;
        ShowAccent(animate: false);
    }

    protected override void OnToggle() => ToggleRequested?.Invoke(this, EventArgs.Empty);

    protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.Property == IsCheckedProperty || e.Property == IsEnabledProperty)
            ShowAccent(animate: IsVisible);
    }

    protected override void OnIsPressedChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnIsPressedChanged(e);
        if (_scale == null) return;
        Motion.To(_scale, ScaleTransform.ScaleXProperty, IsPressed ? 0.97 : 1, IsPressed ? 60 : 160);
        Motion.To(_scale, ScaleTransform.ScaleYProperty, IsPressed ? 0.97 : 1, IsPressed ? 60 : 160);
    }

    // A disabled tile does not glow: the soundbar is off or away, so nothing is on.
    private void ShowAccent(bool animate)
    {
        if (_accent == null) return;
        Motion.To(_accent, OpacityProperty, IsChecked == true && IsEnabled ? 1 : 0, animate ? 130 : 0);
    }
}
