using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using BraviaTheatre.Core.Auth;
using BraviaTheatre.Core.Engine;
using BraviaTheatre.Core.Models;
using BraviaTheatre.UI.Controls;
using BraviaTheatre.UI.Models;
using BraviaTheatre.UI.Views;

namespace BraviaTheatre.Tests;

/// <summary>
/// The compiled flyout as it ships. These checks were one STA test that owned the WPF
/// application; they now share <see cref="WpfApplicationFixture"/>.
/// </summary>
public class FlyoutWindowTests(WpfApplicationFixture wpf)
{
    [Fact]
    public void RearSliderUsesTheDeviceRange() => WithFlyout(flyout =>
    {
        // Assigned in code: x:Static on a const compiles but fails in the single-file publish.
        var rearSlider = Find<LevelSlider>(flyout, "SliderRear");

        Assert.Equal(BraviaControlRanges.MinimumRearLevel, rearSlider.Minimum);
        Assert.Equal(BraviaControlRanges.MaximumRearLevel, rearSlider.Maximum);
        Assert.Equal(BraviaControlRanges.RearLevelStep, rearSlider.SmallChange);
    });

    [Fact]
    public void SoundFieldAndVoiceIconsKeepTheirShapes() => WithFlyout(flyout =>
    {
        var waves = Find<System.Windows.Shapes.Path>(flyout, "IconSoundFieldWaves");
        var note = Find<System.Windows.Shapes.Path>(flyout, "IconSoundFieldNote");
        var noteHead = Find<System.Windows.Shapes.Path>(flyout, "IconSoundFieldNoteHead");
        var voiceBubble = Find<System.Windows.Shapes.Path>(flyout, "IconVoiceBubble");
        var voiceNote = Find<System.Windows.Shapes.Path>(flyout, "IconVoiceNote");
        var voiceNoteHead = Find<System.Windows.Shapes.Path>(flyout, "IconVoiceNoteHead");

        // The waves sit above the note, centred on it, without touching it.
        Assert.True(waves.Data.Bounds.Bottom < note.Data.Bounds.Bottom);
        Assert.True(waves.Data.Bounds.Bottom < noteHead.Data.Bounds.Bottom);
        var waveCenter = waves.Data.Bounds.Left + (waves.Data.Bounds.Width / 2);
        var noteLeft = Math.Min(note.Data.Bounds.Left, noteHead.Data.Bounds.Left);
        var noteRight = Math.Max(note.Data.Bounds.Right, noteHead.Data.Bounds.Right);
        Assert.Equal(waveCenter, noteLeft + ((noteRight - noteLeft) / 2), precision: 3);
        var paintedWaveBottom = waves.Data.Bounds.Bottom + (waves.StrokeThickness / 2);
        var paintedNoteTop = note.Data.Bounds.Top - (note.StrokeThickness / 2);
        Assert.True(paintedNoteTop - paintedWaveBottom >= 0.5);

        Assert.True(voiceBubble.Data.Bounds.Contains(voiceNote.Data.Bounds));
        Assert.True(voiceBubble.Data.Bounds.Contains(voiceNoteHead.Data.Bounds));
    });

    [Theory]
    [InlineData("min", "MIN", false, true)]
    [InlineData("mid", "MID", true, true)]
    [InlineData("max", "MAX", true, false)]
    public void BassStepperShowsTheLevelAndOnlyTheStepsLeft(string bass, string shown, bool canDecrease, bool canIncrease) =>
        WithFlyout(flyout =>
        {
            flyout.UpdateState(new SoundbarState { Connected = true, Power = true, Bass = bass });

            Assert.Equal(shown, Find<TextBlock>(flyout, "TxtBassLevel").Text);
            Assert.Equal(canDecrease, Find<Button>(flyout, "BtnBassDecrease").IsEnabled);
            Assert.Equal(canIncrease, Find<Button>(flyout, "BtnBassIncrease").IsEnabled);
        });

    [Theory]
    [InlineData("min", -1, "min")]
    [InlineData("min", 1, "mid")]
    [InlineData("mid", 1, "max")]
    [InlineData("max", 1, "max")]
    public void BassStepsStayWithinTheLevels(string from, int direction, string expected)
    {
        Assert.Equal(expected, FlyoutWindow.StepBassLevel(from, direction));
    }

    [Fact]
    public void SpeakerShowsAsManyWavesAsTheVolumeIsLoud()
    {
        string[] glyphs = [Glyph(0), Glyph(1), Glyph(40), Glyph(100)];

        Assert.Equal(4, glyphs.Distinct().Count());
        Assert.Equal(Glyph(1), Glyph(32));
        Assert.Equal(Glyph(33), Glyph(65));
        Assert.Equal(Glyph(66), Glyph(100));
        Assert.DoesNotContain(FlyoutWindow.SpeakerGlyph(40, muted: true), glyphs);

        static string Glyph(int volume) => FlyoutWindow.SpeakerGlyph(volume, muted: false);
    }

    [Fact]
    public void PreparedFlyoutIsLaidOutButNotShown() => WithFlyout(flyout =>
    {
        // All of this used to happen at the first click on the tray icon.
        flyout.UpdateState(new SoundbarState { Connected = true, Power = true });
        flyout.Prepare();

        Assert.False(flyout.IsVisible);
        Assert.True(Find<Border>(flyout, "RootBorder").ActualHeight > 300);
        Assert.True(Find<LevelSlider>(flyout, "SliderVolume").ActualWidth > 100);
    });

    [Fact]
    public void ExactlyOneStatusCardIsVisible() => WithFlyout(flyout =>
    {
        // The codec, sign-in, and soundbar-selection cards share one grid row.
        var codecCard = Find<Border>(flyout, "CodecCard");
        var authCard = Find<Border>(flyout, "AuthRequiredCard");
        var associationCard = Find<Border>(flyout, "DeviceAssociationCard");
        Border[] cards = [codecCard, authCard, associationCard];

        flyout.UpdateState(SoundbarState.Disconnected with { DeviceAssociationRequired = true });
        Assert.Equal(Visibility.Visible, associationCard.Visibility);
        Assert.Single(cards, card => card.Visibility == Visibility.Visible);

        flyout.UpdateState(SoundbarState.Disconnected with { AuthRequired = true, DeviceAssociationRequired = true });
        Assert.Equal(Visibility.Visible, authCard.Visibility);
        Assert.Single(cards, card => card.Visibility == Visibility.Visible);

        flyout.UpdateState(new SoundbarState { Connected = true, Power = true });
        Assert.Equal(Visibility.Visible, codecCard.Visibility);
        Assert.Single(cards, card => card.Visibility == Visibility.Visible);
    });

    [Fact]
    public void VolumeSliderFollowsTheSoundbarAfterAnInterruptedDrag() => WithFlyout(flyout =>
    {
        // A drag the flyout loses mid-way never delivers its mouse-up.
        var volumeSlider = Find<LevelSlider>(flyout, "SliderVolume");
        flyout.UpdateState(new SoundbarState { Connected = true, Power = true, Volume = 10 });
        volumeSlider.BeginDrag();
        volumeSlider.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, 0)
        {
            RoutedEvent = UIElement.LostMouseCaptureEvent
        });

        flyout.UpdateState(new SoundbarState { Connected = true, Power = true, Volume = 42 });

        Assert.Equal(42, volumeSlider.Value);
    });

    [Fact]
    public void RearSliderIgnoresSnapshotsDuringADragAndFollowsAfterIt() => WithFlyout(flyout =>
    {
        var rearSlider = Find<LevelSlider>(flyout, "SliderRear");
        flyout.UpdateState(new SoundbarState { Connected = true, Power = true, RearLevel = 0 });
        rearSlider.BeginDrag();

        // A keepalive snapshot arriving mid-drag used to move the thumb under the pointer.
        flyout.UpdateState(new SoundbarState { Connected = true, Power = true, RearLevel = 4 });
        Assert.Equal(0, rearSlider.Value);

        rearSlider.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, 0)
        {
            RoutedEvent = UIElement.LostMouseCaptureEvent
        });
        flyout.UpdateState(new SoundbarState { Connected = true, Power = true, RearLevel = 4 });
        Assert.Equal(4, rearSlider.Value);
    });

    [Fact]
    public void LastLevelsStayWhileTheSoundbarIsAway() => WithFlyout(flyout =>
    {
        // Every level dropped to zero for the length of an outage, and the name changed.
        flyout.UpdateState(new SoundbarState { Connected = true, Power = true, Volume = 34, Bass = "max", DeviceName = "Test bar" });

        flyout.UpdateState(SoundbarState.Disconnected);

        Assert.Equal(34, Find<LevelSlider>(flyout, "SliderVolume").Value);
        Assert.Equal("MAX", Find<TextBlock>(flyout, "TxtBassLevel").Text);
        Assert.Equal("Test bar", Find<TextBlock>(flyout, "TxtDeviceName").Text);
        Assert.False(Find<LevelSlider>(flyout, "SliderVolume").IsEnabled);
    });

    [Fact]
    public void SearchHintStaysUntilTheSoundbarAnswers() => WithFlyout(flyout =>
    {
        WpfApplicationFixture.ShowOutOfSight(flyout);
        var status = Find<TextBlock>(flyout, "TxtCodecName");
        flyout.UpdateState(SoundbarState.Disconnected);
        Assert.Equal("Connecting\u2026", status.Text);
        flyout.ShowSearchHint();

        // The engine reports the same state after every failed attempt.
        flyout.UpdateState(SoundbarState.Disconnected);
        Assert.Equal("Soundbar not found", status.Text);

        flyout.UpdateState(new SoundbarState { Connected = true, Power = false });
        Assert.Equal("Standby", status.Text);
        flyout.UpdateState(SoundbarState.Disconnected);
        Assert.Equal("Connecting\u2026", status.Text);
    });

    [Fact]
    public void TileShowsTheSoundbarsStateNotTheClick() => WithFlyout(flyout =>
    {
        // This engine is not connected, so it refuses the command; the tile used to flip anyway.
        flyout.UpdateState(new SoundbarState { Connected = true, Power = true });
        var tile = Find<ActionTile>(flyout, "BtnNightMode");

        tile.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        ((System.Windows.Automation.Provider.IToggleProvider)
            new System.Windows.Automation.Peers.ToggleButtonAutomationPeer(tile)).Toggle();

        Assert.False(tile.IsChecked);
    });

    [Theory]
    [InlineData(Key.M, true)]
    [InlineData(Key.N, true)]
    [InlineData(Key.S, true)]
    [InlineData(Key.V, true)]
    [InlineData(Key.Return, true)]
    [InlineData(Key.PageUp, true)]
    [InlineData(Key.Up, false)]
    public void HeldKeyCountsOnceUnlessItIsAnArrow(Key key, bool countsOnce) => WithFlyout(flyout =>
    {
        Assert.False(IsSwallowed(flyout, key, isRepeat: false));
        Assert.Equal(countsOnce, IsSwallowed(flyout, key, isRepeat: true));
    });

    [Theory]
    [InlineData(new[] { 40, 40, 40 }, 1)]
    [InlineData(new[] { 120, 120 }, 2)]
    [InlineData(new[] { 100, -120 }, -1)]
    [InlineData(new[] { -30, -30 }, 0)]
    public void WheelCountsWholeNotches(int[] deltas, int expected)
    {
        var wheel = new BraviaTheatre.UI.Services.WheelStepCounter();
        Assert.Equal(expected, deltas.Sum(wheel.Add));
    }

    private void WithFlyout(Action<FlyoutWindow> test) => wpf.Run(() =>
    {
        using var engine = new BraviaEngine(new SonyCredentials(), "test-host");
        var flyout = new FlyoutWindow(engine, new AppSettings(), static () => { }, static () => { }, static () => { });
        try
        {
            test(flyout);
        }
        finally
        {
            flyout.CloseForShutdown();
        }
    });

    private static bool IsSwallowed(Window window, Key key, bool isRepeat)
    {
        var source = HwndSource.FromHwnd(new WindowInteropHelper(window).EnsureHandle());
        var press = new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, key)
        {
            RoutedEvent = UIElement.PreviewKeyDownEvent
        };
        // WPF marks repeats itself and offers no public way to.
        typeof(KeyEventArgs).GetMethod("SetRepeat", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(press, [isRepeat]);
        window.RaiseEvent(press);
        return press.Handled;
    }

    private static T Find<T>(FrameworkElement root, string name) => Assert.IsType<T>(root.FindName(name));
}
