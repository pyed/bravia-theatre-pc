using BraviaTheatre.UI.Services;

namespace BraviaTheatre.Tests;

public class NetworkChangeWatcherTests
{
    [Fact]
    public async Task BurstOfChangesIsReportedOnceItIsOver()
    {
        // One adapter coming up raises an event for itself and one for each address.
        var settleTime = TimeSpan.FromMilliseconds(150);
        var reports = 0;
        var reported = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var watcher = new NetworkChangeWatcher(() =>
        {
            Interlocked.Increment(ref reports);
            reported.TrySetResult();
        }, settleTime);

        watcher.NoteChange();
        watcher.NoteChange();
        watcher.NoteChange();
        await reported.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        await Task.Delay(settleTime * 2, TestContext.Current.CancellationToken);
        Assert.Equal(1, Volatile.Read(ref reports));
    }

    [Fact]
    public void ChangeDuringShutdownIsIgnored()
    {
        var watcher = new NetworkChangeWatcher(static () => { });
        watcher.Dispose();

        watcher.NoteChange();
    }
}
