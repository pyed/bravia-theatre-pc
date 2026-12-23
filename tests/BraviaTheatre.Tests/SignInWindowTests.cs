using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using BraviaTheatre.Core.Auth;
using BraviaTheatre.UI.Views;
using Microsoft.Web.WebView2.Wpf;

namespace BraviaTheatre.Tests;

public class SignInWindowTests(WpfApplicationFixture wpf)
{
    /// <remarks>The dialog is never shown here: it would load Sony's sign-in page.</remarks>
    [Fact]
    public void BrowserIsOutOfSightWhileProgressShows() => wpf.Run(() =>
    {
        // Windows draws the browser over anything WPF puts in its place, so the progress was never seen.
        var dialog = new AuthDialog(new SonyCredentialLifecycle(
            null,
            static (_, _, _, _) => throw new InvalidOperationException("No renewal in this test."),
            static (_, _) => Task.CompletedTask));
        try
        {
            var browser = Assert.IsType<WebView2>(dialog.FindName("AuthWebView"));
            var progress = Assert.IsType<StackPanel>(dialog.FindName("ProgressPanel"));
            Assert.Equal((Visibility.Hidden, Visibility.Visible), (browser.Visibility, progress.Visibility));

            dialog.HideProgress();
            Assert.Equal((Visibility.Visible, Visibility.Collapsed), (browser.Visibility, progress.Visibility));

            dialog.ShowProgress("Connecting", "A moment");
            Assert.Equal((Visibility.Hidden, Visibility.Visible), (browser.Visibility, progress.Visibility));
        }
        finally
        {
            dialog.Close();
        }
    });

    [Fact]
    public void SoundbarsAreNamedForEveryone() => wpf.Run(() =>
    {
        var dialog = new DeviceSelectionDialog(
        [
            new SonyDeviceInfo("synthetic-1", "Living room", "Speaker", ModelName: "HT-A9000"),
            new SonyDeviceInfo("synthetic-2", "HT-A8000", "Speaker", ModelName: "HT-A8000")
        ]);
        try
        {
            WpfApplicationFixture.ShowOutOfSight(dialog);
            var list = Assert.IsType<ListBox>(dialog.FindName("DeviceList"));
            var rows = list.Items.Cast<object>()
                .Select(item => Assert.IsType<ListBoxItem>(list.ItemContainerGenerator.ContainerFromItem(item)))
                .ToArray();

            // A screen reader read out the name of the class for each of them.
            Assert.Equal(["Living room", "HT-A8000"], rows.Select(AutomationProperties.GetName));
            Assert.Equal("synthetic-1", dialog.SelectedDeviceId);
        }
        finally
        {
            dialog.Close();
        }
    });

    [Theory]
    [InlineData("Living room", "HT-A9000", true)]
    [InlineData("HT-A9000", "ht-a9000", false)]
    [InlineData("HT-A9000", null, false)]
    public void ModelIsShownOnlyBesideAnotherName(string name, string? model, bool expected) =>
        Assert.Equal(expected, new SonyDeviceInfo("synthetic", name, "Speaker", ModelName: model).HasOwnName);
}
