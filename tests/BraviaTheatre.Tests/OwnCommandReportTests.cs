using BraviaTheatre.Core.Auth;
using BraviaTheatre.Core.Engine;
using FakeBraviaClient = BraviaTheatre.Tests.EngineRegressionTests.FakeBraviaClient;

namespace BraviaTheatre.Tests;

/// <summary>
/// The soundbar reports every change back, this app's own included. While someone drags the volume
/// or turns the wheel, the report of one step arrives after the next step was made; taking it for
/// news moved the slider back under the pointer and lost the steps in between.
/// </summary>
public class OwnCommandReportTests
{
    private static readonly TimeSpan TestTimeout = TimeSpan.FromSeconds(5);

    [Fact]
    public async Task ReportOfAnEarlierVolumeDoesNotMoveItBackWhileALaterOneIsQueued()
    {
        await using var bar = await Connection.OpenAsync();
        bar.HoldCommands();

        Assert.True(await bar.Engine.SetVolumeAsync(20));
        await bar.CommandsStarted(1);
        Assert.True(await bar.Engine.SetVolumeAsync(30));

        bar.Report("volume", 20);
        Assert.Equal(30, bar.Engine.CurrentState.Volume);

        bar.ReleaseCommands();
        await bar.CommandsStarted(2);
        bar.Report("volume", 30);
        Assert.Equal(30, bar.Engine.CurrentState.Volume);
    }

    [Fact]
    public async Task LateReportIsRecognizedAfterEveryCommandWasAnswered()
    {
        await using var bar = await Connection.OpenAsync();

        Assert.True(await bar.Engine.SetVolumeAsync(20));
        await bar.CommandsStarted(1);
        Assert.True(await bar.Engine.SetVolumeAsync(30));
        await bar.CommandsStarted(2);

        bar.Report("volume", 20);
        Assert.Equal(30, bar.Engine.CurrentState.Volume);
        bar.Report("volume", 30);
        Assert.Equal(30, bar.Engine.CurrentState.Volume);

        // Each report answers one command, so the same value a second time is someone's remote.
        bar.Report("volume", 20);
        Assert.Equal(20, bar.Engine.CurrentState.Volume);
    }

    [Fact]
    public async Task ChangeMadeElsewhereAppliesAtOnceAndTheOwnOneAfterIt()
    {
        await using var bar = await Connection.OpenAsync();
        bar.HoldCommands();

        Assert.True(await bar.Engine.SetVolumeAsync(20));
        await bar.CommandsStarted(1);

        bar.Report("volume", 55);
        Assert.Equal(55, bar.Engine.CurrentState.Volume);

        // The soundbar carried the command out after the remote's change.
        bar.Report("volume", 20);
        Assert.Equal(20, bar.Engine.CurrentState.Volume);
        bar.ReleaseCommands();
    }

    [Fact]
    public async Task ReportOfAMuteDoesNotUndoTheVolumeChangeThatEndedIt()
    {
        await using var bar = await Connection.OpenAsync();
        bar.HoldCommands();

        Assert.True(await bar.Engine.ToggleMuteAsync());
        await bar.CommandsStarted(1);
        Assert.True(await bar.Engine.SetVolumeAsync(20));
        Assert.False(bar.Engine.CurrentState.Mute);

        bar.Report("mute", true);
        Assert.False(bar.Engine.CurrentState.Mute);

        bar.ReleaseCommands();
        await bar.CommandsStarted(2);
        bar.Report("mute", false);
        bar.Report("mute", true);
        Assert.True(bar.Engine.CurrentState.Mute);
    }

    [Fact]
    public async Task StateReadBeforeTheSoundbarCarriedACommandOutDoesNotUndoIt()
    {
        await using var bar = await Connection.OpenAsync();
        bar.HoldCommands();

        Assert.True(await bar.Engine.SetVolumeAsync(20));
        await bar.CommandsStarted(1);
        bar.ReadState(volume: 10);
        Assert.Equal(20, bar.Engine.CurrentState.Volume);

        // Accepted, but a soundbar that is just turning on, for example, still takes a moment.
        bar.ReleaseCommands();
        await bar.CommandsAnswered(1);
        bar.ReadState(volume: 10);
        Assert.Equal(20, bar.Engine.CurrentState.Volume);

        bar.Clock.Advance(BraviaEngine.SettleWindow);
        bar.ReadState(volume: 10);
        Assert.Equal(10, bar.Engine.CurrentState.Volume);
    }

    [Fact]
    public async Task RefusedCommandGivesTheSoundbarsValueBackAlsoRightAfterAnAcceptedOne()
    {
        await using var bar = await Connection.OpenAsync();
        bar.Client.StateHandler = (_, _) => Task.FromResult(Connection.State(volume: 20));

        Assert.True(await bar.Engine.SetVolumeAsync(20));
        await bar.CommandsAnswered(1);

        bar.Client.CommandResult = false;
        Assert.True(await bar.Engine.SetVolumeAsync(90));
        await bar.UntilAsync(() => bar.Engine.CurrentState.Volume == 20);
        Assert.True(bar.Engine.CurrentState.Connected);
    }

    [Fact]
    public async Task StepsMadeFasterThanTheSoundbarAnswersAddUp()
    {
        await using var bar = await Connection.OpenAsync();
        bar.HoldCommands();

        Assert.True(await bar.Engine.StepVolumeAsync(2));
        await bar.CommandsStarted(1);
        Assert.True(await bar.Engine.StepVolumeAsync(2));
        bar.Report("volume", 12);
        Assert.True(await bar.Engine.StepVolumeAsync(2));
        Assert.Equal(16, bar.Engine.CurrentState.Volume);

        bar.ReleaseCommands();
        await bar.CommandsStarted(2);
        Assert.Equal([("volume", 12), ("volume", 16)], bar.Client.CommandValues.ToArray());

        Assert.True(await bar.Engine.StepVolumeAsync(-200));
        Assert.Equal(0, bar.Engine.CurrentState.Volume);
        Assert.False(await bar.Engine.StepVolumeAsync(-1));
    }

    private sealed class Connection : IAsyncDisposable
    {
        private TaskCompletionSource? _hold;
        private int _started;
        private int _answered;

        public FakeBraviaClient Client { get; } = new();
        public ManualClock Clock { get; } = new();
        public BraviaEngine Engine { get; }

        private Connection()
        {
            Client.StateHandler = (_, _) => Task.FromResult(State(volume: 10));
            Client.CommandHandler = async ct =>
            {
                Interlocked.Increment(ref _started);
                if (Volatile.Read(ref _hold) is { } hold) await hold.Task.WaitAsync(ct);
                Interlocked.Increment(ref _answered);
            };
            Engine = new BraviaEngine(
                new SonyCredentials(),
                "test-host",
                55051,
                (_, _, _) => Client,
                static (_, ct) => Task.Delay(Timeout.InfiniteTimeSpan, ct),
                Clock);
        }

        public static Dictionary<string, object?> State(int volume) => new() { ["power"] = true, ["volume"] = volume };

        public static async Task<Connection> OpenAsync()
        {
            var connection = new Connection();
            connection.Engine.Start();
            await connection.UntilAsync(() => connection.Engine.CurrentState is { Connected: true, Volume: 10 });
            return connection;
        }

        public void HoldCommands() =>
            Volatile.Write(ref _hold, new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously));

        public void ReleaseCommands() => Interlocked.Exchange(ref _hold, null)?.TrySetResult();

        public Task CommandsStarted(int count) => UntilAsync(() => Volatile.Read(ref _started) >= count);

        /// <summary>Waits until the engine has taken note of the answers, which follows them.</summary>
        public async Task CommandsAnswered(int count)
        {
            await UntilAsync(() => Volatile.Read(ref _answered) >= count);
            await UntilAsync(() => Engine.UnansweredCommands == 0);
        }

        public void Report(string path, object value) =>
            Engine.ApplyDeltaForConnection(Engine.ActiveConnectionGeneration, path, value);

        /// <summary>A keepalive's answer, read after everything this app changed so far.</summary>
        public void ReadState(int volume) =>
            Engine.ApplySnapshotForConnection(State(volume), "Test Bar", Engine.ActiveConnectionGeneration, long.MaxValue - 1);

        public async Task UntilAsync(Func<bool> condition)
        {
            using var cancellation = new CancellationTokenSource(TestTimeout);
            while (!condition())
                await Task.Delay(5, cancellation.Token);
        }

        public async ValueTask DisposeAsync()
        {
            ReleaseCommands();
            await Engine.StopAsync();
        }
    }

    private sealed class ManualClock : TimeProvider
    {
        private long _timestamp;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => Interlocked.Read(ref _timestamp);

        public void Advance(TimeSpan by) => Interlocked.Add(ref _timestamp, by.Ticks);
    }
}
