using System;
using System.Windows;
using System.Windows.Media;

namespace BraviaTheatre.UI.Services;

/// <summary>
/// Corrects WPF's colors for Windows contrast themes. Its dictionary fills buttons with the user's
/// accent color, which belongs to no contrast theme, and writes on it in the window's text color:
/// unreadable in the light ones. It also paints rails and hover surfaces in the color behind them,
/// so a slider had no rail and nothing reacted to the pointer.
/// </summary>
internal static class ContrastColors
{
    internal static readonly (string[] Keys, Func<Brush> Brush)[] Corrections =
    [
        (["AccentFillColorDefaultBrush", "AccentFillColorSecondaryBrush", "AccentFillColorTertiaryBrush"],
            () => SystemColors.HighlightBrush),
        (["TextOnAccentFillColorPrimaryBrush"], () => SystemColors.HighlightTextBrush),
        (["AccentTextFillColorPrimaryBrush"], () => SystemColors.HotTrackBrush),
        (["ControlStrongFillColorDefaultBrush"], () => SystemColors.WindowTextBrush),
        (["ControlStrongFillColorDisabledBrush", "ControlAltFillColorQuarternaryBrush"], () => SystemColors.GrayTextBrush),
        // The text on these keeps its color, so they stay close to the background.
        (["SubtleFillColorSecondaryBrush", "ControlFillColorSecondaryBrush"], () => FaintHighlight(0.3)),
        (["SubtleFillColorTertiaryBrush", "ControlFillColorTertiaryBrush"], () => FaintHighlight(0.45))
    ];

    /// <summary>Corrects the window's colors, or gives it the theme's back when no contrast theme is on.</summary>
    public static void Apply(Window window, bool highContrast)
    {
        var dictionaries = window.Resources.MergedDictionaries;
        for (var i = dictionaries.Count - 1; i >= 0; i--)
        {
            if (dictionaries[i] is CorrectedColors) dictionaries.RemoveAt(i);
        }

        if (!highContrast) return;

        // Made anew each time: the colors change when another contrast theme is chosen. The last
        // dictionary wins, and WPF puts the theme's first.
        var corrected = new CorrectedColors();
        foreach (var (keys, brush) in Corrections)
        {
            foreach (var key in keys)
                corrected[key] = brush();
        }
        dictionaries.Add(corrected);
    }

    private static SolidColorBrush FaintHighlight(double opacity)
    {
        var brush = new SolidColorBrush(SystemColors.HighlightColor) { Opacity = opacity };
        brush.Freeze();
        return brush;
    }

    private sealed class CorrectedColors : ResourceDictionary;
}
