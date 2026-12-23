using System;

namespace BraviaTheatre.UI.Services;

/// <summary>
/// Turns wheel movement into whole steps. A high-resolution wheel or a touchpad reports one notch
/// in many small pieces, and counting each piece as a step sent the volume far past its target.
/// </summary>
internal sealed class WheelStepCounter
{
    private const int Notch = 120;
    private int _remainder;

    public int Add(int delta)
    {
        // Turning back starts afresh, so the first notch the other way counts at once.
        if (Math.Sign(delta) == -Math.Sign(_remainder)) _remainder = 0;

        _remainder += delta;
        var steps = _remainder / Notch;
        _remainder -= steps * Notch;
        return steps;
    }
}
