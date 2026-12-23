using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using BraviaTheatre.Core;
using BraviaTheatre.Core.Auth;
using BraviaTheatre.UI.Services;
using Microsoft.Web.WebView2.Core;

namespace BraviaTheatre.UI.Views;

public partial class AuthDialog : Window
{
    private readonly SonyCredentialLifecycle _credentialLifecycle;
    private readonly CancellationTokenSource _lifetimeCts = new();
    private string? _codeVerifier;
    private string? _expectedState;
    private string? _authUrl;
    private bool _isManualMode = false;
    private bool _isProcessing = false;
    private bool _isClosed;
    private string? _webViewSessionDirectory;
    private CoreWebView2Environment? _webViewEnvironment;
    private readonly List<Window> _popups = new();

    private const string LoadingSignInText = "Loading Sony sign-in…";
    private const string LoadingSignInHint = "Use your account from the BRAVIA Connect app";
    private const string CompleteText = "Complete and connect";
    private const string ToManualModeText = "Switch to manual mode (F12)";
    private const string ToAutomaticModeText = "Switch back to automatic sign-in (F12)";

    public AuthDialog(SonyCredentialLifecycle credentialLifecycle)
    {
        InitializeComponent();
        WindowBackdropService.Attach(this, WindowBackdropKind.MainWindow);
        _credentialLifecycle = credentialLifecycle;
    }

    private async void Window_Loaded(object sender, RoutedEventArgs e)
    {
        // Generate PKCE credentials for this OAuth session
        var (authUrl, codeVerifier, state) = SonyOAuth.StartOAuthLogin();
        _authUrl = authUrl;
        _codeVerifier = codeVerifier;
        _expectedState = state;

        try
        {
            await InitializeAutoLoginAsync(_lifetimeCts.Token);
        }
        catch (OperationCanceledException) when (_lifetimeCts.IsCancellationRequested)
        {
            // Window is closing.
        }
    }

    private async Task InitializeAutoLoginAsync(CancellationToken cancellationToken)
    {
        try
        {
            ShowProgress(LoadingSignInText, LoadingSignInHint);

            _webViewSessionDirectory = WebViewProfileService.PrepareSessionDirectory(App.GetAppDataDir());
            var env = await CoreWebView2Environment.CreateAsync(userDataFolder: _webViewSessionDirectory);
            cancellationToken.ThrowIfCancellationRequested();
            _webViewEnvironment = env;
            await AuthWebView.EnsureCoreWebView2Async(env);
            cancellationToken.ThrowIfCancellationRequested();

            AuthWebView.CoreWebView2.Settings.IsStatusBarEnabled = false;
            AuthWebView.CoreWebView2.Settings.AreDevToolsEnabled = false;
            AuthWebView.CoreWebView2.Settings.AreDefaultContextMenusEnabled = false;
            AuthWebView.CoreWebView2.Settings.AreBrowserAcceleratorKeysEnabled = false;
            AuthWebView.CoreWebView2.Settings.IsPasswordAutosaveEnabled = false;

            // Intercept the custom scheme redirect callback
            AuthWebView.CoreWebView2.NavigationStarting += CoreWebView2_NavigationStarting;
            AuthWebView.CoreWebView2.NewWindowRequested += CoreWebView2_NewWindowRequested;
            AuthWebView.CoreWebView2.ProcessFailed += CoreWebView2_ProcessFailed;
            AuthWebView.CoreWebView2.DOMContentLoaded += CoreWebView2_DOMContentLoaded;
            AuthWebView.NavigationCompleted += AuthWebView_NavigationCompleted;

            AuthWebView.Source = new Uri(_authUrl!);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            App.Log($"WebView2 initialization failed ({ex.GetType().Name}); falling back to manual mode.", DiagnosticLevel.Critical);
            SwitchToManualMode();
        }
    }

    // The browser is a window of its own, and Windows draws it over anything WPF puts in its place.
    // The progress used to be behind it, so sign-in looked stuck while the keys were fetched.
    internal void ShowProgress(string status, string hint)
    {
        TxtProgressStatus.Text = status;
        TxtProgressHint.Text = hint;
        ProgressPanel.Visibility = Visibility.Visible;
        AuthWebView.Visibility = Visibility.Hidden;
    }

    internal void HideProgress()
    {
        ProgressPanel.Visibility = Visibility.Collapsed;
        AuthWebView.Visibility = Visibility.Visible;
    }

    private async Task ProcessAuthCallbackAsync(string codeOrUrl)
    {
        if (_isProcessing) return;
        _isProcessing = true;

        if (string.IsNullOrWhiteSpace(codeOrUrl))
        {
            MessageBox.Show(this, "Please paste the complete Sony callback URL.", "Input Required", MessageBoxButton.OK, MessageBoxImage.Warning);
            _isProcessing = false;
            return;
        }

        if (string.IsNullOrEmpty(_codeVerifier))
        {
            MessageBox.Show("OAuth login session is not initialized.", "Session Error", MessageBoxButton.OK, MessageBoxImage.Warning);
            _isProcessing = false;
            return;
        }

        ShowProgress("Connecting to your soundbar…", "This takes a few seconds");
        BtnManualComplete.Content = "Connecting…";
        BtnManualComplete.IsEnabled = false;

        try
        {
            var creds = await SonyOAuth.CompleteOAuthFlowAsync(
                codeOrUrl,
                _codeVerifier,
                _expectedState,
                _lifetimeCts.Token,
                SelectDeviceAsync);

            var installResult = await _credentialLifecycle.InstallAsync(creds, _lifetimeCts.Token);
            if (installResult.Status != CredentialRenewalStatus.Succeeded)
            {
                throw new InvalidOperationException(
                    installResult.Diagnostic ?? "Could not save protected Sony credentials.");
            }

            App.Log("OAuth flow and local key exchange completed successfully.", DiagnosticLevel.Info);
            if (_isClosed) return;
            DialogResult = true;
            Close();
        }
        catch (OperationCanceledException) when (_lifetimeCts.IsCancellationRequested || _isClosed)
        {
            // Closing/canceling the dialog is not an authentication error.
        }
        catch (OperationCanceledException)
        {
            // The soundbar choice was cancelled.
            EndProcessing();
            RestartAutomaticSignIn();
        }
        catch (Exception ex)
        {
            EndProcessing();

            var detail = ex is InvalidOperationException or ArgumentException
                ? ex.Message
                : "Sony sign-in could not be completed. Please try again.";
            MessageBox.Show($"Authentication and key exchange failed:\n\n{detail}", "Authentication Error", MessageBoxButton.OK, MessageBoxImage.Error);
            RestartAutomaticSignIn();
        }
    }

    private void EndProcessing()
    {
        _isProcessing = false;
        HideProgress();
        BtnManualComplete.Content = CompleteText;
        BtnManualComplete.IsEnabled = true;
    }

    // The authorization code of a failed or cancelled exchange is spent, and the view still shows
    // the page that redirected, so automatic sign-in could only be retried by closing and reopening
    // the dialog (on first run, closing it exits the app). Manual mode needs nothing: opening the
    // browser again yields a new code for the same login.
    private void RestartAutomaticSignIn()
    {
        if (_isClosed || _isManualMode || AuthWebView.CoreWebView2 is not { } view) return;

        var (authUrl, codeVerifier, state) = SonyOAuth.StartOAuthLogin();
        _authUrl = authUrl;
        _codeVerifier = codeVerifier;
        _expectedState = state;
        ShowProgress(LoadingSignInText, LoadingSignInHint);
        view.Navigate(authUrl);
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.F12) return;
        e.Handled = true;
        BtnToggleMode_Click(sender, e);
    }

    private void BtnOpenBrowser_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (string.IsNullOrEmpty(_authUrl))
            {
                var (authUrl, codeVerifier, state) = SonyOAuth.StartOAuthLogin();
                _authUrl = authUrl;
                _codeVerifier = codeVerifier;
                _expectedState = state;
            }

            Process.Start(new ProcessStartInfo(_authUrl) { UseShellExecute = true });
        }
        catch (Exception)
        {
            MessageBox.Show("Failed to open the Sony sign-in page in your browser.",
                "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async void BtnComplete_Click(object sender, RoutedEventArgs e)
    {
        await ProcessAuthCallbackAsync(TxtAuthCode.Text.Trim());
    }

    private void BtnToggleMode_Click(object sender, RoutedEventArgs e)
    {
        if (_isManualMode)
        {
            SwitchToAutoMode();
        }
        else
        {
            SwitchToManualMode();
        }
    }

    private void SwitchToManualMode()
    {
        _isManualMode = true;
        PanelAutoMode.Visibility = Visibility.Collapsed;
        PanelManualMode.Visibility = Visibility.Visible;
        BtnManualComplete.Visibility = Visibility.Visible;
        BtnToggleMode.Content = ToAutomaticModeText;
        TxtSubtitle.Text = "Manual mode: Open login in browser and paste the authorization callback URL";
    }

    private void SwitchToAutoMode()
    {
        _isManualMode = false;
        PanelManualMode.Visibility = Visibility.Collapsed;
        PanelAutoMode.Visibility = Visibility.Visible;
        BtnManualComplete.Visibility = Visibility.Collapsed;
        BtnToggleMode.Content = ToManualModeText;
        TxtSubtitle.Text = "Sign in with your Sony account to connect your BRAVIA Theatre system";
    }

    private void BtnCancel_Click(object sender, RoutedEventArgs e)
    {
        _lifetimeCts.Cancel();
        DialogResult = false;
        Close();
    }

    protected override void OnClosed(EventArgs e)
    {
        _isClosed = true;
        _lifetimeCts.Cancel();
        int? browserProcessId = null;
        try
        {
            foreach (var popup in _popups.ToArray())
                popup.Close();
            if (AuthWebView.CoreWebView2 != null)
            {
                browserProcessId = checked((int)AuthWebView.CoreWebView2.BrowserProcessId);
                AuthWebView.CoreWebView2.NavigationStarting -= CoreWebView2_NavigationStarting;
                AuthWebView.CoreWebView2.NewWindowRequested -= CoreWebView2_NewWindowRequested;
                AuthWebView.CoreWebView2.ProcessFailed -= CoreWebView2_ProcessFailed;
                AuthWebView.CoreWebView2.DOMContentLoaded -= CoreWebView2_DOMContentLoaded;
            }
            AuthWebView.NavigationCompleted -= AuthWebView_NavigationCompleted;
            AuthWebView.Dispose();
        }
        catch
        {
            // The WebView may be only partially initialized.
        }
        _lifetimeCts.Dispose();
        _ = CleanupWebViewProfileAsync(_webViewSessionDirectory, browserProcessId);
        base.OnClosed(e);
    }

    private static async Task CleanupWebViewProfileAsync(string? sessionDirectory, int? browserProcessId)
    {
        try
        {
            await WebViewProfileService.CleanupSessionAsync(sessionDirectory, browserProcessId);
        }
        catch (Exception ex)
        {
            App.Log($"WebView2 profile cleanup warning ({ex.GetType().Name}).", DiagnosticLevel.Info);
        }
    }

    private async void CoreWebView2_NavigationStarting(object? sender, CoreWebView2NavigationStartingEventArgs args) =>
        await InterceptCallbackAsync(args, popup: null);

    private async Task InterceptCallbackAsync(CoreWebView2NavigationStartingEventArgs args, Window? popup)
    {
        if (!Uri.TryCreate(args.Uri, UriKind.Absolute, out var uri) ||
            !uri.Scheme.Equals("ssh-app", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        args.Cancel = true;
        popup?.Close();
        if (!uri.Host.Equals("signin", StringComparison.OrdinalIgnoreCase))
        {
            MessageBox.Show(this, "Sony returned an unexpected callback address. Start sign-in again.",
                "Authentication Error", MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }

        await ProcessAuthCallbackAsync(args.Uri);
    }

    private async void CoreWebView2_NewWindowRequested(object? sender, CoreWebView2NewWindowRequestedEventArgs args)
    {
        // Left to WebView2, a popup (social sign-in, for example) opens in a window this dialog
        // does not watch, so a callback that lands there is never seen and sign-in hangs. Host
        // it here and intercept the callback the same way. Blocked if it cannot be hosted.
        args.Handled = true;
        if (_isClosed || _webViewEnvironment is not { } environment) return;

        var deferral = args.GetDeferral();
        try
        {
            var view = new Microsoft.Web.WebView2.Wpf.WebView2();
            var popup = new Window
            {
                Owner = this,
                Title = Title,
                Width = 520,
                Height = 680,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                ShowInTaskbar = false,
                Content = view
            };
            popup.Closed += (_, _) =>
            {
                _popups.Remove(popup);
                view.Dispose();
            };
            _popups.Add(popup);
            popup.Show();

            await view.EnsureCoreWebView2Async(environment);
            view.CoreWebView2.NavigationStarting += async (_, navigation) => await InterceptCallbackAsync(navigation, popup);
            view.CoreWebView2.WindowCloseRequested += (_, _) => popup.Close();
            args.NewWindow = view.CoreWebView2;
        }
        catch (Exception ex)
        {
            App.Log($"Sign-in popup could not be opened ({ex.GetType().Name}).", DiagnosticLevel.Critical);
        }
        finally
        {
            deferral.Complete();
        }
    }

    private void CoreWebView2_ProcessFailed(object? sender, CoreWebView2ProcessFailedEventArgs args)
    {
        if (args.ProcessFailedKind is not (CoreWebView2ProcessFailedKind.BrowserProcessExited
            or CoreWebView2ProcessFailedKind.RenderProcessExited
            or CoreWebView2ProcessFailedKind.RenderProcessUnresponsive))
        {
            return;
        }

        // A crashed or hung page leaves the dialog blank; manual sign-in still works.
        App.Log($"WebView2 sign-in stopped working ({args.ProcessFailedKind}); switching to manual mode.", DiagnosticLevel.Critical);
        if (_isClosed || _isProcessing) return;
        HideProgress();
        SwitchToManualMode();
    }

    // A page that is slow to finish can be used long before it has.
    private void CoreWebView2_DOMContentLoaded(object? sender, CoreWebView2DOMContentLoadedEventArgs args) => ShowPage();

    // Also raised for a page that could not be loaded, which then says so itself.
    private void AuthWebView_NavigationCompleted(object? sender, CoreWebView2NavigationCompletedEventArgs args) => ShowPage();

    private void ShowPage()
    {
        if (!_isProcessing && !_isClosed) HideProgress();
    }

    private Task<string?> SelectDeviceAsync(
        System.Collections.Generic.IReadOnlyList<SonyDeviceInfo> devices,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!Dispatcher.CheckAccess())
        {
            return Dispatcher.InvokeAsync(() => SelectDeviceAsync(devices, cancellationToken)).Task.Unwrap();
        }

        var dialog = new DeviceSelectionDialog(devices)
        {
            Owner = this,
            WindowStartupLocation = WindowStartupLocation.CenterOwner
        };
        return Task.FromResult(dialog.ShowDialog() == true ? dialog.SelectedDeviceId : null);
    }
}
