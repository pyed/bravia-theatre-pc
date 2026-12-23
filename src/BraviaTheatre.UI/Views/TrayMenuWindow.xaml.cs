using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using BraviaTheatre.Core.Models;
using BraviaTheatre.UI.Services;
using static BraviaTheatre.UI.Services.NativeMethods;

namespace BraviaTheatre.UI.Views;

public partial class TrayMenuWindow : Window
{
    private const string MuteGlyph = "\uE74F";
    private const string UnmuteGlyph = "\uE995";

    private readonly Action _toggleMute;
    private readonly Action _togglePower;
    private readonly Action _openControls;
    private readonly Action _openSettings;
    private readonly Action _openAccount;
    private readonly Action _exit;
    private bool _isDismissing;
    private bool _allowClose;

    public TrayMenuWindow(
        Action toggleMute,
        Action togglePower,
        Action openControls,
        Action openSettings,
        Action openAccount,
        Action exit)
    {
        InitializeComponent();
        _toggleMute = toggleMute;
        _togglePower = togglePower;
        _openControls = openControls;
        _openSettings = openSettings;
        _openAccount = openAccount;
        _exit = exit;

        WindowBackdropService.Attach(this, WindowBackdropKind.TransientWindow);
        Deactivated += (_, _) => Dismiss();
    }

    public event EventHandler? Dismissed;

    public void UpdateState(SoundbarState state)
    {
        var presentation = SoundbarUiPresentationFactory.Create(state);
        TxtDeviceName.Text = presentation.DeviceName;
        TxtStatus.Text = presentation.TrayMenuHeader;

        // Only what works right now: a menu is read top to bottom, and rows that do nothing get in the way.
        SoundbarRows.Visibility = VisibleIf(state.Connected);
        BtnMute.Visibility = VisibleIf(presentation.ControlsEnabled);
        BtnMute.Content = state.Mute ? "Unmute" : "Mute";
        BtnMute.Tag = state.Mute ? UnmuteGlyph : MuteGlyph;
        BtnPower.Content = state.Power ? "Turn off" : "Turn on";
    }

    internal void ShowMenu(PixelRect? requestedAnchor)
    {
        _isDismissing = false;
        // The row chosen last time must not keep the focus, and its ring, into this opening.
        FocusManager.SetFocusedElement(this, null);
        Show();
        UpdateLayout();

        var handle = new WindowInteropHelper(this).Handle;
        var anchor = requestedAnchor ?? GetCursorAnchor();
        var monitorPoint = new PointNative { X = anchor.CenterX, Y = anchor.CenterY };
        var monitorHandle = MonitorFromPoint(monitorPoint, MonitorDefaultToNearest);
        var monitorInfo = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };

        if (handle != IntPtr.Zero &&
            monitorHandle != IntPtr.Zero &&
            GetMonitorInfo(monitorHandle, ref monitorInfo) &&
            GetWindowRect(handle, out var windowRect))
        {
            var dpi = Math.Max(96u, GetDpiForWindow(handle));
            var margin = Math.Max(8, (int)Math.Round(8 * dpi / 96d));
            var placement = FlyoutPlacementCalculator.Calculate(
                ToPixelRect(monitorInfo.Monitor),
                ToPixelRect(monitorInfo.WorkArea),
                anchor,
                Math.Max(1, windowRect.Right - windowRect.Left),
                Math.Max(1, windowRect.Bottom - windowRect.Top),
                margin);

            _ = SetWindowPos(
                handle,
                IntPtr.Zero,
                placement.Bounds.Left,
                placement.Bounds.Top,
                0,
                0,
                SwpNoSize | SwpNoZOrder | SwpNoActivate);
        }

        Activate();
        Focus();
        WindowBackdropService.Refresh(this);
    }

    internal void Dismiss()
    {
        if (!IsVisible || _isDismissing) return;
        _isDismissing = true;
        Hide();
        try
        {
            Dismissed?.Invoke(this, EventArgs.Empty);
        }
        finally
        {
            _isDismissing = false;
        }
    }

    internal void CloseForShutdown()
    {
        _allowClose = true;
        _isDismissing = true;
        Close();
    }

    // The window is created once and reused. Alt+F4 while the menu had focus closed it for good,
    // and every later right-click on the tray icon then threw (Show after Close) into an error
    // dialog. Only shutdown may close it; anything else dismisses it like a click elsewhere.
    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_allowClose)
        {
            e.Cancel = true;
            Dismiss();
        }

        base.OnClosing(e);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled) return;

        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            Dismiss();
        }
        else if (e.Key is Key.Down or Key.Up && Keyboard.FocusedElement == this)
        {
            // The menu opens with no row selected; the arrows then start at either end, as in any menu.
            e.Handled = true;
            Rows.MoveFocus(new TraversalRequest(e.Key == Key.Down
                ? FocusNavigationDirection.First
                : FocusNavigationDirection.Last));
        }
    }

    private void Mute_Click(object sender, RoutedEventArgs e) => RunAfterDismiss(_toggleMute);

    private void Power_Click(object sender, RoutedEventArgs e) => RunAfterDismiss(_togglePower);

    private void OpenControls_Click(object sender, RoutedEventArgs e) => RunAfterDismiss(_openControls);

    private void Settings_Click(object sender, RoutedEventArgs e) => RunAfterDismiss(_openSettings);

    private void Account_Click(object sender, RoutedEventArgs e) => RunAfterDismiss(_openAccount);

    private void Exit_Click(object sender, RoutedEventArgs e) => RunAfterDismiss(_exit);

    private void RunAfterDismiss(Action action)
    {
        Dismiss();
        if (!Dispatcher.HasShutdownStarted && !Dispatcher.HasShutdownFinished)
            Dispatcher.BeginInvoke(action, DispatcherPriority.Background);
    }

    private static Visibility VisibleIf(bool condition) => condition ? Visibility.Visible : Visibility.Collapsed;

    private static PixelRect GetCursorAnchor() =>
        GetCursorPos(out var cursor)
            ? PixelRect.FromPositionAndSize(cursor.X, cursor.Y, 1, 1)
            : PixelRect.FromPositionAndSize(0, 0, 1, 1);

    private static PixelRect ToPixelRect(RectNative rect) =>
        new(rect.Left, rect.Top, rect.Right, rect.Bottom);
}
