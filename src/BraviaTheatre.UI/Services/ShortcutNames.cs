using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Input;

namespace BraviaTheatre.UI.Services;

/// <summary>Names the keys of a stored shortcut the way they are printed on a keyboard.</summary>
internal static class ShortcutNames
{
    private const uint VirtualKeyToCharacter = 2;
    private const uint DeadKeyFlag = 0x80000000;

    [DllImport("user32.dll", EntryPoint = "MapVirtualKeyW")]
    private static extern uint MapVirtualKey(uint code, uint mapType);

    public static IReadOnlyList<string> Describe(string? shortcut)
    {
        var parts = (shortcut ?? string.Empty)
            .Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        return parts.Select((part, index) => index < parts.Length - 1 ? part : KeyName(part)).ToArray();
    }

    private static string KeyName(string stored)
    {
        // A bare digit is that digit's key; the enum would read it as an ordinal.
        if (char.IsAsciiDigit(stored[0]) || !Enum.TryParse<Key>(stored, ignoreCase: true, out var key))
            return stored;

        return key switch
        {
            Key.Up => "\u2191",
            Key.Down => "\u2193",
            Key.Left => "\u2190",
            Key.Right => "\u2192",
            Key.PageUp => "Page Up",
            Key.PageDown => "Page Down",
            Key.Return => "Enter",
            Key.Back => "Backspace",
            Key.Capital => "Caps Lock",
            Key.Escape => "Esc",
            Key.Snapshot => "Print Screen",
            Key.Scroll => "Scroll Lock",
            Key.NumLock => "Num Lock",
            Key.Apps => "Menu",
            >= Key.NumPad0 and <= Key.NumPad9 => $"Num {key - Key.NumPad0}",
            Key.Add => "Num +",
            Key.Subtract => "Num \u2212",
            Key.Multiply => "Num \u00D7",
            Key.Divide => "Num \u00F7",
            Key.Decimal => "Num .",
            Key.VolumeUp => "Volume Up",
            Key.VolumeDown => "Volume Down",
            Key.VolumeMute => "Volume Mute",
            Key.MediaPlayPause => "Play/Pause",
            Key.MediaNextTrack => "Next Track",
            Key.MediaPreviousTrack => "Previous Track",
            Key.MediaStop => "Stop",
            _ => key.ToString().StartsWith("Oem", StringComparison.Ordinal) ? PrintedCharacter(key) ?? stored : stored
        };
    }

    // What an Oem key types depends on the keyboard layout.
    private static string? PrintedCharacter(Key key)
    {
        var character = (char)(MapVirtualKey((uint)KeyInterop.VirtualKeyFromKey(key), VirtualKeyToCharacter) & ~DeadKeyFlag);
        return char.IsControl(character) || char.IsWhiteSpace(character)
            ? null
            : char.ToUpperInvariant(character).ToString();
    }
}
