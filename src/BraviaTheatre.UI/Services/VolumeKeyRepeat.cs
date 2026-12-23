namespace BraviaTheatre.UI.Services;

/// <summary>
/// How far each message of a held volume shortcut moves the volume: a press by a clear step, the
/// repeats that follow by single ones at an even pace. The keyboard's own repeat rate, up to thirty
/// a second, would run the volume up faster than anyone can stop it.
/// </summary>
internal sealed class VolumeKeyRepeat
{
    internal const int PressStep = 2;
    // Repeats come at most this far apart on common repeat rates; separate presses do not.
    internal const long RepeatGapMilliseconds = 80;
    internal const long StepIntervalMilliseconds = 60;

    private int _direction;
    private long _lastMessage;
    private long _lastStep;

    /// <returns>The steps to move, zero for a repeat that came too soon.</returns>
    public int Next(int direction, long nowMilliseconds)
    {
        var isRepeat = direction == _direction && nowMilliseconds - _lastMessage < RepeatGapMilliseconds;
        _direction = direction;
        _lastMessage = nowMilliseconds;

        if (isRepeat && nowMilliseconds - _lastStep < StepIntervalMilliseconds) return 0;
        _lastStep = nowMilliseconds;
        return isRepeat ? direction : direction * PressStep;
    }
}
