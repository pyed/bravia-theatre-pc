using System.Collections.Concurrent;
using System.Net.Http;
using System.Net.Sockets;
using BraviaTheatre.Core.Auth;
using BraviaTheatre.Core.Discovery;
using BraviaTheatre.Core.Engine;
using BraviaTheatre.Core.Models;
using Grpc.Core;
using FakeBraviaClient = BraviaTheatre.Tests.EngineRegressionTests.FakeBraviaClient;

namespace BraviaTheatre.Tests;

/// <summary>
/// A PC that wakes has no network for a few seconds. The soundbar then stayed disconnected for up to
/// a minute and a half: the first attempt failed without a network, which started the backoff meant
/// for trouble at Sony, and every later attempt used keys that had expired overnight.
/// </summary>
public class ConnectionRecoveryTests
{
    private static readonly TimeSpan TestTimeout = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan KeepaliveDelay = TimeSpan.FromSeconds(25);

    [Fact]
    public async Task NothingIsPublishedAndNoCommandTakenBeforeTheFirstSnapshot()
    {
        // "Connected, standby, volume 0" used to flash in the flyout and the tray on every connect.
        var snapshot = new TaskCompletionSource<Dictionary<string, object?>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var queried = NewSignal();
        var client = new FakeBraviaClient
        {
            StateHandler = (_, ct) =>
            {
                queried.TrySetResult();
                return snapshot.Task.WaitAsync(ct);
            }
        };
        var published = new ConcurrentQueue<SoundbarState>();
        var engine = CreateEngine(() => client, WaitForever);
        engine.StateChanged += published.Enqueue;

        try
        {
            engine.Start();
            await queried.Task.WaitAsync(TestTimeout, TestContext.Current.CancellationToken);

            Assert.False(engine.CurrentState.Connected);
            Assert.False(await engine.TogglePowerAsync());
            engine.ApplyDeltaForConnection(engine.ActiveConnectionGeneration, "volume", 31);
            Assert.Empty(published);

            snapshot.SetResult(new() { ["power"] = true, ["volume"] = 30 });
            await UntilAsync(() => engine.CurrentState.Connected);

            // The notification came while the snapshot was being read, so it is the newer one.
            var first = published.First();
            Assert.True(first is { Connected: true, Power: true, Volume: 31 }, first.ToString());
            Assert.Empty(client.Commands);
        }
        finally
        {
            await engine.StopAsync();
        }
    }

    [Theory]
    [InlineData(ConnectionCheckReason.NetworkChanged)]
    [InlineData(ConnectionCheckReason.UserIsWaiting)]
    public async Task CheckEndsTheWaitForTheNextAttempt(ConnectionCheckReason reason)
    {
        var searches = 0;
        var waits = new ConcurrentQueue<TimeSpan>();
        var engine = new BraviaEngine(
            new SonyCredentials(),
            null,
            55051,
            (_, _, _) => throw new InvalidOperationException("Nothing was discovered."),
            (delay, ct) =>
            {
                waits.Enqueue(delay);
                return Task.Delay(Timeout.InfiniteTimeSpan, ct);
            },
            discoverAsync: (_, _) =>
            {
                Interlocked.Increment(ref searches);
                return Task.FromResult<DiscoveredDevice?>(null);
            });

        try
        {
            engine.Start();
            await UntilAsync(() => waits.Count == 1);
            Assert.Equal(1, Volatile.Read(ref searches));

            engine.CheckConnection(reason);
            await UntilAsync(() => waits.Count == 2);
            Assert.Equal(2, Volatile.Read(ref searches));
            Assert.All(waits, delay => Assert.Equal(TimeSpan.FromSeconds(5), delay));
        }
        finally
        {
            await engine.StopAsync();
        }
    }

    [Fact]
    public async Task CheckAskedForDuringAnAttemptIsNotLost()
    {
        var searching = NewSignal();
        var found = new TaskCompletionSource<DiscoveredDevice?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var searches = 0;
        var engine = new BraviaEngine(
            new SonyCredentials(),
            null,
            55051,
            (_, _, _) => throw new InvalidOperationException("Nothing was discovered."),
            WaitForever,
            discoverAsync: (_, ct) =>
            {
                Interlocked.Increment(ref searches);
                searching.TrySetResult();
                return found.Task.WaitAsync(ct);
            });

        try
        {
            engine.Start();
            await searching.Task.WaitAsync(TestTimeout, TestContext.Current.CancellationToken);
            engine.CheckConnection(ConnectionCheckReason.NetworkChanged);
            found.SetResult(null);

            await UntilAsync(() => Volatile.Read(ref searches) == 2);
        }
        finally
        {
            await engine.StopAsync();
        }
    }

    [Fact]
    public async Task OpenConnectionIsCheckedAfterANetworkChangeButNotForTheUser()
    {
        var queries = 0;
        var client = new FakeBraviaClient
        {
            StateHandler = (_, _) =>
            {
                Interlocked.Increment(ref queries);
                return Task.FromResult(new Dictionary<string, object?> { ["power"] = true, ["volume"] = 10 });
            }
        };
        var keepalives = 0;
        var engine = CreateEngine(() => client, (delay, ct) =>
        {
            if (delay == KeepaliveDelay) Interlocked.Increment(ref keepalives);
            return Task.Delay(Timeout.InfiniteTimeSpan, ct);
        });

        try
        {
            engine.Start();
            await UntilAsync(() => engine.CurrentState.Connected && Volatile.Read(ref keepalives) == 1);
            Assert.Equal(1, Volatile.Read(ref queries));

            // Reading eleven values would only hold up the command the user is about to give.
            engine.CheckConnection(ConnectionCheckReason.UserIsWaiting);
            await Task.Delay(50, TestContext.Current.CancellationToken);
            Assert.Equal(1, Volatile.Read(ref queries));

            engine.CheckConnection(ConnectionCheckReason.NetworkChanged);
            await UntilAsync(() => Volatile.Read(ref keepalives) == 2);
            Assert.Equal(2, Volatile.Read(ref queries));
        }
        finally
        {
            await engine.StopAsync();
        }
    }

    [Theory]
    [InlineData(HttpRequestError.NameResolutionError, true)]
    [InlineData(HttpRequestError.ConnectionError, true)]
    [InlineData(HttpRequestError.ResponseEnded, false)]
    public async Task RenewalThatFailedForLackOfANetworkRunsAgainOnceItChanges(HttpRequestError error, bool renewsAtOnce)
    {
        var clock = new ManualClock();
        var expired = Credentials("expired", clock.GetUtcNow().AddDays(-1));
        var renewed = Credentials("renewed", clock.GetUtcNow().AddDays(1));
        var renewals = 0;
        var lifecycle = new SonyCredentialLifecycle(
            expired,
            (_, _, _) => Interlocked.Increment(ref renewals) == 1
                ? throw new SonyOAuthException(SonyOAuthFailureKind.Transient, "Sony token refresh was interrupted.", new HttpRequestException(error))
                : Task.FromResult(renewed),
            static (_, _) => Task.CompletedTask);
        var attempts = 0;
        var waits = 0;
        var engine = new BraviaEngine(
            lifecycle,
            "192.0.2.10",
            55051,
            (_, _, credentials) =>
            {
                Interlocked.Increment(ref attempts);
                return new FakeBraviaClient { InitFailure = ReferenceEquals(credentials, renewed) ? null : NetworkUnreachable() };
            },
            (_, ct) =>
            {
                Interlocked.Increment(ref waits);
                return Task.Delay(Timeout.InfiniteTimeSpan, ct);
            },
            clock);

        try
        {
            engine.Start();
            await UntilAsync(() => Volatile.Read(ref waits) == 1);
            Assert.Equal(1, Volatile.Read(ref renewals));

            // Someone opening the flyout gets another attempt, but not another request to Sony.
            engine.CheckConnection(ConnectionCheckReason.UserIsWaiting);
            await UntilAsync(() => Volatile.Read(ref waits) == 2);
            Assert.Equal(2, Volatile.Read(ref attempts));
            Assert.Equal(1, Volatile.Read(ref renewals));

            engine.CheckConnection(ConnectionCheckReason.NetworkChanged);
            if (renewsAtOnce)
            {
                await UntilAsync(() => engine.CurrentState.Connected);
                Assert.Equal(2, Volatile.Read(ref renewals));
            }
            else
            {
                await UntilAsync(() => Volatile.Read(ref waits) == 3);
                Assert.Equal(1, Volatile.Read(ref renewals));
            }
        }
        finally
        {
            await engine.StopAsync();
        }
    }

    [Fact]
    public async Task RenewalWithoutANetworkWaitsSecondsNotMinutes()
    {
        var clock = new ManualClock();
        var lifecycle = new SonyCredentialLifecycle(
            Credentials("expired", clock.GetUtcNow().AddDays(-1)),
            static (_, _, _) => throw new SonyOAuthException(
                SonyOAuthFailureKind.Transient,
                "Sony token refresh was interrupted.",
                new HttpRequestException(HttpRequestError.NameResolutionError)),
            static (_, _) => Task.CompletedTask);
        var renewalsAt = new ConcurrentQueue<double>();
        lifecycle.DiagnosticLog = message =>
        {
            if (message.Contains("RenewalStarting", StringComparison.Ordinal)) renewalsAt.Enqueue(clock.Elapsed.TotalSeconds);
        };
        var done = NewSignal();
        var engine = new BraviaEngine(
            lifecycle,
            "192.0.2.10",
            55051,
            static (_, _, _) => new FakeBraviaClient { InitFailure = NetworkUnreachable() },
            (_, ct) =>
            {
                // Each wait lasts a second, so the backoff alone decides when a renewal runs.
                clock.Advance(TimeSpan.FromSeconds(1));
                if (clock.Elapsed < TimeSpan.FromMinutes(4)) return Task.CompletedTask;
                done.TrySetResult();
                return Task.Delay(Timeout.InfiniteTimeSpan, ct);
            },
            clock);

        try
        {
            engine.Start();
            await done.Task.WaitAsync(TestTimeout, TestContext.Current.CancellationToken);

            Assert.Equal([0, 10, 30, 70, 130, 190], renewalsAt.ToArray());
        }
        finally
        {
            await engine.StopAsync();
        }
    }

    [Fact]
    public async Task SoundbarsAddressIsKeptWhileThePcHasNoNetwork()
    {
        var clients = new ConcurrentQueue<FakeBraviaClient>(
        [
            new() { StateHandler = AnswersOnce() },
            new() { InitFailure = NetworkUnreachable() },
            new()
        ]);
        var searches = 0;
        var connections = 0;
        var keepalives = 0;
        var engine = new BraviaEngine(
            new SonyCredentials(),
            null,
            55051,
            (_, _, _) =>
            {
                Interlocked.Increment(ref connections);
                return clients.TryDequeue(out var client) ? client : throw new InvalidOperationException("Unexpected attempt.");
            },
            (delay, ct) => delay != KeepaliveDelay || Interlocked.Increment(ref keepalives) == 1
                ? Task.CompletedTask
                : Task.Delay(Timeout.InfiniteTimeSpan, ct),
            discoverAsync: (_, _) =>
            {
                Interlocked.Increment(ref searches);
                return Task.FromResult<DiscoveredDevice?>(new("192.0.2.10", 55051, "Test Bar"));
            });

        try
        {
            engine.Start();
            await UntilAsync(() => Volatile.Read(ref connections) == 3 && engine.CurrentState.Connected);

            Assert.Equal(1, Volatile.Read(ref searches));
        }
        finally
        {
            await engine.StopAsync();
        }
    }

    [Theory]
    [InlineData(60, 1)]
    [InlineData(2, 5)]
    public async Task ConnectionThatHeldIsTriedAgainAlmostAtOnce(int connectedSeconds, int firstWaitSeconds)
    {
        var clock = new ManualClock();
        var first = new FakeBraviaClient();
        var clients = 0;
        var waits = new ConcurrentQueue<TimeSpan>();
        var engine = CreateEngine(
            () => Interlocked.Increment(ref clients) == 1 ? first : new FakeBraviaClient { InitFailure = NetworkUnreachable() },
            (delay, ct) =>
            {
                if (delay != KeepaliveDelay) waits.Enqueue(delay);
                return delay != KeepaliveDelay && waits.Count < 3
                    ? Task.CompletedTask
                    : Task.Delay(Timeout.InfiniteTimeSpan, ct);
            },
            clock);

        try
        {
            engine.Start();
            await UntilAsync(() => engine.CurrentState.Connected);
            clock.Advance(TimeSpan.FromSeconds(connectedSeconds));
            first.EndNotifications.TrySetResult(true);
            await UntilAsync(() => waits.Count == 3);

            var next = firstWaitSeconds == 1 ? 5 : 10;
            Assert.Equal(
                [TimeSpan.FromSeconds(firstWaitSeconds), TimeSpan.FromSeconds(next), TimeSpan.FromSeconds(next * 2)],
                waits.ToArray());
        }
        finally
        {
            await engine.StopAsync();
        }
    }

    private static Func<IEnumerable<string>, CancellationToken, Task<Dictionary<string, object?>>> AnswersOnce()
    {
        var calls = 0;
        return (_, _) => Task.FromResult(Interlocked.Increment(ref calls) == 1
            ? new Dictionary<string, object?> { ["power"] = true, ["volume"] = 10 }
            : throw new RpcException(new Status(StatusCode.Unavailable, "Connection reset.")));
    }

    private static RpcException NetworkUnreachable() => new(new Status(
        StatusCode.Unavailable,
        "Error connecting to subchannel.",
        new SocketException((int)SocketError.NetworkUnreachable)));

    private static SonyCredentials Credentials(string suffix, DateTimeOffset expiresAt) => new()
    {
        KeyId = $"key-{suffix}",
        HmacKey = $"hmac-{suffix}",
        SessionKey = $"session-{suffix}",
        DeviceId = $"device-{suffix}",
        RefreshToken = $"refresh-{suffix}",
        SessionKeysExpiresAtUtc = expiresAt
    };

    private static BraviaEngine CreateEngine(
        Func<IBraviaClient> nextClient,
        Func<TimeSpan, CancellationToken, Task> delay,
        TimeProvider? clock = null) =>
        new(new SonyCredentials(), "192.0.2.10", 55051, (_, _, _) => nextClient(), delay, clock);

    private static Task WaitForever(TimeSpan delay, CancellationToken ct) => Task.Delay(Timeout.InfiniteTimeSpan, ct);

    private static TaskCompletionSource NewSignal() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    private static async Task UntilAsync(Func<bool> condition)
    {
        using var cancellation = new CancellationTokenSource(TestTimeout);
        while (!condition())
            await Task.Delay(5, cancellation.Token);
    }

    private sealed class ManualClock : TimeProvider
    {
        private static readonly DateTimeOffset Start = new(2026, 12, 19, 16, 27, 30, TimeSpan.Zero);
        private long _elapsed;

        public TimeSpan Elapsed => TimeSpan.FromTicks(Interlocked.Read(ref _elapsed));

        public override DateTimeOffset GetUtcNow() => Start + Elapsed;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => Interlocked.Read(ref _elapsed);

        public void Advance(TimeSpan by) => Interlocked.Add(ref _elapsed, by.Ticks);
    }
}
