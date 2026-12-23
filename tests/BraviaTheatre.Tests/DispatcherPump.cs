using System.Diagnostics;
using System.Windows.Threading;

namespace BraviaTheatre.Tests;

/// <summary>Lets the UI thread's timers and messages run in the middle of a test on that thread.</summary>
internal static class DispatcherPump
{
    public static void For(TimeSpan duration)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = duration };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            frame.Continue = false;
        };
        timer.Start();
        Dispatcher.PushFrame(frame);
    }

    /// <returns>False when the condition still does not hold after five seconds.</returns>
    public static bool Until(Func<bool> condition)
    {
        var waited = Stopwatch.StartNew();
        while (!condition())
        {
            if (waited.Elapsed > TimeSpan.FromSeconds(5)) return false;
            For(TimeSpan.FromMilliseconds(5));
        }

        return true;
    }
}
