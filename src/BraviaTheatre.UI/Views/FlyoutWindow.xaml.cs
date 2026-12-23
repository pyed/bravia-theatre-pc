using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using BraviaTheatre.Core.Engine;
using BraviaTheatre.Core.Models;
using BraviaTheatre.UI.Controls;
using BraviaTheatre.UI.Models;
using BraviaTheatre.UI.Services;
using static BraviaTheatre.UI.Services.NativeMethods;

namespace BraviaTheatre.UI.Views;

public partial class FlyoutWindow : Window
{
    private const int DwmwaCloak = 13;
    private const int FramesUntilDrawn = 2;
    private const double FormatGlowStrength = 0.3;
    private static readonly TimeSpan OpenDuration = TimeSpan.FromMilliseconds(220);
    private static readonly TimeSpan CloseDuration = TimeSpan.FromMilliseconds(120);
    private static readonly TimeSpan SearchHintDelay = TimeSpan.FromSeconds(12);

    // Segoe Fluent Icons: a crossed-out speaker, and one with no wave, one, two and three.
    private const string MutedGlyph = "\uE74F";
    private static readonly string[] SpeakerGlyphs = ["\uE992", "\uE993", "\uE994", "\uE995"];

    private static readonly string[] BassLevels = ["min", "mid", "max"];

    private readonly BraviaEngine _engine;
    private readonly Action _onAuthenticate;
    private readonly Action _onChooseSoundbar;
    private readonly Action _onOpenSettings;
    private readonly FlyoutTransitionController _presentation = new();
    private readonly WheelStepCounter _wheel = new();
    private readonly DispatcherTimer _searchHintTimer = new() { Interval = SearchHintDelay };
    private AppSettings _settings;
    private FrameAnimation? _animation;
    private PixelRect? _trayAnchor;
    private FlyoutPlacement _placement;
    private PixelPoint? _lastDeactivationCursor;
    private uint _lastDeactivationMessageTime;
    private SoundbarState? _lastLiveState;
    private string? _badgeKind;
    private bool _inputMenuOpen;
    private bool _deactivatedWhileInputMenuOpen;
    private Action? _afterCloseAction;
    private bool _isUpdatingUi;
    private bool _isSearchHintShown;
    private bool _isCloaked;
    private bool _allowClose;
    private string _bassLevel = "mid";

    public FlyoutWindow(
        BraviaEngine engine,
        AppSettings settings,
        Action onAuthenticate,
        Action onChooseSoundbar,
        Action onOpenSettings)
    {
        InitializeComponent();
        // Assign the shared device limits in code. Referencing const fields through
        // x:Static makes the compiled WPF resource fail at runtime in a single-file
        // publish, even though the XAML compiler accepts it.
        SliderRear.Minimum = BraviaControlRanges.MinimumRearLevel;
        SliderRear.Maximum = BraviaControlRanges.MaximumRearLevel;
        SliderRear.SmallChange = BraviaControlRanges.RearLevelStep;
        _engine = engine;
        _settings = settings;
        _onAuthenticate = onAuthenticate;
        _onChooseSoundbar = onChooseSoundbar;
        _onOpenSettings = onOpenSettings;

        WindowBackdropService.Attach(this, WindowBackdropKind.TransientWindow);
        Deactivated += OnDeactivated;
        Loaded += (_, _) =>
        {
            ApplySettings(_settings);
            UpdateState(_engine.CurrentState);
        };
        // The status card and the rear level change the height while the flyout is open. The window
        // grows downwards by itself, over the taskbar.
        SizeChanged += (_, _) => RepositionIfVisible();
        _searchHintTimer.Tick += (_, _) => ShowSearchHint();
    }

    public void ApplySettings(AppSettings settings)
    {
        _settings = settings;
        PanelRearSpeaker.Visibility = _settings.ShowRearSpeaker ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>
    /// Does ahead of time what made the first opening take a fifth of a second: loading the styles,
    /// building the controls and measuring their text.
    /// </summary>
    internal void Prepare()
    {
        if (IsVisible) return;
        var content = (FrameworkElement)Content;
        content.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        content.Arrange(new Rect(content.DesiredSize));
    }

    internal void ToggleFromTray(TrayActivation activation, PixelRect? trayAnchor)
    {
        var sameDeactivationInteraction = TrayInteractionCorrelator.IsSameInteraction(
            activation,
            _lastDeactivationMessageTime,
            _lastDeactivationCursor,
            trayAnchor,
            _presentation.IsAwaitingCorrelatedTrayToggle);
        var transition = _presentation.ToggleFromTray(sameDeactivationInteraction);
        if (!transition.Exists) return;

        if (transition.Target == FlyoutPresentationState.Opening)
            BeginOpen(transition, trayAnchor);
        else
            BeginClose(transition);
    }

    internal void ShowFlyout(PixelRect? trayAnchor)
    {
        _trayAnchor = trayAnchor ?? _trayAnchor;
        var transition = _presentation.Show();
        if (!transition.Exists)
        {
            if (_presentation.State == FlyoutPresentationState.Open)
                RepositionIfVisible(trayAnchor);
            Activate();
            return;
        }

        BeginOpen(transition, trayAnchor);
    }

    public void RepositionIfVisible() => RepositionIfVisible(null);

    internal void RepositionIfVisible(PixelRect? trayAnchor)
    {
        _trayAnchor = trayAnchor ?? _trayAnchor;
        if (!IsVisible || _presentation.State != FlyoutPresentationState.Open)
            return;

        _placement = ResolvePlacement(_trayAnchor);
        SetWindowPosition(_placement.Bounds.Left, _placement.Bounds.Top);
    }

    internal void ResolveTrayInteraction() => _presentation.ResolveTrayInteraction();

    public void CloseForShutdown()
    {
        _allowClose = true;
        _afterCloseAction = null;
        _searchHintTimer.Stop();
        StopAnimation();
        Close();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_allowClose)
        {
            e.Cancel = true;
            RequestClose(causedByDeactivation: false);
        }
        base.OnClosing(e);
    }

    // Held down, Enter or a letter would flip its setting back and forth, and Page Up would reach full
    // volume in half a second. This runs before the focused control takes the key.
    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (e.IsRepeat && e.Key is Key.M or Key.N or Key.S or Key.V or Key.VolumeMute
                or Key.Return or Key.PageUp or Key.PageDown)
        {
            e.Handled = true;
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled) return;

        if (e.Key == Key.Escape)
        {
            RequestClose(causedByDeactivation: false);
            e.Handled = true;
            return;
        }

        if (!SliderVolume.IsEnabled) return;
        switch (e.Key)
        {
            case Key.Up or Key.Add or Key.OemPlus or Key.VolumeUp:
                _ = _engine.StepVolumeAsync(1);
                break;
            case Key.Down or Key.Subtract or Key.OemMinus or Key.VolumeDown:
                _ = _engine.StepVolumeAsync(-1);
                break;
            case Key.PageUp:
                _ = _engine.StepVolumeAsync(5);
                break;
            case Key.PageDown:
                _ = _engine.StepVolumeAsync(-5);
                break;
            case Key.M or Key.VolumeMute:
                _ = _engine.ToggleMuteAsync();
                break;
            case Key.N:
                _ = _engine.ToggleNightModeAsync();
                break;
            case Key.S:
                _ = _engine.ToggleSoundFieldAsync();
                break;
            case Key.V:
                _ = _engine.ToggleVoiceModeAsync();
                break;
            default:
                return;
        }
        e.Handled = true;
    }

    // The wheel changes the volume wherever the pointer is, and the rear level over its own row.
    protected override void OnPreviewMouseWheel(MouseWheelEventArgs e)
    {
        base.OnPreviewMouseWheel(e);
        if (e.Handled) return;

        var overRear = PanelRearSpeaker.IsMouseOver;
        // On a screen too short for the flyout, the wheel has to scroll it.
        if (!overRear && !VolumeRow.IsMouseOver &&
            MainScrollViewer.ComputedVerticalScrollBarVisibility == Visibility.Visible)
        {
            return;
        }

        e.Handled = true;
        var steps = _wheel.Add(e.Delta);
        if (steps == 0 || !SliderVolume.IsEnabled) return;

        if (overRear)
            SliderRear.Value = Math.Clamp(Math.Round(SliderRear.Value) + steps, SliderRear.Minimum, SliderRear.Maximum);
        else
            _ = _engine.StepVolumeAsync(steps);
    }

    public void UpdateState(SoundbarState state)
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(() => UpdateState(state));
            return;
        }

        _isUpdatingUi = true;
        try
        {
            if (state.Connected) _lastLiveState = state;
            // The engine's state goes back to its defaults while the soundbar is away. Showing that
            // dropped every level to zero for a moment; the last values stay, dimmed, instead.
            var shown = state.Connected ? state : _lastLiveState ?? state;
            var presentation = SoundbarUiPresentationFactory.Create(state);

            TxtDeviceName.Text = state.Connected || _lastLiveState == null
                ? presentation.DeviceName
                : SoundbarUiPresentationFactory.Create(_lastLiveState).DeviceName;
            ShowStatusCard(state, presentation);
            ShowPower(state);
            ShowInput(shown);
            ShowModes(shown, presentation.ControlsEnabled);
            ShowLevels(shown, presentation.ControlsEnabled);
        }
        finally
        {
            _isUpdatingUi = false;
        }
    }

    private void ShowStatusCard(SoundbarState state, SoundbarUiPresentation presentation)
    {
        AuthRequiredCard.Visibility = VisibleIf(presentation.ShowAuthenticationPrompt);
        DeviceAssociationCard.Visibility = VisibleIf(presentation.ShowDeviceAssociationPrompt);
        CodecCard.Visibility = VisibleIf(!presentation.ShowAuthenticationPrompt && !presentation.ShowDeviceAssociationPrompt);
        BtnInputSource.Visibility = VisibleIf(presentation.ControlsEnabled);
        BtnTurnOn.Visibility = VisibleIf(presentation.CanTurnOn);
        SearchingTile.Visibility = VisibleIf(presentation.IsSearching);
        ImgCodecBadge.Visibility = VisibleIf(!presentation.IsSearching);
        ShowBadge(state.CodecBadgeKind);
        FormatGlow.Visibility = VisibleIf(!SystemParameters.HighContrast);

        if (!presentation.IsSearching || !IsVisible)
            EndSearchHint();
        else if (!_isSearchHintShown && !_searchHintTimer.IsEnabled)
            _searchHintTimer.Start();
        // Every failed attempt reports the same state again; the hint stays through those.
        if (!_isSearchHintShown) ShowStatusText(presentation.Title, presentation.Detail);
    }

    private void ShowStatusText(string title, string? detail)
    {
        TxtCodecName.Text = title;
        TxtCodecDetail.Text = detail;
        TxtCodecDetail.Visibility = VisibleIf(!string.IsNullOrEmpty(detail));
    }

    // Someone is looking at the flyout and the soundbar still has not answered.
    internal void ShowSearchHint()
    {
        _searchHintTimer.Stop();
        if (!SearchingTile.IsVisible) return;
        _isSearchHintShown = true;
        ShowStatusText("Soundbar not found", "Still looking. Is it plugged in?");
    }

    private void EndSearchHint()
    {
        _searchHintTimer.Stop();
        _isSearchHintShown = false;
    }

    private void ShowBadge(string badgeKind)
    {
        if (badgeKind == _badgeKind) return;

        var animate = IsVisible && _badgeKind != null;
        _badgeKind = badgeKind;
        ImgPreviousBadge.Source = animate ? ImgCodecBadge.Source : null;
        ImgCodecBadge.Source = IconHelper.GetImageSource(badgeKind);
        if (animate)
        {
            Motion.Set(ImgPreviousBadge, OpacityProperty, 1);
            Motion.To(ImgPreviousBadge, OpacityProperty, 0, 260);
            Motion.Set(ImgCodecBadge, OpacityProperty, 0);
            Motion.To(ImgCodecBadge, OpacityProperty, 1, 220);
            Motion.Set(BadgeScale, ScaleTransform.ScaleXProperty, 0.9);
            Motion.To(BadgeScale, ScaleTransform.ScaleXProperty, 1, 260);
            Motion.Set(BadgeScale, ScaleTransform.ScaleYProperty, 0.9);
            Motion.To(BadgeScale, ScaleTransform.ScaleYProperty, 1, 260);
        }

        var duration = animate ? 320 : 0;
        if (FormatColors.For(badgeKind) is { } color)
        {
            foreach (var stop in FormatGlowBrush.GradientStops)
                Motion.To(stop, Color.FromArgb(stop.Color.A, color.R, color.G, color.B), duration);
            Motion.To(FormatGlow, OpacityProperty, FormatGlowStrength, duration);
        }
        else
        {
            Motion.To(FormatGlow, OpacityProperty, 0, duration);
        }
    }

    private void ShowPower(SoundbarState state)
    {
        var isOn = state.Connected && state.Power;
        BtnHeaderPower.IsEnabled = state.Connected;
        BtnHeaderPower.ToolTip = isOn ? "Turn off" : "Turn on";
        SetBrushResource(IconPower, Shape.FillProperty,
            !state.Connected ? "TextFillColorDisabledBrush"
            : isOn ? "SystemFillColorSuccessBrush"
            : "TextFillColorSecondaryBrush");
        Motion.To(PowerGlow, OpacityProperty, isOn && !SystemParameters.HighContrast ? 1 : 0, IsVisible ? 300 : 0);
        AutomationProperties.SetName(
            BtnHeaderPower,
            state.AuthRequired
                ? "Soundbar power unavailable: Sony account sign-in required"
                : state.DeviceAssociationRequired
                ? "Soundbar power unavailable: choose your soundbar to reconnect"
                : !state.Connected
                ? "Soundbar power: offline"
                : isOn ? "Soundbar power: on" : "Soundbar power: standby");
    }

    private void ShowInput(SoundbarState shown)
    {
        TxtHeaderInput.Text = SoundbarUiPresentationFactory.InputName(shown.Function);
        AutomationProperties.SetName(BtnInputSource, $"Input source: {TxtHeaderInput.Text}");
    }

    private void ShowModes(SoundbarState shown, bool enabled)
    {
        BtnNightMode.IsEnabled = enabled;
        BtnSoundField.IsEnabled = enabled;
        BtnVoiceMode.IsEnabled = enabled;
        BtnNightMode.IsChecked = shown.NightMode;
        BtnSoundField.IsChecked = shown.SoundField;
        BtnVoiceMode.IsChecked = shown.VoiceMode;
    }

    private void ShowLevels(SoundbarState shown, bool enabled)
    {
        SliderVolume.IsEnabled = enabled;
        SliderVolume.IsMuted = shown.Mute;
        if (!SliderVolume.IsDragging)
        {
            SliderVolume.Value = shown.Volume;
            TxtVolumeValue.Text = shown.Volume.ToString();
        }

        BtnSliderMute.IsEnabled = enabled;
        BtnSliderMute.ToolTip = shown.Mute ? "Unmute (M)" : "Mute (M)";
        AutomationProperties.SetName(
            BtnSliderMute,
            shown.Mute ? "Unmute (currently muted)" : "Mute (currently unmuted)");
        IconSpeaker.Text = SpeakerGlyph(shown.Volume, shown.Mute);
        IconSpeakerWaves.Visibility = VisibleIf(!shown.Mute);

        SetBrushResource(TxtVolumeValue, TextBlock.ForegroundProperty,
            !enabled ? "TextFillColorDisabledBrush"
            : shown.Mute ? "TextFillColorTertiaryBrush"
            : "TextFillColorPrimaryBrush");
        var labelBrush = enabled ? "TextFillColorPrimaryBrush" : "TextFillColorDisabledBrush";
        SetBrushResource(TxtBassLabel, TextBlock.ForegroundProperty, labelBrush);
        SetBrushResource(TxtBassLevel, TextBlock.ForegroundProperty, labelBrush);
        SetBrushResource(TxtRearLabel, TextBlock.ForegroundProperty, labelBrush);
        SetBrushResource(TxtRearValue, TextBlock.ForegroundProperty, labelBrush);

        ShowBass(shown.Bass, enabled);

        SliderRear.IsEnabled = enabled;
        if (!SliderRear.IsDragging)
        {
            SliderRear.Value = shown.RearLevel;
            TxtRearValue.Text = FormatRearLevel(shown.RearLevel);
        }
    }

    internal static string SpeakerGlyph(int volume, bool muted) => muted
        ? MutedGlyph
        : SpeakerGlyphs[volume <= 0 ? 0 : volume < 33 ? 1 : volume < 66 ? 2 : 3];

    private static string FormatRearLevel(int level) => level switch
    {
        > 0 => $"+{level}",
        < 0 => $"\u2212{-level}",
        _ => "0"
    };

    private void OnDeactivated(object? sender, EventArgs e)
    {
        if (_allowClose) return;

        CaptureDeactivationContext();

        if (_inputMenuOpen)
        {
            _deactivatedWhileInputMenuOpen = true;
            return;
        }

        RequestClose(causedByDeactivation: true);
    }

    private void CaptureDeactivationContext()
    {
        _lastDeactivationCursor = null;
        if (GetCursorPos(out var cursor))
            _lastDeactivationCursor = new PixelPoint(cursor.X, cursor.Y);
        _lastDeactivationMessageTime = unchecked((uint)GetMessageTime());
    }

    private void RequestClose(bool causedByDeactivation)
    {
        var transition = _presentation.Hide(causedByDeactivation);
        if (transition.Exists) BeginClose(transition);
    }

    private void CloseThen(Action action)
    {
        _afterCloseAction = action;
        RequestClose(causedByDeactivation: false);
    }

    private void BeginOpen(FlyoutTransition transition, PixelRect? trayAnchor)
    {
        StopAnimation();
        _afterCloseAction = null;
        _trayAnchor = trayAnchor ?? _trayAnchor;
        var wasVisible = IsVisible;

        if (!wasVisible)
        {
            RootBorder.Opacity = 0;
            // The control used last must not keep the focus, and its ring, into the next opening.
            FocusManager.SetFocusedElement(this, null);
            // Windows shows a new window at a default position, before it can be placed next to the
            // tray icon. Cloaked, it is laid out, placed and drawn before anyone sees it.
            new WindowInteropHelper(this).EnsureHandle();
            SetCloaked(true);
            Show();
            // Whoever opens the flyout during an outage is waiting for the soundbar.
            _engine.CheckConnection(ConnectionCheckReason.UserIsWaiting);
            UpdateState(_engine.CurrentState);
        }

        UpdateLayout();
        _placement = wasVisible
            ? CalculatePlacement(_trayAnchor)
            : ResolvePlacement(_trayAnchor);
        var target = _placement.Bounds;
        var start = wasVisible && TryGetWindowBounds(out var current)
            ? current
            : OffsetTowardTaskbar(target, _placement.TaskbarEdge, GetAnimationOffset());

        SetWindowPosition(start.Left, start.Top);
        Activate();
        Focus();
        WindowBackdropService.Refresh(this);
        if (!_presentation.IsCurrent(transition))
        {
            SetCloaked(false);
            return;
        }
        StartAnimation(transition, start, target, 1, OpenDuration, wasVisible ? 0 : FramesUntilDrawn);
    }

    private void BeginClose(FlyoutTransition transition)
    {
        StopAnimation();
        if (!IsVisible || !TryGetWindowBounds(out var start))
        {
            FinishTransition(transition);
            return;
        }

        var target = OffsetTowardTaskbar(start, _placement.TaskbarEdge, GetAnimationOffset());
        StartAnimation(transition, start, target, 0, CloseDuration, framesToWait: 0);
    }

    private void StartAnimation(
        FlyoutTransition transition,
        PixelRect start,
        PixelRect target,
        double targetOpacity,
        TimeSpan duration,
        int framesToWait)
    {
        var startOpacity = RootBorder.Opacity;
        var isOpening = transition.Target == FlyoutPresentationState.Opening;
        _animation = FrameAnimation.Start(
            Motion.IsEnabled ? duration : TimeSpan.Zero,
            framesToWait,
            progress =>
            {
                if (!_presentation.IsCurrent(transition))
                {
                    StopAnimation();
                    return;
                }

                // Opening arrives fast and settles; closing leaves without lingering.
                var moved = isOpening ? 1 - Math.Pow(1 - progress, 4) : progress * progress;
                SetWindowPosition(
                    Interpolate(start.Left, target.Left, moved),
                    Interpolate(start.Top, target.Top, moved));
                RootBorder.Opacity = startOpacity + ((targetOpacity - startOpacity) * moved);
                SetCloaked(false);
            },
            () =>
            {
                _animation = null;
                FinishTransition(transition);
            });
    }

    private void FinishTransition(FlyoutTransition transition)
    {
        if (!_presentation.Complete(transition)) return;

        if (_presentation.State == FlyoutPresentationState.Open)
        {
            RootBorder.Opacity = 1;
            SetCloaked(false);
            RepositionIfVisible();
            WindowBackdropService.Refresh(this);
        }
        else if (_presentation.State == FlyoutPresentationState.Hidden)
        {
            RootBorder.Opacity = 0;
            Hide();
            EndSearchHint();
            if (_afterCloseAction is { } action && !_allowClose &&
                !Dispatcher.HasShutdownStarted && !Dispatcher.HasShutdownFinished)
            {
                _afterCloseAction = null;
                Dispatcher.BeginInvoke(action, DispatcherPriority.Background);
            }
        }
    }

    private void StopAnimation()
    {
        _animation?.Stop();
        _animation = null;
    }

    private void SetCloaked(bool cloaked)
    {
        if (_isCloaked == cloaked) return;
        _isCloaked = cloaked;
        var value = cloaked ? 1 : 0;
        _ = DwmSetWindowAttribute(new WindowInteropHelper(this).Handle, DwmwaCloak, ref value, sizeof(int));
    }

    private FlyoutPlacement CalculatePlacement(PixelRect? requestedAnchor)
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        var anchor = requestedAnchor ?? GetCursorAnchor();
        var monitorPoint = new PointNative { X = anchor.CenterX, Y = anchor.CenterY };
        var monitorHandle = MonitorFromPoint(monitorPoint, MonitorDefaultToNearest);
        var monitorInfo = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };

        if (monitorHandle != IntPtr.Zero &&
            GetMonitorInfo(monitorHandle, ref monitorInfo))
        {
            var dpi = Math.Max(96u, GetDpiForWindow(hwnd));
            var margin = (int)Math.Round(12 * dpi / 96d);
            var maximumWidth = Math.Max(
                1,
                (monitorInfo.WorkArea.Right - monitorInfo.WorkArea.Left - (2 * margin)) * 96d / dpi);
            var maximumHeight = Math.Max(
                1,
                (monitorInfo.WorkArea.Bottom - monitorInfo.WorkArea.Top - (2 * margin)) * 96d / dpi);
            if (Math.Abs(MaxWidth - maximumWidth) > 0.5 || Math.Abs(MaxHeight - maximumHeight) > 0.5)
            {
                MaxWidth = maximumWidth;
                MaxHeight = maximumHeight;
                UpdateLayout();
            }

            if (GetWindowRect(hwnd, out var windowRect))
            {
                return FlyoutPlacementCalculator.Calculate(
                    ToPixelRect(monitorInfo.Monitor),
                    ToPixelRect(monitorInfo.WorkArea),
                    anchor,
                    Math.Max(1, windowRect.Right - windowRect.Left),
                    Math.Max(1, windowRect.Bottom - windowRect.Top),
                    margin);
            }
        }

        var fallback = SystemParameters.WorkArea;
        MaxWidth = Math.Max(1, fallback.Width - 24);
        MaxHeight = Math.Max(1, fallback.Height - 24);
        UpdateLayout();
        var width = Math.Max(1, (int)Math.Ceiling(ActualWidth > 0 ? ActualWidth : RootBorder.Width));
        var height = Math.Max(1, (int)Math.Ceiling(ActualHeight > 0 ? ActualHeight : 480));
        var work = new PixelRect((int)fallback.Left, (int)fallback.Top, (int)fallback.Right, (int)fallback.Bottom);
        return FlyoutPlacementCalculator.Calculate(work, work, anchor, width, height, 12);
    }

    private FlyoutPlacement ResolvePlacement(PixelRect? requestedAnchor)
    {
        var initial = CalculatePlacement(requestedAnchor);
        SetWindowPosition(initial.Bounds.Left, initial.Bounds.Top);
        UpdateLayout();
        return CalculatePlacement(requestedAnchor);
    }

    private static PixelRect GetCursorAnchor()
    {
        return GetCursorPos(out var cursor)
            ? PixelRect.FromPositionAndSize(cursor.X, cursor.Y, 1, 1)
            : PixelRect.FromPositionAndSize(0, 0, 1, 1);
    }

    private bool TryGetWindowBounds(out PixelRect bounds)
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd != IntPtr.Zero && GetWindowRect(hwnd, out var rect))
        {
            bounds = ToPixelRect(rect);
            return true;
        }

        bounds = default;
        return false;
    }

    private void SetWindowPosition(int left, int top)
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero) return;
        _ = SetWindowPos(hwnd, IntPtr.Zero, left, top, 0, 0, SwpNoSize | SwpNoZOrder | SwpNoActivate);
    }

    private int GetAnimationOffset()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        var dpi = hwnd == IntPtr.Zero ? 96u : Math.Max(96u, GetDpiForWindow(hwnd));
        return Math.Max(8, (int)Math.Round(16 * dpi / 96d));
    }

    private static PixelRect OffsetTowardTaskbar(PixelRect rect, TaskbarEdge edge, int offset) => edge switch
    {
        TaskbarEdge.Left => PixelRect.FromPositionAndSize(rect.Left - offset, rect.Top, rect.Width, rect.Height),
        TaskbarEdge.Top => PixelRect.FromPositionAndSize(rect.Left, rect.Top - offset, rect.Width, rect.Height),
        TaskbarEdge.Right => PixelRect.FromPositionAndSize(rect.Left + offset, rect.Top, rect.Width, rect.Height),
        _ => PixelRect.FromPositionAndSize(rect.Left, rect.Top + offset, rect.Width, rect.Height)
    };

    private static PixelRect ToPixelRect(RectNative rect) => new(rect.Left, rect.Top, rect.Right, rect.Bottom);

    private static int Interpolate(int start, int end, double progress) =>
        (int)Math.Round(start + ((end - start) * progress));

    private static void SetBrushResource(FrameworkElement element, DependencyProperty property, string resourceKey) =>
        element.SetResourceReference(property, resourceKey);

    private static Visibility VisibleIf(bool condition) => condition ? Visibility.Visible : Visibility.Collapsed;

    private void ShowBass(string bass, bool enabled)
    {
        _bassLevel = NormalizeBassLevel(bass);
        var level = Array.IndexOf(BassLevels, _bassLevel);
        var displayLevel = _bassLevel.ToUpperInvariant();

        TxtBassLevel.Text = displayLevel;
        // The colors of a slider's fill and rail.
        var (reached, rest) = enabled
            ? ("AccentFillColorDefaultBrush", "ControlStrongFillColorDisabledBrush")
            : ("ControlStrongFillColorDisabledBrush", "ControlAltFillColorQuarternaryBrush");
        for (var mark = 0; mark < BassMarks.Children.Count; mark++)
            SetBrushResource((Border)BassMarks.Children[mark], Border.BackgroundProperty, mark > level ? rest : reached);
        BtnBassDecrease.IsEnabled = enabled && level > 0;
        BtnBassIncrease.IsEnabled = enabled && level < BassLevels.Length - 1;
        AutomationProperties.SetName(TxtBassLevel, $"Current bass level: {displayLevel}");
        AutomationProperties.SetName(BtnBassDecrease, $"Decrease bass level from {displayLevel}");
        AutomationProperties.SetName(BtnBassIncrease, $"Increase bass level from {displayLevel}");
    }

    internal static string StepBassLevel(string bass, int direction)
    {
        var index = Array.IndexOf(BassLevels, NormalizeBassLevel(bass));
        return BassLevels[Math.Clamp(index + Math.Sign(direction), 0, BassLevels.Length - 1)];
    }

    private static string NormalizeBassLevel(string? bass) => bass?.ToLowerInvariant() switch
    {
        "min" => "min",
        "max" => "max",
        _ => "mid"
    };

    private void SliderVolume_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!IsInitialized || _isUpdatingUi || TxtVolumeValue == null) return;
        var volume = (int)Math.Round(e.NewValue);
        TxtVolumeValue.Text = volume.ToString();
        _ = _engine.SetVolumeAsync(volume);
    }

    private void SliderRear_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!IsInitialized || _isUpdatingUi || TxtRearValue == null) return;
        var level = (int)Math.Round(e.NewValue);
        TxtRearValue.Text = FormatRearLevel(level);
        _ = _engine.SetRearLevelAsync(level);
    }

    // What the soundbar reported during the drag was kept off the slider; show it now.
    private void Slider_DragEnded(object? sender, EventArgs e) => UpdateState(_engine.CurrentState);

    private void BtnSliderMute_Click(object sender, RoutedEventArgs e) => _ = _engine.ToggleMuteAsync();

    private void BtnBassDecrease_Click(object sender, RoutedEventArgs e) =>
        _ = _engine.SetBassAsync(StepBassLevel(_bassLevel, -1));

    private void BtnBassIncrease_Click(object sender, RoutedEventArgs e) =>
        _ = _engine.SetBassAsync(StepBassLevel(_bassLevel, 1));

    private void BtnSoundField_ToggleRequested(object? sender, EventArgs e) => _ = _engine.ToggleSoundFieldAsync();

    private void BtnNightMode_ToggleRequested(object? sender, EventArgs e) => _ = _engine.ToggleNightModeAsync();

    private void BtnVoiceMode_ToggleRequested(object? sender, EventArgs e) => _ = _engine.ToggleVoiceModeAsync();

    private void BtnPower_Click(object sender, RoutedEventArgs e) => _ = _engine.TogglePowerAsync();

    private void BtnSettings_Click(object sender, RoutedEventArgs e) => CloseThen(_onOpenSettings);

    private void BtnAuthenticate_Click(object sender, RoutedEventArgs e) => CloseThen(_onAuthenticate);

    private void BtnChooseSoundbar_Click(object sender, RoutedEventArgs e) => CloseThen(_onChooseSoundbar);

    private void BtnInputSource_Click(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu();
        var shouldRestoreFocus = false;
        _inputMenuOpen = true;
        _deactivatedWhileInputMenuOpen = false;
        menu.PreviewKeyDown += (_, args) =>
        {
            if (args.Key == Key.Escape)
                shouldRestoreFocus = true;
        };
        menu.Closed += (_, _) =>
        {
            _inputMenuOpen = false;

            if (!IsVisible || _presentation.State != FlyoutPresentationState.Open)
                return;

            if (shouldRestoreFocus || !_deactivatedWhileInputMenuOpen)
            {
                _deactivatedWhileInputMenuOpen = false;
                Activate();
                return;
            }

            _deactivatedWhileInputMenuOpen = false;
            CaptureDeactivationContext();
            RequestClose(causedByDeactivation: true);
        };

        foreach (var input in new[] { "hdmi", "tv", "bluetooth" })
        {
            var targetInput = input;
            var item = new MenuItem
            {
                Header = SoundbarUiPresentationFactory.InputName(input),
                IsCheckable = true,
                IsChecked = string.Equals(_engine.CurrentState.Function, input, StringComparison.OrdinalIgnoreCase)
            };
            item.Click += (_, _) =>
            {
                shouldRestoreFocus = true;
                _ = _engine.SetFunctionAsync(targetInput);
            };
            menu.Items.Add(item);
        }

        menu.PlacementTarget = BtnInputSource;
        menu.Placement = PlacementMode.Bottom;
        menu.IsOpen = true;
    }
}
