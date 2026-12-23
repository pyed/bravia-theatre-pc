using BraviaTheatre.Core.Models;
using BraviaTheatre.UI.Services;

namespace BraviaTheatre.Tests;

public class FormatChangeNotifierTests
{
    private static readonly SoundbarState Atmos =
        new() { Connected = true, Power = true, Codec = "dolby_atmos_truehd", Channel = "7.1" };

    [Fact]
    public void NewFormatIsAnnouncedOnce()
    {
        var notifier = new FormatChangeNotifier();
        Assert.False(notifier.Update(Atmos with { Codec = null }));

        Assert.True(notifier.Update(Atmos));
        Assert.False(notifier.Update(Atmos with { Volume = 40 }));
        Assert.True(notifier.Update(Atmos with { Codec = "lpcm", Channel = "2.0" }));
    }

    [Fact]
    public void PauseIsNotAChange()
    {
        var notifier = new FormatChangeNotifier();
        notifier.Update(Atmos with { Codec = null });
        Assert.True(notifier.Update(Atmos));

        Assert.False(notifier.Update(Atmos with { Codec = null }));
        Assert.False(notifier.Update(Atmos));
    }

    [Fact]
    public void WhatWasPlayingWhenTheAppConnectedIsNotNews()
    {
        var notifier = new FormatChangeNotifier();
        notifier.Update(SoundbarState.Disconnected);
        Assert.False(notifier.Update(Atmos));

        notifier.Update(SoundbarState.Disconnected);
        Assert.False(notifier.Update(Atmos with { Codec = "lpcm" }));
    }
}
