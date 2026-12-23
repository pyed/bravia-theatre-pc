using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using BraviaTheatre.Core.Models;
using BraviaTheatre.UI.Controls;
using BraviaTheatre.UI.Services;
using BraviaTheatre.UI.Views;

namespace BraviaTheatre.Tests;

public class OsdWindowTests(WpfApplicationFixture wpf)
{
    private const int GwlExStyle = -20;
    private const long WsExTransparent = 0x00000020;
    private const long WsExNoActivate = 0x08000000;

    private static readonly SoundbarState On = new()
    {
        Connected = true,
        Power = true,
        Volume = 34,
        DeviceName = "HT-A9000",
        Codec = "dolby_atmos_truehd",
        Channel = "7.1"
    };

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern IntPtr GetWindowLongPtr(IntPtr hwnd, int index);

    [Fact]
    public void VolumeIsShownAsALevel() => WithDisplay((osd, find) =>
    {
        osd.Show(OsdSubject.Volume, On);

        Assert.Equal(Visibility.Visible, find("LevelPanel").Visibility);
        Assert.Equal(Visibility.Collapsed, find("MessagePanel").Visibility);
        Assert.Equal(34, ((LevelSlider)find("LevelBar")).Value);
        Assert.Equal("34", ((TextBlock)find("TxtLevel")).Text);

        // The next step of a held key, or the soundbar's own correction, shows in place.
        osd.UpdateState(On with { Volume = 36 });
        Assert.Equal("36", ((TextBlock)find("TxtLevel")).Text);
    });

    [Theory]
    [InlineData(OsdSubject.NightMode, "Night mode", "On", "NightModeIcon")]
    [InlineData(OsdSubject.SoundField, "Sound field", "Off", "SoundFieldIcon")]
    [InlineData(OsdSubject.VoiceMode, "Voice mode", "On", "VoiceModeIcon")]
    [InlineData(OsdSubject.Power, "HT-A9000", "On", "PowerIcon")]
    [InlineData(OsdSubject.Format, "Dolby Atmos", "TrueHD \u00B7 7.1 ch", "ImgFormat")]
    public void OtherChangesAreNamed(OsdSubject subject, string text, string detail, string icon) => WithDisplay((osd, find) =>
    {
        osd.Show(subject, On with { NightMode = true, VoiceMode = true });

        Assert.Equal(Visibility.Collapsed, find("LevelPanel").Visibility);
        Assert.Equal(text, ((TextBlock)find("TxtMessage")).Text);
        Assert.Equal(detail, ((TextBlock)find("TxtMessageDetail")).Text);
        AssertOnlyIcon(icon, find);
    });

    [Fact]
    public void TurningTheSoundbarOffIsNotReportedAsAReason() => WithDisplay((osd, find) =>
    {
        osd.Show(OsdSubject.Power, On with { Power = false });

        Assert.Equal("HT-A9000", ((TextBlock)find("TxtMessage")).Text);
        Assert.Equal("Off", ((TextBlock)find("TxtMessageDetail")).Text);
        AssertOnlyIcon("PowerIcon", find);
    });

    [Theory]
    [InlineData(OsdSubject.Volume)]
    [InlineData(OsdSubject.NightMode)]
    public void ShortcutThatCannotWorkSaysWhy(OsdSubject subject) => WithDisplay((osd, find) =>
    {
        osd.Show(subject, On with { Power = false });
        Assert.Equal("Standby", ((TextBlock)find("TxtMessage")).Text);
        AssertOnlyIcon(null, find);

        osd.Show(subject, SoundbarState.Disconnected);
        Assert.Equal(Visibility.Visible, find("MessagePanel").Visibility);
        Assert.Equal("Looking for your soundbar", ((TextBlock)find("TxtMessageDetail")).Text);
    });

    [Fact]
    public void DisplayTakesNeitherFocusNorClicks() => WithDisplay((osd, _) =>
    {
        osd.Show(OsdSubject.Volume, On);

        var style = GetWindowLongPtr(new WindowInteropHelper(osd).Handle, GwlExStyle).ToInt64();
        Assert.Equal(WsExTransparent | WsExNoActivate, style & (WsExTransparent | WsExNoActivate));
        Assert.False(osd.IsActive);
    });

    private static void AssertOnlyIcon(string? icon, Func<string, FrameworkElement> find)
    {
        foreach (var name in new[] { "PowerIcon", "NightModeIcon", "SoundFieldIcon", "VoiceModeIcon", "ImgFormat" })
            Assert.Equal(name == icon ? Visibility.Visible : Visibility.Collapsed, find(name).Visibility);
    }

    private void WithDisplay(Action<OsdWindow, Func<string, FrameworkElement>> body) => wpf.Run(() =>
    {
        var osd = new OsdWindow();
        try
        {
            body(osd, name => Assert.IsAssignableFrom<FrameworkElement>(osd.FindName(name)));
        }
        finally
        {
            osd.Close();
        }
    });
}
