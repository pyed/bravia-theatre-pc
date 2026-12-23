using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace BraviaTheatre.UI.Controls;

/// <summary>
/// A settings row that is itself the switch: its Content is the title, and a click anywhere on it
/// turns it on or off.
/// </summary>
[TemplatePart(Name = ThumbPart, Type = typeof(TranslateTransform))]
public sealed class ToggleSwitch : CheckBox
{
    private const string ThumbPart = "PART_Thumb";
    private const double ThumbTravel = 20;

    public static readonly DependencyProperty DescriptionProperty = DependencyProperty.Register(
        nameof(Description), typeof(string), typeof(ToggleSwitch), new PropertyMetadata(null));

    public static readonly DependencyProperty GlyphProperty = DependencyProperty.Register(
        nameof(Glyph), typeof(string), typeof(ToggleSwitch), new PropertyMetadata(null));

    private TranslateTransform? _thumb;

    public string? Description
    {
        get => (string?)GetValue(DescriptionProperty);
        set => SetValue(DescriptionProperty, value);
    }

    public string? Glyph
    {
        get => (string?)GetValue(GlyphProperty);
        set => SetValue(GlyphProperty, value);
    }

    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        _thumb = GetTemplateChild(ThumbPart) as TranslateTransform;
        MoveThumb(animate: false);
    }

    protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.Property == IsCheckedProperty) MoveThumb(animate: IsVisible);
    }

    private void MoveThumb(bool animate)
    {
        if (_thumb != null)
            Motion.To(_thumb, TranslateTransform.XProperty, IsChecked == true ? ThumbTravel : 0, animate ? 150 : 0);
    }
}
