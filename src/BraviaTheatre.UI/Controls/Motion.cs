using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace BraviaTheatre.UI.Controls;

/// <summary>
/// Short transitions that go straight to their end when Windows has animation effects turned off.
/// Storyboards in a template cannot check that, so the controls animate from code.
/// </summary>
internal static class Motion
{
    private static readonly CubicEase Ease = CreateEase();

    public static bool IsEnabled => SystemParameters.ClientAreaAnimation;

    /// <summary>Moves a property from wherever it is now, also in the middle of another move.</summary>
    public static void To<T>(T target, DependencyProperty property, double value, int milliseconds)
        where T : DependencyObject, IAnimatable
    {
        if (!IsEnabled || milliseconds <= 0)
        {
            Set(target, property, value);
            return;
        }

        target.BeginAnimation(property, new DoubleAnimation(value, TimeSpan.FromMilliseconds(milliseconds))
        {
            EasingFunction = Ease
        });
    }

    public static void To(GradientStop stop, Color color, int milliseconds)
    {
        if (!IsEnabled || milliseconds <= 0)
        {
            stop.BeginAnimation(GradientStop.ColorProperty, null);
            stop.Color = color;
            return;
        }

        stop.BeginAnimation(GradientStop.ColorProperty, new ColorAnimation(color, TimeSpan.FromMilliseconds(milliseconds)));
    }

    /// <summary>Sets a property at once and ends any move of it.</summary>
    public static void Set<T>(T target, DependencyProperty property, double value)
        where T : DependencyObject, IAnimatable
    {
        target.BeginAnimation(property, null);
        target.SetValue(property, value);
    }

    private static CubicEase CreateEase()
    {
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        ease.Freeze();
        return ease;
    }
}
