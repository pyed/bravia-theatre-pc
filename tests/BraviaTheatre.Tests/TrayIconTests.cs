using System.Runtime.InteropServices;
using BraviaTheatre.Core.Models;
using BraviaTheatre.UI.Services;
using GdiColor = System.Drawing.Color;
using SystemIcons = System.Drawing.SystemIcons;

namespace BraviaTheatre.Tests;

public class TrayIconTests(WpfApplicationFixture wpf)
{
    private const int WM_SETTINGCHANGE = 0x001A;
    private const int WM_POWERBROADCAST = 0x0218;
    private const int PBT_APMRESUMEAUTOMATIC = 0x0012;
    private const int WM_MOUSEMOVE = 0x0200;
    private const int WM_MBUTTONUP = 0x0208;
    private static readonly TimeSpan ShortRetry = TimeSpan.FromMilliseconds(10);

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam);

    [Fact]
    public void UpdateThatWindowsDidNotTakeIsRepeatedWithTheLatestText() => wpf.Run(() =>
    {
        // Explorer did not answer right after the PC woke, and the icon kept its old picture and
        // text until something else changed.
        var updates = new List<string>();
        var explorerAnswers = false;
        using var tray = new NativeTrayIcon((message, text) =>
        {
            if (message != NativeTrayIcon.NIM_MODIFY) return true;
            updates.Add(text);
            return explorerAnswers;
        }, ShortRetry);
        tray.Show(SystemIcons.Application, "off");

        Assert.False(tray.UpdateIcon(SystemIcons.Application, "on"));
        // Each refused call can block for seconds, so changes in the meantime wait for the retry.
        Assert.False(tray.UpdateIcon(SystemIcons.Application, "on, louder"));
        Assert.Equal(["on"], updates);

        explorerAnswers = true;
        Assert.True(DispatcherPump.Until(() => updates.Count > 1));
        DispatcherPump.For(ShortRetry * 10);
        Assert.Equal(["on", "on, louder"], updates);
    });

    [Fact]
    public void RetryGivesUpInTheEndAndTheNextChangeTriesAgain() => wpf.Run(() =>
    {
        var updates = 0;
        using var tray = new NativeTrayIcon(
            (message, _) => message != NativeTrayIcon.NIM_MODIFY || ++updates < 0,
            TimeSpan.FromMilliseconds(1));
        tray.Show(SystemIcons.Application, "off");
        tray.UpdateIcon(SystemIcons.Application, "on");

        Assert.True(DispatcherPump.Until(() => updates == 1 + NativeTrayIcon.UpdateRetryAttempts));
        DispatcherPump.For(TimeSpan.FromMilliseconds(50));
        Assert.Equal(1 + NativeTrayIcon.UpdateRetryAttempts, updates);

        // The same text again still counts: Windows never showed it.
        tray.UpdateIcon(SystemIcons.Application, "on");
        Assert.Equal(2 + NativeTrayIcon.UpdateRetryAttempts, updates);
    });

    [Fact]
    public void UnchangedIconIsNotSentAgain() => wpf.Run(() =>
    {
        var updates = 0;
        using var tray = new NativeTrayIcon((message, _) =>
        {
            if (message == NativeTrayIcon.NIM_MODIFY) updates++;
            return true;
        });
        tray.Show(SystemIcons.Application, "on");

        Assert.True(tray.UpdateIcon(SystemIcons.Application, "on"));
        Assert.Equal(0, updates);
        Assert.True(tray.UpdateIcon(SystemIcons.Application, "off"));
        Assert.Equal(1, updates);
    });

    [Fact]
    public void WindowHearsMiddleClicksWakingAndDisplayChanges() => wpf.Run(() =>
    {
        var heard = new List<string>();
        using var tray = new NativeTrayIcon(static (_, _) => true)
        {
            MiddleClickAction = () => heard.Add("middle click"),
            ResumedAction = () => heard.Add("woke"),
            DisplayChangedAction = () => heard.Add("display")
        };
        tray.Show(SystemIcons.Application, "on");

        SendMessage(tray.Handle, NativeTrayIcon.WM_TRAYICON, 0, WM_MOUSEMOVE);
        SendMessage(tray.Handle, NativeTrayIcon.WM_TRAYICON, 0, WM_MBUTTONUP);
        SendMessage(tray.Handle, WM_POWERBROADCAST, PBT_APMRESUMEAUTOMATIC, 0);
        Assert.Equal(["middle click", "woke"], heard);

        // One change of scale sends several of these; the icon is drawn again once.
        SendMessage(tray.Handle, WM_SETTINGCHANGE, 0, 0);
        SendMessage(tray.Handle, WM_SETTINGCHANGE, 0, 0);
        Assert.True(DispatcherPump.Until(() => heard.Count > 2));
        Assert.Equal(["middle click", "woke", "display"], heard);
    });

    [Theory]
    [InlineData("atmos", 16)]
    [InlineData("dtsx", 24)]
    [InlineData(TrayIconLook.Soundbar, 16)]
    [InlineData(TrayIconLook.Soundbar, 20)]
    [InlineData(TrayIconLook.Soundbar, 48)]
    public void IconHasExactlyTheSizeAskedFor(string picture, int size) => wpf.Run(() =>
    {
        // One fixed size for every display was scaled again by the taskbar, and blurred.
        var icon = IconHelper.GetTrayIcon(new TrayIconLook(picture, size, GdiColor.White));

        Assert.Equal(size, icon.Width);
        Assert.Equal(size, icon.Height);
    });

    [Fact]
    public void SmoothEdgesKeepTheirColor() => wpf.Run(() =>
    {
        // Stored multiplied by their opacity, half-transparent white pixels turned grey.
        using var picture = IconHelper.GetTrayIcon(new TrayIconLook(TrayIconLook.Soundbar, 32, GdiColor.White)).ToBitmap();
        var edges = Pixels(picture).Where(pixel => pixel.A is > 32 and < 224).ToArray();

        Assert.NotEmpty(edges);
        Assert.All(edges, pixel => Assert.InRange(pixel.R, 250, 255));
    });

    [Fact]
    public void MutedIconIsMarkedAndDimmedOneIsFaint() => wpf.Run(() =>
    {
        var plain = new TrayIconLook(TrayIconLook.Soundbar, 32, GdiColor.White);
        using var muted = IconHelper.GetTrayIcon(plain with { Muted = true }).ToBitmap();
        using var dimmed = IconHelper.GetTrayIcon(plain with { Dimmed = true }).ToBitmap();
        using var normal = IconHelper.GetTrayIcon(plain).ToBitmap();

        Assert.Contains(Pixels(muted), IsRed);
        Assert.DoesNotContain(Pixels(normal), IsRed);
        Assert.Equal(255, Pixels(normal).Max(pixel => pixel.A));
        Assert.InRange(Pixels(dimmed).Max(pixel => pixel.A), 90, 140);

        static bool IsRed(GdiColor pixel) => pixel is { A: 255, R: > 180, G: < 60, B: < 60 };
    });

    [Fact]
    public void IconShowsWhatTheSoundbarIsDoing()
    {
        var on = new SoundbarState { Connected = true, Power = true, Codec = "dolby_atmos" };

        Assert.Equal(new TrayIconLook("atmos", 24), Look(on));
        Assert.Equal(new TrayIconLook("atmos", 24, Muted: true), Look(on with { Mute = true }));
        Assert.Equal(new TrayIconLook(TrayIconLook.Soundbar, 24, GdiColor.White), Look(on with { Codec = null }));
        // A soundbar that is off or away is not muted, whatever its last state says.
        var faint = new TrayIconLook(TrayIconLook.Soundbar, 24, GdiColor.White, Dimmed: true);
        Assert.Equal(faint, Look(on with { Power = false, Mute = true }));
        Assert.Equal(faint, Look(SoundbarState.Disconnected with { Mute = true }));

        static TrayIconLook Look(SoundbarState state) => TrayIconLook.For(state, 24, GdiColor.White);
    }

    [Fact]
    public void RawMouseInputHasTheLayoutWindowsFills()
    {
        // RAWINPUTHEADER is 24 bytes in a 64-bit process, and the buttons of RAWMOUSE start at its byte 4.
        Assert.Equal(24, Marshal.SizeOf<TrayWheelListener.RawInputHeader>());
        Assert.Equal(48, Marshal.SizeOf<TrayWheelListener.RawMouseInput>());
        Assert.Equal(28, Marshal.OffsetOf<TrayWheelListener.RawMouseInput>(nameof(TrayWheelListener.RawMouseInput.ButtonFlags)));
        Assert.Equal(30, Marshal.OffsetOf<TrayWheelListener.RawMouseInput>(nameof(TrayWheelListener.RawMouseInput.ButtonData)));
    }

    private static IEnumerable<GdiColor> Pixels(System.Drawing.Bitmap picture) =>
        from y in Enumerable.Range(0, picture.Height)
        from x in Enumerable.Range(0, picture.Width)
        select picture.GetPixel(x, y);
}
