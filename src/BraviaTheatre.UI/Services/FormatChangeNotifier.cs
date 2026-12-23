using BraviaTheatre.Core.Models;

namespace BraviaTheatre.UI.Services;

/// <summary>
/// Decides when a new sound format is worth announcing: when playback starts in a format, or
/// changes to another one, and not when the same one pauses and goes on.
/// </summary>
internal sealed class FormatChangeNotifier
{
    private string? _current;
    private bool _wasLive;

    public bool Update(SoundbarState state)
    {
        var isLive = state.Connected && state.Power;
        // What was playing when the app connected is not news, and after an outage neither.
        var isFirstReport = isLive && !_wasLive;
        _wasLive = isLive;
        if (!isLive || !CodecTaxonomy.IsPlaying(state.Codec)) return false;

        var format = CodecTaxonomy.FormatHumanReadable(state.Codec, state.Channel);
        if (format == _current) return false;

        _current = format;
        return !isFirstReport;
    }
}
