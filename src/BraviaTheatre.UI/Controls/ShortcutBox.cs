using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Input;
using BraviaTheatre.UI.Services;

namespace BraviaTheatre.UI.Controls;

/// <summary>
/// Shows a shortcut as key caps and, while it has the keyboard focus, takes the next combination
/// pressed. Backspace clears it, Esc leaves it as it was.
/// </summary>
public sealed class ShortcutBox : Control
{
    public static readonly DependencyProperty ShortcutProperty = DependencyProperty.Register(
        nameof(Shortcut), typeof(string), typeof(ShortcutBox),
        new PropertyMetadata(string.Empty, static (box, _) => ((ShortcutBox)box).ShowShortcut()));

    private static readonly DependencyPropertyKey KeyCapsPropertyKey = DependencyProperty.RegisterReadOnly(
        nameof(KeyCaps), typeof(IReadOnlyList<string>), typeof(ShortcutBox),
        new PropertyMetadata(Array.Empty<string>()));

    public static readonly DependencyProperty KeyCapsProperty = KeyCapsPropertyKey.DependencyProperty;

    /// <summary>The shortcut as the settings file stores it, for example "Ctrl + Alt + Oem1".</summary>
    public string Shortcut
    {
        get => (string)GetValue(ShortcutProperty);
        set => SetValue(ShortcutProperty, value);
    }

    /// <summary>What the keys are called on a keyboard, one entry a key.</summary>
    public IReadOnlyList<string> KeyCaps => (IReadOnlyList<string>)GetValue(KeyCapsProperty);

    /// <summary>The stored form of a combination; a key pressed alone gets Ctrl and Alt.</summary>
    internal static string Format(ModifierKeys modifiers, Key key)
    {
        if (modifiers == ModifierKeys.None) modifiers = ModifierKeys.Control | ModifierKeys.Alt;
        var name = key.ToString();
        // Key.D5 is the 5 key; the shortcut parser reads the bare digit.
        if (name.Length == 2 && name[0] == 'D' && char.IsAsciiDigit(name[1])) name = name[1..];
        return string.Join(" + ", ModifierNames(modifiers).Append(name));
    }

    protected override void OnPreviewMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnPreviewMouseLeftButtonDown(e);
        Focus();
        e.Handled = true;
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        var key = e.Key switch
        {
            Key.System => e.SystemKey,
            // On layouts with dead keys, and with an input method, WPF reports these in place of the key.
            Key.DeadCharProcessed => e.DeadCharProcessedKey,
            Key.ImeProcessed => e.ImeProcessedKey,
            _ => e.Key
        };
        var modifiers = Keyboard.Modifiers;

        // Tab moves on, Enter still saves the window and Alt+F4 still closes it. As a shortcut, that
        // one would no longer close anything in Windows. A key WPF does not know cannot be stored.
        if (key is Key.Tab or Key.None ||
            (key == Key.Return && modifiers == ModifierKeys.None) ||
            (key == Key.F4 && modifiers == ModifierKeys.Alt))
        {
            return;
        }

        e.Handled = true;
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt
            or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin)
        {
            SetValue(KeyCapsPropertyKey, ModifierNames(modifiers).Append("\u2026").ToArray());
            return;
        }

        if (modifiers == ModifierKeys.None && key == Key.Escape)
            Keyboard.ClearFocus();
        else if (modifiers == ModifierKeys.None && key is Key.Back or Key.Delete)
            Shortcut = string.Empty;
        else
            Shortcut = Format(modifiers, key);
        ShowShortcut();
    }

    protected override void OnPreviewKeyUp(KeyEventArgs e)
    {
        base.OnPreviewKeyUp(e);
        // The modifiers were let go without a key.
        if (Keyboard.Modifiers == ModifierKeys.None) ShowShortcut();
    }

    protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        base.OnLostKeyboardFocus(e);
        ShowShortcut();
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    private void ShowShortcut() => SetValue(KeyCapsPropertyKey, ShortcutNames.Describe(Shortcut));

    private static IEnumerable<string> ModifierNames(ModifierKeys modifiers)
    {
        if (modifiers.HasFlag(ModifierKeys.Control)) yield return "Ctrl";
        if (modifiers.HasFlag(ModifierKeys.Alt)) yield return "Alt";
        if (modifiers.HasFlag(ModifierKeys.Shift)) yield return "Shift";
        if (modifiers.HasFlag(ModifierKeys.Windows)) yield return "Win";
    }

    private sealed class Peer(ShortcutBox box) : FrameworkElementAutomationPeer(box), IValueProvider
    {
        public bool IsReadOnly => true;

        public string Value => box.KeyCaps.Count == 0 ? "None" : string.Join(" + ", box.KeyCaps);

        public void SetValue(string value) => throw new InvalidOperationException("Press the keys instead.");

        public override object? GetPattern(PatternInterface patternInterface) =>
            patternInterface == PatternInterface.Value ? this : base.GetPattern(patternInterface);

        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Edit;

        protected override string GetClassNameCore() => nameof(ShortcutBox);
    }
}
