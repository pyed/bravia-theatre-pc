using BraviaTheatre.Core.Auth;
using BraviaTheatre.Core.Engine;
using BraviaTheatre.UI.Models;
using BraviaTheatre.UI.Services;

namespace BraviaTheatre.Tests;

public class VolumeShortcutTests
{
    private const uint ModNoRepeat = 0x4000;

    [Fact]
    public void PressMovesByAClearStepAndHoldingGoesOnEvenly()
    {
        var keys = new VolumeKeyRepeat();
        Assert.Equal(2, keys.Next(1, 1000));

        // Windows starts repeating after half a second, then about every 33 ms.
        Assert.Equal(2, keys.Next(1, 1500));
        var moved = 0;
        for (var time = 1533L; time <= 2500; time += 33) moved += keys.Next(1, time);
        Assert.InRange(moved, 12, 17);
    }

    [Fact]
    public void SeparateAndOppositePressesAreNotRepeats()
    {
        var keys = new VolumeKeyRepeat();

        Assert.Equal(2, keys.Next(1, 1000));
        Assert.Equal(-2, keys.Next(-1, 1030));
        Assert.Equal(-2, keys.Next(-1, 1150));
    }

    [Fact]
    public void OnlyTheVolumeShortcutsRepeatWhileHeld()
    {
        Assert.True(GlobalHotkeyService.TryParseHotkey("Ctrl + Alt + Up", out var modifiers, out _));
        Assert.NotEqual(0u, modifiers & ModNoRepeat);

        Assert.Equal(modifiers & ~ModNoRepeat, GlobalHotkeyService.RegisteredModifiers(GlobalHotkeyService.HOTKEY_VOL_UP, modifiers));
        Assert.Equal(modifiers & ~ModNoRepeat, GlobalHotkeyService.RegisteredModifiers(GlobalHotkeyService.HOTKEY_VOL_DOWN, modifiers));
        Assert.Equal(modifiers, GlobalHotkeyService.RegisteredModifiers(GlobalHotkeyService.HOTKEY_MUTE, modifiers));
    }

    [Fact]
    public void EveryShortcutIsReportedEvenWhileTheSoundbarIsAway()
    {
        // The on-screen display then says why nothing happened.
        using var engine = new BraviaEngine(new SonyCredentials(), "test-host");
        var reported = new List<OsdSubject>();
        using var shortcuts = new GlobalHotkeyService(engine, reported.Add);

        for (var id = GlobalHotkeyService.HOTKEY_VOL_UP; id <= GlobalHotkeyService.HOTKEY_NIGHT_MODE; id++)
            Assert.True(shortcuts.Perform(id, id * 1000L));
        Assert.False(shortcuts.Perform(1, 0));

        Assert.Equal(
            [OsdSubject.Volume, OsdSubject.Volume, OsdSubject.Mute, OsdSubject.SoundField, OsdSubject.VoiceMode, OsdSubject.NightMode],
            reported);
    }

    [Fact]
    public void DefaultsAreValid() => Assert.True(GlobalHotkeyService.ValidateSettings(new AppSettings()).Success);
}
