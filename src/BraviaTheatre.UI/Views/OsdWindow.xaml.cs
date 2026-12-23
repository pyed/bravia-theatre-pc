using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using BraviaTheatre.Core.Models;
using BraviaTheatre.UI.Controls;
using BraviaTheatre.UI.Services;
using static BraviaTheatre.UI.Services.NativeMethods;

namespace BraviaTheatre.UI.Views;

/// <summary>
/// Shows for a moment what a shortcut or a gesture on the tray icon did. Without it the only answer
/// to a shortcut was the sound itself, and none at all when the soundbar was off or away.
/// </summary>
/// <remarks>It never takes the focus or the pointer: it appears over whatever the user is doing.</remarks>
public partial class OsdWindow : Window
{
    private const int GwlExStyle = -20;
    private const long WsExTransparent = 0x00000020;
    private const long WsExToolWindow = 0x00000080;
    private const long WsExNoActivate = 0x08000000;
    private const double RiseDistance = 8;
    private const double BottomMargin = 12;
    private const int FadeInMilliseconds = 120;
    private const int FadeOutMilliseconds = 180;
    private static readonly TimeSpan ShowTime = TimeSpan.FromMilliseconds(1600);

    private readonly DispatcherTimer _showTimer;
    private readonly DispatcherTimer _fadeTimer;
    private OsdSubject _subject;
    private bool _isFadingOut;

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern IntPtr GetWindowLongPtr(IntPtr hwnd, int index);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    private static extern IntPtr SetWindowLongPtr(IntPtr hwnd, int index, IntPtr value);

    public OsdWindow()
    {
        InitializeComponent();
        _showTimer = new DispatcherTimer { Interval = ShowTime };
        _showTimer.Tick += (_, _) => FadeOut();
        _fadeTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(FadeOutMilliseconds) };
        _fadeTimer.Tick += (_, _) => HideNow();
        SourceInitialized += (_, _) =>
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            var style = GetWindowLongPtr(hwnd, GwlExStyle).ToInt64();
            SetWindowLongPtr(hwnd, GwlExStyle, new IntPtr(style | WsExTransparent | WsExToolWindow | WsExNoActivate));
        };
    }

    public void Show(OsdSubject subject, SoundbarState state)
    {
        _subject = subject;
        _showTimer.Stop();
        _fadeTimer.Stop();
        ShowState(state);

        if (!IsVisible)
        {
            ContrastColors.Apply(this, SystemParameters.HighContrast);
            Motion.Set(RootBorder, OpacityProperty, 0);
            Motion.Set(Rise, TranslateTransform.YProperty, RiseDistance);
            Show();
        }

        UpdateLayout();
        PlaceAboveTaskbar();
        _isFadingOut = false;
        Motion.To(RootBorder, OpacityProperty, 1, FadeInMilliseconds);
        Motion.To(Rise, TranslateTransform.YProperty, 0, FadeInMilliseconds);
        _showTimer.Start();
    }

    /// <summary>Follows the soundbar while the display is up, for instance when it refuses the change.</summary>
    public void UpdateState(SoundbarState state)
    {
        if (IsVisible && !_isFadingOut) ShowState(state);
    }

    public void HideNow()
    {
        _showTimer.Stop();
        _fadeTimer.Stop();
        if (IsVisible) Hide();
    }

    private void FadeOut()
    {
        _showTimer.Stop();
        _isFadingOut = true;
        Motion.To(RootBorder, OpacityProperty, 0, FadeOutMilliseconds);
        _fadeTimer.Start();
    }

    private void ShowState(SoundbarState state)
    {
        var presentation = SoundbarUiPresentationFactory.Create(state);
        var isAvailable = presentation.ControlsEnabled;
        var showsLevel = isAvailable && _subject is (OsdSubject.Volume or OsdSubject.Mute);
        LevelPanel.Visibility = VisibleIf(showsLevel);
        MessagePanel.Visibility = VisibleIf(!showsLevel);

        if (showsLevel)
        {
            IconSpeaker.Text = FlyoutWindow.SpeakerGlyph(state.Volume, state.Mute);
            IconSpeakerWaves.Visibility = VisibleIf(!state.Mute);
            LevelBar.Value = state.Volume;
            LevelBar.SetResourceReference(ForegroundProperty,
                state.Mute ? "ControlStrongFillColorDefaultBrush" : "AccentFillColorDefaultBrush");
            TxtLevel.Text = state.Volume.ToString();
            TxtLevel.SetResourceReference(ForegroundProperty,
                state.Mute ? "TextFillColorTertiaryBrush" : "TextFillColorPrimaryBrush");
            return;
        }

        // Off is an answer to the power button and a reason for everything else.
        var isPower = _subject == OsdSubject.Power && state.Connected;
        var (name, detail) = _subject switch
        {
            _ when isPower => (presentation.DeviceName, OnOrOff(state.Power)),
            _ when !isAvailable => (presentation.Title, presentation.Detail),
            OsdSubject.NightMode => ("Night mode", OnOrOff(state.NightMode)),
            OsdSubject.SoundField => ("Sound field", OnOrOff(state.SoundField)),
            OsdSubject.VoiceMode => ("Voice mode", OnOrOff(state.VoiceMode)),
            _ => (presentation.Title, presentation.Detail)
        };
        TxtMessage.Text = name;
        TxtMessageDetail.Text = detail;
        TxtMessageDetail.Visibility = VisibleIf(!string.IsNullOrEmpty(detail));
        PowerIcon.Visibility = VisibleIf(isPower);
        NightModeIcon.Visibility = VisibleIf(isAvailable && _subject == OsdSubject.NightMode);
        SoundFieldIcon.Visibility = VisibleIf(isAvailable && _subject == OsdSubject.SoundField);
        VoiceModeIcon.Visibility = VisibleIf(isAvailable && _subject == OsdSubject.VoiceMode);
        ImgFormat.Visibility = VisibleIf(isAvailable && _subject == OsdSubject.Format);
        if (ImgFormat.Visibility == Visibility.Visible)
            ImgFormat.Source = IconHelper.GetImageSource(state.CodecBadgeKind);
    }

    private static string OnOrOff(bool isOn) => isOn ? "On" : "Off";

    private static Visibility VisibleIf(bool condition) => condition ? Visibility.Visible : Visibility.Collapsed;

    // Where Windows shows its own volume: centred, just above the taskbar.
    private void PlaceAboveTaskbar()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        var monitorInfo = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (!GetMonitorInfo(MonitorFromPoint(default, MonitorDefaultToPrimary), ref monitorInfo)) return;

        // The first move can bring the window to a display at another scale, which changes its size.
        for (var pass = 0; pass < 2; pass++)
        {
            if (!GetWindowRect(hwnd, out var rect)) return;
            var margin = (int)Math.Round(BottomMargin * Math.Max(96u, GetDpiForWindow(hwnd)) / 96d);
            var area = monitorInfo.WorkArea;
            _ = SetWindowPos(
                hwnd,
                IntPtr.Zero,
                area.Left + ((area.Right - area.Left - (rect.Right - rect.Left)) / 2),
                area.Bottom - (rect.Bottom - rect.Top) - margin,
                0,
                0,
                SwpNoSize | SwpNoZOrder | SwpNoActivate);
            UpdateLayout();
        }
    }
}
