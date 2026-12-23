using System;
using System.Collections.Concurrent;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using BraviaTheatre.Core.Models;
using Microsoft.Win32;
using static BraviaTheatre.UI.Services.NativeMethods;
using Bitmap = System.Drawing.Bitmap;
using GdiColor = System.Drawing.Color;
using Graphics = System.Drawing.Graphics;
using GraphicsUnit = System.Drawing.GraphicsUnit;
using Pen = System.Drawing.Pen;
using Rectangle = System.Drawing.Rectangle;
using SolidBrush = System.Drawing.SolidBrush;

namespace BraviaTheatre.UI.Services;

/// <summary>One picture of the tray icon: the format's badge or the soundbar, and what is laid over it.</summary>
/// <param name="Picture">A badge kind, or <see cref="Soundbar"/>.</param>
/// <param name="Size">In pixels, as the taskbar draws it.</param>
/// <param name="Ink">The colour of the soundbar; badges have colours of their own.</param>
/// <param name="Dimmed">Faint, while there is no soundbar to control.</param>
/// <param name="Muted">Marked, while the soundbar is muted.</param>
internal readonly record struct TrayIconLook(
    string Picture,
    int Size,
    GdiColor Ink = default,
    bool Dimmed = false,
    bool Muted = false)
{
    /// <summary>
    /// A drawing of the soundbar, for when there is no format to show. The idle badge is grey letters
    /// on black, which nobody could make out on a dark taskbar.
    /// </summary>
    public const string Soundbar = "soundbar";

    public static TrayIconLook For(SoundbarState state, int size, GdiColor ink)
    {
        // Off or away it plays nothing, and what it last said about being muted no longer counts.
        if (!state.Connected || !state.Power)
            return new TrayIconLook(Soundbar, size, ink, Dimmed: true);

        return state.CodecBadgeKind == "idle"
            ? new TrayIconLook(Soundbar, size, ink, Muted: state.Mute)
            : new TrayIconLook(state.CodecBadgeKind, size, Muted: state.Mute);
    }
}

public static class IconHelper
{
    private const string PersonalizeKey = @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
    private const int SmCxIcon = 11;
    private const int SmCxSmIcon = 49;
    private const float DimmedOpacity = 0.45f;

    // The artwork is in this assembly, whichever executable asks for it.
    private static readonly string IconFolder =
        $"pack://application:,,,/{typeof(IconHelper).Assembly.GetName().Name};component/Assets/Icons/";

    private static readonly ConcurrentDictionary<string, ImageSource> ImageCache = new();
    private static readonly ConcurrentDictionary<TrayIconLook, System.Drawing.Icon> IconCache = new();

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindow(string className, string? windowName);

    [DllImport("user32.dll")]
    private static extern int GetSystemMetricsForDpi(int index, uint dpi);

    [DllImport("user32.dll")]
    private static extern uint GetDpiForSystem();

    public static ImageSource? GetImageSource(string badgeKind)
    {
        var key = NormalizeBadgeKind(badgeKind);
        if (ImageCache.TryGetValue(key, out var cached)) return cached;

        var image = TryLoadImage(key) ?? (key == "idle" ? null : TryLoadImage("idle"));
        if (image != null) ImageCache.TryAdd(key, image);
        return image;
    }

    /// <summary>The size the taskbar draws its icons at, on the display it is on now.</summary>
    internal static int TaskbarIconSize() => GetSystemMetricsForDpi(SmCxSmIcon, TaskbarDpi());

    /// <summary>The colour Windows draws its own icons in on the taskbar.</summary>
    internal static GdiColor TaskbarInk()
    {
        if (SystemParameters.HighContrast)
        {
            var text = SystemColors.WindowTextColor;
            return GdiColor.FromArgb(text.R, text.G, text.B);
        }

        // Without the value, Windows shows the dark taskbar it starts with.
        return Registry.GetValue(PersonalizeKey, "SystemUsesLightTheme", 0) is 1
            ? GdiColor.FromArgb(0x1B, 0x1B, 0x1B)
            : GdiColor.White;
    }

    /// <summary>The app's own tile, at the size Windows shows in a notification.</summary>
    internal static System.Drawing.Icon GetNotificationIcon() =>
        GetTrayIcon(new TrayIconLook("idle", GetSystemMetricsForDpi(SmCxIcon, TaskbarDpi())));

    private static uint TaskbarDpi()
    {
        var taskbar = FindWindow("Shell_TrayWnd", null);
        var dpi = taskbar == IntPtr.Zero ? 0 : GetDpiForWindow(taskbar);
        return dpi == 0 ? GetDpiForSystem() : dpi;
    }

    internal static System.Drawing.Icon GetTrayIcon(TrayIconLook look)
    {
        look = look with { Picture = NormalizeBadgeKind(look.Picture) };
        if (IconCache.TryGetValue(look, out var cached)) return cached;

        var created = TryCreateOwnedIcon(look) ??
                      (look.Picture == "idle" ? null : TryCreateOwnedIcon(look with { Picture = "idle" })) ??
                      (System.Drawing.Icon)System.Drawing.SystemIcons.Application.Clone();
        var winner = IconCache.GetOrAdd(look, created);
        if (!ReferenceEquals(winner, created)) created.Dispose();
        return winner;
    }

    public static void DisposeCachedIcons()
    {
        foreach (var entry in IconCache)
            entry.Value.Dispose();
        IconCache.Clear();
        ImageCache.Clear();
    }

    private static BitmapImage? TryLoadImage(string key)
    {
        try
        {
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.UriSource = new Uri($"{IconFolder}{key}.png", UriKind.Absolute);
            bitmap.EndInit();
            bitmap.Freeze();
            return bitmap;
        }
        catch
        {
            return null;
        }
    }

    private static System.Drawing.Icon? TryCreateOwnedIcon(TrayIconLook look)
    {
        try
        {
            using var picture = look.Picture == TrayIconLook.Soundbar ? DrawSoundbar(look) : DrawBadge(look);
            return ToIcon(picture);
        }
        catch
        {
            return null;
        }
    }

    // Bitmap.GetHicon stores the colours multiplied by their opacity, and Windows multiplies them
    // again, which left a dark fringe on every smooth edge. Read as a file, the icon keeps them.
    private static System.Drawing.Icon ToIcon(Bitmap picture)
    {
        const int headerSize = 22;
        using var image = new MemoryStream();
        picture.Save(image, ImageFormat.Png);

        using var file = new MemoryStream();
        using var writer = new BinaryWriter(file);
        writer.Write((ushort)0);
        writer.Write((ushort)1);                // an icon
        writer.Write((ushort)1);                // with one image
        writer.Write((byte)picture.Width);      // 256 is written as 0
        writer.Write((byte)picture.Height);
        writer.Write((ushort)0);
        writer.Write((ushort)1);
        writer.Write((ushort)32);
        writer.Write((uint)image.Length);
        writer.Write((uint)headerSize);
        writer.Write(image.ToArray());
        writer.Flush();

        file.Position = 0;
        return new System.Drawing.Icon(file);
    }

    // Drawn at the taskbar's exact size. A fixed 64 pixels left the shell to scale the icon again,
    // which blurred it at every display scale.
    private static Bitmap DrawBadge(TrayIconLook look)
    {
        var resource = Application.GetResourceStream(new Uri($"{IconFolder}{look.Picture}.png", UriKind.Absolute))
            ?? throw new FileNotFoundException(look.Picture);
        using var stream = resource.Stream;
        using var source = new Bitmap(stream);

        var picture = NewPicture(look, out var graphics);
        using (graphics)
        {
            using var attributes = new ImageAttributes();
            // Without this the scaler mixes the picture's edges with transparent pixels beyond them.
            attributes.SetWrapMode(WrapMode.TileFlipXY);
            if (look.Dimmed) attributes.SetColorMatrix(new ColorMatrix { Matrix33 = DimmedOpacity });
            graphics.DrawImage(source, new Rectangle(0, 0, look.Size, look.Size),
                0, 0, source.Width, source.Height, GraphicsUnit.Pixel, attributes);
            if (look.Muted) DrawMutedMark(graphics, look.Size);
        }

        return picture;
    }

    // The bar with two sound waves over it. Its edges fall on whole pixels, or it looks smeared at
    // the sizes a taskbar uses.
    private static Bitmap DrawSoundbar(TrayIconLook look)
    {
        var picture = NewPicture(look, out var graphics);
        using (graphics)
        {
            var unit = look.Size / 16f;
            var ink = GdiColor.FromArgb(look.Dimmed ? (int)(255 * DimmedOpacity) : 255, look.Ink);
            var left = (int)Math.Round(unit);
            var height = Math.Max(3, (int)Math.Round(3.6f * unit));
            var top = look.Size - (int)Math.Round(2.4f * unit) - height;

            using (var fill = new SolidBrush(ink))
            using (var bar = new GraphicsPath())
            {
                var right = look.Size - left;
                bar.AddArc(left, top, height, height, 90, 180);
                bar.AddArc(right - height, top, height, height, 270, 180);
                bar.CloseFigure();
                graphics.FillPath(fill, bar);
            }

            using var pen = new Pen(ink, Math.Max(1.3f, 1.4f * unit)) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            foreach (var radius in new[] { 3.1f * unit, 6.2f * unit })
            {
                graphics.DrawArc(pen, (look.Size / 2f) - radius, top - (0.4f * unit) - radius,
                    2 * radius, 2 * radius, 218, 104);
            }

            if (look.Muted) DrawMutedMark(graphics, look.Size);
        }

        return picture;
    }

    private static Bitmap NewPicture(TrayIconLook look, out Graphics graphics)
    {
        var picture = new Bitmap(look.Size, look.Size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        graphics = Graphics.FromImage(picture);
        graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
        graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        return picture;
    }

    private static void DrawMutedMark(Graphics graphics, int size)
    {
        // Small icons need a larger share of the picture for the cross to stay a cross.
        var diameter = size * (size <= 24 ? 0.56f : 0.5f);
        var origin = size - diameter;
        var gap = Math.Max(1f, size / 20f);

        // A clear ring keeps the mark apart from the picture under it.
        graphics.CompositingMode = CompositingMode.SourceCopy;
        using (var clear = new SolidBrush(GdiColor.Transparent))
            graphics.FillEllipse(clear, origin - gap, origin - gap, diameter + (2 * gap), diameter + (2 * gap));
        graphics.CompositingMode = CompositingMode.SourceOver;

        using var disc = new SolidBrush(GdiColor.FromArgb(0xC4, 0x2B, 0x1C));
        graphics.FillEllipse(disc, origin, origin, diameter, diameter);

        using var pen = new Pen(GdiColor.White, Math.Max(1.2f, size / 14f))
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round
        };
        var near = origin + (diameter * 0.32f);
        var far = origin + (diameter * 0.68f);
        graphics.DrawLine(pen, near, near, far, far);
        graphics.DrawLine(pen, near, far, far, near);
    }

    private static string NormalizeBadgeKind(string? badgeKind) =>
        string.IsNullOrWhiteSpace(badgeKind) || badgeKind.Equals("standby", StringComparison.OrdinalIgnoreCase)
            ? "idle"
            : badgeKind.Trim().ToLowerInvariant();
}
