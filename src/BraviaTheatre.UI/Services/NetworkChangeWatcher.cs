using System;
using System.Net.NetworkInformation;
using System.Threading;

namespace BraviaTheatre.UI.Services;

/// <summary>
/// Reports once the network has settled after a change. The connection to the soundbar breaks when
/// the PC sleeps, and the engine's next attempt used to come up to a minute after the network was back.
/// </summary>
internal sealed class NetworkChangeWatcher : IDisposable
{
    // One change raises several events: the adapter comes up, then each address arrives.
    internal static readonly TimeSpan DefaultSettleTime = TimeSpan.FromSeconds(1);

    private readonly TimeSpan _settleTime;
    private readonly Timer _settled;

    public NetworkChangeWatcher(Action networkChanged, TimeSpan? settleTime = null)
    {
        _settleTime = settleTime ?? DefaultSettleTime;
        _settled = new Timer(_ => networkChanged());
        NetworkChange.NetworkAddressChanged += OnNetworkAddressChanged;
    }

    /// <summary>Starts, or starts again, the wait for the network to settle.</summary>
    /// <remarks>Does nothing once disposed: an event can still be on its way when the app closes.</remarks>
    public void NoteChange() => _settled.Change(_settleTime, Timeout.InfiniteTimeSpan);

    private void OnNetworkAddressChanged(object? sender, EventArgs e) => NoteChange();

    public void Dispose()
    {
        NetworkChange.NetworkAddressChanged -= OnNetworkAddressChanged;
        _settled.Dispose();
    }
}
