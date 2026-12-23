using System.Windows;
using System.Windows.Media;
using BraviaTheatre.UI.Services;

namespace BraviaTheatre.Tests;

public class ContrastColorsTests(WpfApplicationFixture wpf)
{
    [Fact]
    public void ContrastThemeGetsItsOwnColorsAndTheThemeItsOwnBack() => wpf.Run(() =>
    {
#pragma warning disable WPF0001 // Setting a window's theme in code is still marked experimental.
        var window = new Window { ThemeMode = ThemeMode.Dark };
#pragma warning restore WPF0001
        try
        {
            var keys = ContrastColors.Corrections.SelectMany(correction => correction.Keys).ToArray();
            // A key that the theme does not have would correct nothing.
            var themeColors = keys.Select(key => Assert.IsType<SolidColorBrush>(window.TryFindResource(key)).Color).ToArray();

            ContrastColors.Apply(window, highContrast: true);
            ContrastColors.Apply(window, highContrast: true);
            Assert.Equal(SystemColors.HighlightColor, ColorOf("AccentFillColorDefaultBrush"));
            Assert.Equal(SystemColors.HighlightTextColor, ColorOf("TextOnAccentFillColorPrimaryBrush"));
            Assert.Equal(SystemColors.GrayTextColor, ColorOf("ControlStrongFillColorDisabledBrush"));

            ContrastColors.Apply(window, highContrast: false);
            Assert.Equal(themeColors, keys.Select(ColorOf));
        }
        finally
        {
            window.Close();
        }

        Color ColorOf(string key) => Assert.IsType<SolidColorBrush>(window.FindResource(key)).Color;
    });
}
