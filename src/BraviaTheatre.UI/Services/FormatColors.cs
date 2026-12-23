using System.Windows.Media;

namespace BraviaTheatre.UI.Services;

/// <summary>The color each family of sound formats lights the flyout's status card with.</summary>
internal static class FormatColors
{
    public static Color? For(string badgeKind) => badgeKind switch
    {
        "atmos" or "atmos_truehd" => Color.FromRgb(0x7A, 0x8C, 0xFF),
        "truehd" or "ddplus" or "dd" => Color.FromRgb(0x6F, 0x9B, 0xE0),
        "dtsx" or "dtshd" or "dts" => Color.FromRgb(0xFF, 0x9A, 0x3D),
        "imax" => Color.FromRgb(0x1E, 0x8B, 0xFF),
        "lpcm" => Color.FromRgb(0x4F, 0xB0, 0xD8),
        "aac" => Color.FromRgb(0x5F, 0xBF, 0xA6),
        "dsd" => Color.FromRgb(0xA0, 0x7C, 0xFF),
        "360ra" => Color.FromRgb(0x00, 0xC2, 0xCB),
        _ => null
    };
}
