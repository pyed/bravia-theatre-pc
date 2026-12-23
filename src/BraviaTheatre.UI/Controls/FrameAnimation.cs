using System;
using System.Diagnostics;
using System.Windows.Media;
using System.Windows.Threading;

namespace BraviaTheatre.UI.Controls;

/// <summary>
/// Calls a function once per WPF frame until its time is up. Moving a window is a Win32 call, which
/// no property animation can make, and a 16 ms timer runs out of step with the frames and stutters.
/// </summary>
internal sealed class FrameAnimation
{
    // No frames come while the display is off or the session is locked. A window must not stay
    // half open then, so the animation ends by the clock as well.
    private static readonly TimeSpan Overtime = TimeSpan.FromMilliseconds(250);

    private readonly TimeSpan _duration;
    private readonly Action<double> _apply;
    private readonly Action _completed;
    private readonly DispatcherTimer _deadline;
    private int _framesToWait;
    private long _startedAt;
    private bool _isRunning = true;

    private FrameAnimation(TimeSpan duration, int framesToWait, Action<double> apply, Action completed)
    {
        _duration = duration;
        _framesToWait = framesToWait;
        _apply = apply;
        _completed = completed;
        _deadline = new DispatcherTimer(DispatcherPriority.Normal) { Interval = duration + Overtime };
        _deadline.Tick += (_, _) => Finish();
        _deadline.Start();
        CompositionTarget.Rendering += OnFrame;
    }

    /// <param name="framesToWait">Frames to let pass first, so a window just shown is drawn before it moves.</param>
    /// <param name="apply">Receives the time that has passed, from 0 to 1.</param>
    public static FrameAnimation Start(TimeSpan duration, int framesToWait, Action<double> apply, Action completed) =>
        new(duration, framesToWait, apply, completed);

    public void Stop()
    {
        if (!_isRunning) return;
        _isRunning = false;
        _deadline.Stop();
        CompositionTarget.Rendering -= OnFrame;
    }

    private void OnFrame(object? sender, EventArgs e)
    {
        if (_framesToWait > 0)
        {
            _framesToWait--;
            return;
        }

        if (_startedAt == 0) _startedAt = Stopwatch.GetTimestamp();
        var progress = _duration > TimeSpan.Zero ? Stopwatch.GetElapsedTime(_startedAt) / _duration : 1;
        if (progress >= 1)
            Finish();
        else
            _apply(progress);
    }

    private void Finish()
    {
        if (!_isRunning) return;
        Stop();
        _apply(1);
        _completed();
    }
}
