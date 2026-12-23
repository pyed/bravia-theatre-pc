using System.Windows;

namespace BraviaTheatre.UI.Services;

internal static class WindowActivation
{
    /// <summary>
    /// Brings an open window to the front. <see cref="Window.Activate"/> alone leaves a minimized one
    /// in the taskbar, so asking for it again seemed to do nothing.
    /// </summary>
    public static void BringForward(this Window window)
    {
        if (window.WindowState == WindowState.Minimized) SystemCommands.RestoreWindow(window);
        window.Activate();
    }
}
