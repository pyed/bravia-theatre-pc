using System;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using BraviaTheatre.Core.Engine;
using BraviaTheatre.UI.Controls;
using BraviaTheatre.UI.Models;
using BraviaTheatre.UI.Services;

namespace BraviaTheatre.UI.Views;

public partial class SettingsWindow : Window
{
    private readonly AppSettings _settings;
    private readonly Action _onReAuth;
    private readonly Action<bool> _pauseShortcuts;
    private readonly bool _startsThisCopy;

    public event Action<AppSettings>? SettingsSaved;

    public SettingsWindow(AppSettings settings, Action onReAuth, Action<bool> pauseShortcuts)
    {
        InitializeComponent();
        WindowBackdropService.Attach(this, WindowBackdropKind.MainWindow);
        _settings = settings;
        _onReAuth = onReAuth;
        _pauseShortcuts = pauseShortcuts;

        var ver = typeof(App).Assembly.GetName().Version;
        if (ver != null)
        {
            Pages.Tag = $"Version {ver.Major}.{ver.Minor}.{ver.Build}";
            RowAbout.Header = $"BRAVIA Theatre PC {ver.Major}.{ver.Minor}.{ver.Build}";
        }

        var (runEntry, registeredPath) = AutoStartService.InspectRunEntry();
        _startsThisCopy = runEntry == RunEntryState.ThisCopy;
        ChkStartWithWindows.IsChecked = _startsThisCopy;
        if (runEntry == RunEntryState.OtherCopy)
        {
            TxtAutoStartOtherCopy.Text = $"Windows starts another copy at sign-in: {registeredPath}. Turn this on to start this copy instead.";
            TxtAutoStartOtherCopy.Visibility = Visibility.Visible;
        }
        ChkShowRearSpeaker.IsChecked = _settings.ShowRearSpeaker;
        ChkTrayWheelVolume.IsChecked = _settings.TrayWheelVolume;
        ChkShowOnScreenDisplay.IsChecked = _settings.ShowOnScreenDisplay;
        ChkAnnounceFormat.IsChecked = _settings.AnnounceFormat;
        ChkEnableGlobalHotkeys.IsChecked = _settings.EnableGlobalHotkeys;

        ShowShortcuts(_settings);
        TxtStaticHost.Text = _settings.StaticHost ?? "";
        TxtStaticPort.Text = _settings.StaticPort.ToString();

        // Logging Level
        foreach (ComboBoxItem item in CboLogLevel.Items)
        {
            if (string.Equals(item.Tag?.ToString(), _settings.LogLevel, StringComparison.OrdinalIgnoreCase))
            {
                CboLogLevel.SelectedItem = item;
                break;
            }
        }
        if (CboLogLevel.SelectedItem == null) CboLogLevel.SelectedIndex = 0;

        RowLogFiles.ToolTip = DailyLogFile.GetPath(App.GetAppDataDir(), DateTime.Now);
    }

    protected override void OnClosed(EventArgs e)
    {
        _pauseShortcuts(false);
        base.OnClosed(e);
    }

    // Windows would carry out a shortcut that is in use instead of handing its keys to the box.
    private void ShortcutsCard_KeyboardFocusChanged(object sender, KeyboardFocusChangedEventArgs e) =>
        _pauseShortcuts(e.NewFocus is ShortcutBox);

    private void ShowShortcuts(AppSettings settings)
    {
        BoxVolumeUp.Shortcut = settings.HotkeyVolumeUp;
        BoxVolumeDown.Shortcut = settings.HotkeyVolumeDown;
        BoxMute.Shortcut = settings.HotkeyMute;
        BoxNightMode.Shortcut = settings.HotkeyNightMode;
        BoxSoundField.Shortcut = settings.HotkeySoundField;
        BoxVoiceMode.Shortcut = settings.HotkeyVoiceMode;
    }

    private void BtnResetHotkeys_Click(object sender, RoutedEventArgs e) => ShowShortcuts(new AppSettings());

    private void BtnOpenLogFolder_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var folder = DailyLogFile.GetDirectory(App.GetAppDataDir());
            Directory.CreateDirectory(folder);
            Process.Start(new ProcessStartInfo
            {
                FileName = folder,
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Could not open logs folder: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void BtnOpenTaskbarSettings_Click(object sender, RoutedEventArgs e)
    {
        if (!TaskbarSettingsService.TryOpenTaskbarSettings(out var error))
        {
            MessageBox.Show(this, error ?? "Windows Taskbar settings could not be opened.",
                "Could Not Open Taskbar Settings", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    /// <summary>The settings with what the window shows now; the host and port have been checked before.</summary>
    internal AppSettings ReadControls(string staticHost, int port)
    {
        var updated = _settings.Copy();
        updated.ShowRearSpeaker = ChkShowRearSpeaker.IsChecked == true;
        updated.TrayWheelVolume = ChkTrayWheelVolume.IsChecked == true;
        updated.ShowOnScreenDisplay = ChkShowOnScreenDisplay.IsChecked == true;
        updated.AnnounceFormat = ChkAnnounceFormat.IsChecked == true;
        updated.EnableGlobalHotkeys = ChkEnableGlobalHotkeys.IsChecked == true;
        updated.HotkeyVolumeUp = BoxVolumeUp.Shortcut;
        updated.HotkeyVolumeDown = BoxVolumeDown.Shortcut;
        updated.HotkeyMute = BoxMute.Shortcut;
        updated.HotkeyNightMode = BoxNightMode.Shortcut;
        updated.HotkeySoundField = BoxSoundField.Shortcut;
        updated.HotkeyVoiceMode = BoxVoiceMode.Shortcut;
        updated.StaticHost = staticHost;
        updated.StaticPort = port;
        if ((CboLogLevel.SelectedItem as ComboBoxItem)?.Tag is string logLevel)
            updated.LogLevel = logLevel;
        return updated;
    }

    private void BtnSave_Click(object sender, RoutedEventArgs e)
    {
        if (!int.TryParse(TxtStaticPort.Text.Trim(), out var port) || port is < 1 or > 65535)
        {
            MessageBox.Show(this, "Connection port must be a number between 1 and 65535.", "Invalid Settings",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            GoTo(PageConnection, TxtStaticPort);
            return;
        }

        var staticHost = TxtStaticHost.Text.Trim();
        if (staticHost.Length > 0 && !ControlEndpoint.TryNormalizeHost(staticHost, out staticHost))
        {
            MessageBox.Show(this,
                "Enter only the soundbar's IP address or host name, for example 192.168.1.50, without http:// or a port. Leave it empty to find the soundbar automatically.",
                "Invalid Settings", MessageBoxButton.OK, MessageBoxImage.Warning);
            GoTo(PageConnection, TxtStaticHost);
            return;
        }

        // Only a change touches the Run entry. Saving with the box unchanged used to delete an entry
        // that started another copy of the app, because the box shows only this copy's state.
        var startWithWindows = ChkStartWithWindows.IsChecked ?? false;
        var startupChanged = startWithWindows != _startsThisCopy;
        if (startupChanged
            && startWithWindows
            && AutoStartService.IsTemporaryLocation(AutoStartService.GetExecutablePath(), Path.GetTempPath()))
        {
            MessageBox.Show(this,
                "BRAVIA Theatre PC is running from a temporary folder, for example straight from the downloaded zip. Extract the zip to a permanent folder and start it from there, then turn on Start with Windows.",
                "Could Not Save Startup Setting", MessageBoxButton.OK, MessageBoxImage.Warning);
            GoTo(PageGeneral, ChkStartWithWindows);
            return;
        }

        var updated = ReadControls(staticHost, port);
        var validation = GlobalHotkeyService.ValidateSettings(updated);
        if (!validation.Success)
        {
            MessageBox.Show(this, validation.Message, "Invalid Global Hotkeys",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            Pages.SelectedItem = PageShortcuts;
            return;
        }

        var previousRunCommand = AutoStartService.ReadRunCommand();
        if (startupChanged && !AutoStartService.TrySetAutoStart(startWithWindows, out var startupError))
        {
            MessageBox.Show(this, startupError, "Could Not Save Startup Setting",
                MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }

        if (!updated.TrySave(out var saveError))
        {
            if (startupChanged) AutoStartService.TryWriteRunCommand(previousRunCommand, out _);
            MessageBox.Show(this, saveError, "Could Not Save Settings",
                MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }

        SettingsSaved?.Invoke(updated);
        Close();
    }

    // The field in question can be on a page that is not open.
    private void GoTo(TabItem page, UIElement field)
    {
        Pages.SelectedItem = page;
        UpdateLayout();
        field.Focus();
    }

    private void BtnCancel_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private void BtnReAuth_Click(object sender, RoutedEventArgs e)
    {
        Close();
        _onReAuth.Invoke();
    }

    private void BtnCheckUpdates_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo("https://github.com/pyed/bravia-theatre-pc/releases") { UseShellExecute = true });
        }
        catch { }
    }
}
