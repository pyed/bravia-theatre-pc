using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using BraviaTheatre.UI.Controls;
using BraviaTheatre.UI.Models;
using BraviaTheatre.UI.Services;
using BraviaTheatre.UI.Views;

namespace BraviaTheatre.Tests;

/// <remarks>None of these may press Save: it writes the settings of whoever runs the tests.</remarks>
public class SettingsWindowTests(WpfApplicationFixture wpf)
{
    [Fact]
    public void EveryControlShowsAndReturnsItsOwnSetting() => wpf.Run(() =>
    {
        // Each value differs from its default and from the others, so swapped controls show up.
        var chosen = new AppSettings
        {
            ShowRearSpeaker = true,
            TrayWheelVolume = false,
            ShowOnScreenDisplay = false,
            AnnounceFormat = true,
            EnableGlobalHotkeys = false,
            HotkeyVolumeUp = "Ctrl + Alt + 1",
            HotkeyVolumeDown = "Ctrl + Alt + 2",
            HotkeyMute = "Ctrl + Alt + 3",
            HotkeySoundField = "Ctrl + Alt + 4",
            HotkeyVoiceMode = "Ctrl + Alt + 5",
            HotkeyNightMode = "",
            LogLevel = "Verbose"
        };
        var settings = chosen.Copy();
        var window = NewWindow(settings);
        try
        {
            // Saving starts from a copy of the settings. Back at their defaults, they give away a
            // control that is not read; the engine stores the network while the window is open.
            foreach (var property in typeof(AppSettings).GetProperties().Where(property => property.CanWrite))
                property.SetValue(settings, property.GetValue(new AppSettings()));
            settings.SoundbarNetwork = "192.0.2.0/24";

            var expected = chosen.Copy();
            expected.SoundbarNetwork = "192.0.2.0/24";
            expected.StaticHost = "192.0.2.7";
            expected.StaticPort = 1234;

            Assert.Equivalent(expected, window.ReadControls("192.0.2.7", 1234), strict: true);
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public void ShortcutsAreReleasedWhileOneIsRecorded() => wpf.Run(() =>
    {
        // Windows carried out a combination in use, so the box never saw its keys.
        var paused = new List<bool>();
        var window = NewWindow(new AppSettings(), paused.Add);
        try
        {
            var box = Assert.IsType<ShortcutBox>(window.FindName("BoxMute"));
            RaiseFocus(box, Keyboard.GotKeyboardFocusEvent, oldFocus: null, newFocus: box);
            Assert.True(paused[^1]);

            RaiseFocus(box, Keyboard.LostKeyboardFocusEvent, oldFocus: box, newFocus: null);
            Assert.False(paused[^1]);

            RaiseFocus(box, Keyboard.GotKeyboardFocusEvent, oldFocus: null, newFocus: box);
        }
        finally
        {
            window.Close();
        }

        Assert.False(paused[^1]);

        static void RaiseFocus(IInputElement target, RoutedEvent routedEvent, IInputElement? oldFocus, IInputElement? newFocus) =>
            target.RaiseEvent(new KeyboardFocusChangedEventArgs(Keyboard.PrimaryDevice, 0, oldFocus, newFocus) { RoutedEvent = routedEvent });
    });

    [Fact]
    public void EveryPageLooksLikeTheOthers() => wpf.Run(() =>
    {
        // The pages had different widths and started at different heights, and the weight of the
        // selected name on the left made all of their text semibold.
        var window = NewWindow(new AppSettings());
        try
        {
            WpfApplicationFixture.ShowOutOfSight(window);
            var tabs = Assert.IsType<TabControl>(window.FindName("Pages"));
            var places = tabs.Items.Cast<TabItem>().Select(tab =>
            {
                tabs.SelectedItem = tab;
                window.UpdateLayout();
                var page = Assert.IsType<HeaderedContentControl>(tab.Content);
                var content = Assert.IsAssignableFrom<FrameworkElement>(page.Content);
                Assert.Equal(FontWeights.Normal, page.FontWeight);
                var title = Assert.IsType<TextBlock>(VisualTreeHelper.GetChild(VisualTreeHelper.GetParent(VisualTreeHelper.GetParent(content)), 0));
                return (title.TranslatePoint(default, window), content.ActualWidth);
            }).ToArray();

            Assert.Equal(4, places.Length);
            Assert.Single(places.Distinct());
        }
        finally
        {
            window.Close();
        }
    });

    [Theory]
    [InlineData(ModifierKeys.Control | ModifierKeys.Alt, Key.Up, "Ctrl + Alt + Up")]
    [InlineData(ModifierKeys.Shift | ModifierKeys.Windows, Key.D5, "Shift + Win + 5")]
    [InlineData(ModifierKeys.None, Key.K, "Ctrl + Alt + K")]
    public void RecordedShortcutHasTheStoredForm(ModifierKeys modifiers, Key key, string expected) =>
        Assert.Equal(expected, ShortcutBox.Format(modifiers, key));

    [Fact]
    public void EveryRecordedKeyRegistersAsItself()
    {
        foreach (var key in Enum.GetValues<Key>().Distinct())
        {
            var virtualKey = KeyInterop.VirtualKeyFromKey(key);
            if (virtualKey == 0) continue;

            Assert.True(
                GlobalHotkeyService.TryParseHotkey(ShortcutBox.Format(ModifierKeys.Control, key), out _, out var parsed) &&
                parsed == (uint)virtualKey,
                $"{key} is stored as {ShortcutBox.Format(ModifierKeys.Control, key)} and comes back as {parsed:X}, not {virtualKey:X}.");
        }
    }

    [Theory]
    [InlineData("Ctrl + Alt + Up", new[] { "Ctrl", "Alt", "\u2191" })]
    [InlineData("Ctrl + Shift + 5", new[] { "Ctrl", "Shift", "5" })]
    [InlineData("Ctrl + Next", new[] { "Ctrl", "Page Down" })]
    [InlineData("Win + NumPad7", new[] { "Win", "Num 7" })]
    [InlineData("Ctrl + Return", new[] { "Ctrl", "Enter" })]
    [InlineData("", new string[0])]
    public void KeyCapsAreNamedLikeTheKeyboard(string stored, string[] expected) =>
        Assert.Equal(expected, ShortcutNames.Describe(stored));

    [Fact]
    public void PunctuationIsShownAsPrintedNotByItsEnumName()
    {
        // "OemComma" said nothing to anyone. What the key types depends on the keyboard layout.
        Assert.Single(ShortcutNames.Describe("Ctrl + OemComma")[^1]);
    }

    private static SettingsWindow NewWindow(AppSettings settings, Action<bool>? pauseShortcuts = null) =>
        new(settings, static () => { }, pauseShortcuts ?? (static _ => { }));
}
