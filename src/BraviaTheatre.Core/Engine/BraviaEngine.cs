using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using BraviaTheatre.Core.Auth;
using BraviaTheatre.Core.Discovery;
using BraviaTheatre.Core.Models;
using BraviaTheatre.Core.Wire;
using Grpc.Core;

namespace BraviaTheatre.Core.Engine;

public sealed class BraviaEngine : IDisposable, IAsyncDisposable
{
    /// <param name="Changes">What the command changed on screen before it was sent.</param>
    private readonly record struct QueuedCommand(long Generation, string Path, object Value, FieldChange[] Changes);

    private readonly record struct FieldChange(string Field, object Value);

    private enum CommandResult
    {
        Accepted,
        Refused,

        /// <summary>A newer value replaced it before it was sent.</summary>
        Superseded
    }

    /// <summary>What this app is changing in one state field; guarded by <c>_stateLock</c>.</summary>
    private sealed class OwnWrites
    {
        /// <summary>Commands queued or on their way that the soundbar has not answered yet.</summary>
        public int Unanswered;

        /// <summary>The value the field gets once all of them are carried out.</summary>
        public object? Newest;

        /// <summary>When the soundbar last accepted a command for the field.</summary>
        public long? AcceptedAt;

        /// <summary>Values sent and not reported back yet, oldest first.</summary>
        public readonly List<(object Value, long SentAt)> Sent = [];
    }

    // How long the soundbar may take to carry out a command it accepted and to report the change.
    internal static readonly TimeSpan SettleWindow = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan CredentialRenewalWindow = TimeSpan.FromMinutes(5);

    // A renewal that fails for a reason other than the account (Sony's cloud is down, or returns
    // something unusable) used to be retried on every reconnect attempt, every 11 to 66 s for as
    // long as the failure lasted. Renewals get their own, longer backoff instead.
    internal static readonly TimeSpan FirstRenewalRetryDelay = TimeSpan.FromMinutes(1);
    internal static readonly TimeSpan LongestRenewalRetryDelay = TimeSpan.FromMinutes(15);

    // A renewal that never reached Sony costs its cloud nothing, and what is missing is usually this
    // PC's network in the first seconds after it wakes. Its retries start here and grow to the above.
    internal static readonly TimeSpan FirstOfflineRenewalRetryDelay = TimeSpan.FromSeconds(10);
    internal const string DefaultDeviceName = "BRAVIA Theatre";
    private static readonly TimeSpan SettledConnection = TimeSpan.FromSeconds(30);
    private const int QuickReconnectDelaySeconds = 1;
    private const int FirstReconnectDelaySeconds = 5;
    private const int LongestReconnectDelaySeconds = 60;

    // The soundbar ends a local session about an hour after the handshake and then rejects every
    // state query, which used to drop the connection on the hour. Renewing well before that, on
    // the open connection, keeps it.
    internal static readonly TimeSpan DeviceSessionRenewalInterval = TimeSpan.FromMinutes(50);

    private static readonly string[] MonitoredPaths =
    {
        "power",
        "volume",
        "mute",
        "sound_setting.night_mode",
        "sound_setting.sound_field",
        "sound_setting.voice_mode",
        "sound_setting.volume.bass",
        "sound_setting.volume.rear",
        "playback_control.function",
        "playback_control.audio_format",
        "playback_control.audio_channel"
    };

    // Codec and channel are read from either path; a codec of "no audio" clears the channel too.
    private static readonly string[] CodecPaths =
        ["audio_output.stream_info.audio_format", "playback_control.audio_format"];
    private static readonly string[] ChannelPaths =
        ["audio_output.stream_info.channel_info", "playback_control.audio_channel"];

    /// <summary>A state field, the paths that report it, and how a reported value is applied.</summary>
    /// <param name="Apply">Returns null when the value cannot be used, leaving the field as it was.</param>
    private sealed record StateField(
        string Name,
        string[] Paths,
        Func<SoundbarState, object> Read,
        Func<SoundbarState, object, SoundbarState?> Apply);

    // Snapshots and live notifications both read fields through this table, so a path or a
    // parsing rule cannot differ between the two (they had: only notifications knew
    // playback_control.power).
    private static readonly StateField[] StateFields =
    [
        new(nameof(SoundbarState.Power), ["power", "playback_control.power"],
            state => state.Power,
            (state, value) => state with { Power = ParseBoolean(value) }),
        new(nameof(SoundbarState.Volume), ["volume"],
            state => state.Volume,
            (state, value) => int.TryParse(value.ToString(), out var volume) ? state with { Volume = volume } : null),
        new(nameof(SoundbarState.Mute), ["mute"],
            state => state.Mute,
            (state, value) => state with { Mute = ParseBoolean(value) }),
        new(nameof(SoundbarState.NightMode), ["sound_setting.night_mode"],
            state => state.NightMode,
            (state, value) => state with { NightMode = ParseBoolean(value) }),
        new(nameof(SoundbarState.SoundField), ["sound_setting.sound_field"],
            state => state.SoundField,
            (state, value) => state with { SoundField = ParseBoolean(value) }),
        new(nameof(SoundbarState.VoiceMode), ["sound_setting.voice_mode"],
            state => state.VoiceMode,
            (state, value) => state with { VoiceMode = ParseBoolean(value) }),
        new(nameof(SoundbarState.Bass), ["sound_setting.volume.bass"],
            state => state.Bass,
            (state, value) => NormalizeBass(value) is { } bass ? state with { Bass = bass } : null),
        new(nameof(SoundbarState.RearLevel), ["sound_setting.volume.rear"],
            state => state.RearLevel,
            (state, value) => int.TryParse(value.ToString(), out var rear) ? state with { RearLevel = rear } : null),
        new(nameof(SoundbarState.Function), ["playback_control.function"],
            state => state.Function,
            (state, value) => NormalizeFunction(value) is { } function ? state with { Function = function } : null)
    ];

    private static readonly Dictionary<string, StateField> StateFieldsByPath = StateFields
        .SelectMany(field => field.Paths.Select(fieldPath => (fieldPath, field)))
        .ToDictionary(entry => entry.fieldPath, entry => entry.field, StringComparer.Ordinal);

    internal static IEnumerable<string> MappedPaths =>
        StateFieldsByPath.Keys.Concat(CodecPaths).Concat(ChannelPaths);

    internal static IReadOnlyList<string> QueriedPaths => MonitoredPaths;

    private readonly string? _configuredHost;
    private readonly int _configuredPort;
    private readonly SonyCredentials _credentials;
    private readonly SonyCredentialLifecycle? _credentialLifecycle;
    private readonly CancellationTokenSource _cts = new();
    private readonly Func<string, int, SonyCredentials, IBraviaClient> _clientFactory;
    private readonly Func<TimeSpan, CancellationToken, Task> _delayAsync;
    private readonly TimeProvider _timeProvider;
    private readonly Func<TimeSpan, CancellationToken, Task<DiscoveredDevice?>> _discoverAsync;
    private DiscoveredDevice? _lastDiscovered;

    private readonly object _lifecycleLock = new();
    private Task? _workerTask;
    private int _disposeRequested;
    private int _resourcesDisposed;
    private int _activeCommandDrainReaders;
    private int _maxConcurrentCommandDrainReaders;
    private long _nextConnectionGeneration;
    private SonyCredentials? _authenticationRequiredCredentials;
    private SonyCredentials? _deviceAssociationRequiredCredentials;
    private SonyCredentials? _refreshSuppressedCredentials;
    private SonyCredentials? _proactiveRenewalSuppressedCredentials;
    private SonyCredentials? _renewalBackoffCredentials;
    private long? _renewalBackoffStarted;
    private TimeSpan _renewalRetryDelay = FirstRenewalRetryDelay;
    private bool _renewalFailedOffline;
    private long _renewalBackoffNetworkChanges;

    // Completed and replaced by CheckConnection, which ends whatever wait is running.
    private TaskCompletionSource _wake = NewWake();
    private long _networkChanges;

    private readonly Channel<QueuedCommand> _cmdChannel = Channel.CreateUnbounded<QueuedCommand>(
        new UnboundedChannelOptions
        {
            SingleReader = true,
            SingleWriter = false
        });

    private readonly object _stateLock = new();
    private SoundbarState _currentState = SoundbarState.Disconnected;
    private long _activeConnectionGeneration;
    private long _stateRevision;
    private readonly Dictionary<string, long> _fieldRevisions = new();
    private readonly Dictionary<string, OwnWrites> _ownWrites = new(StringComparer.Ordinal);

    // Subscribers are invoked outside _stateLock, so two threads that mutate different
    // fields can otherwise deliver an older snapshot after a newer one. Every published
    // snapshot carries the sequence it was stamped with under _stateLock, and delivery
    // is serialized so a superseded snapshot is dropped instead of arriving late.
    private readonly object _publishLock = new();
    private long _publishSequence;
    private long _publishedSequence;

    public event Action<SoundbarState>? StateChanged;
    public Action<string, DiagnosticLevel>? LogAction { get; set; }

    /// <summary>
    /// Where and how often discovery may sweep the subnet. Pass the app's one instance, so what it
    /// learned (the soundbar's network, how far the last sweep got) outlives this engine.
    /// </summary>
    public SubnetProbePlan SubnetProbes { get; init; } = new();

    public SoundbarState CurrentState
    {
        get { lock (_stateLock) return _currentState; }
    }

    public BraviaEngine(SonyCredentials credentials, string? host = null, int port = 55051)
        : this(
            credentials,
            host,
            port,
            static (clientHost, clientPort, clientCredentials) => new BraviaClient(clientHost, clientPort, clientCredentials),
            static (delay, ct) => Task.Delay(delay, ct))
    {
    }

    public BraviaEngine(SonyCredentialLifecycle credentialLifecycle, string? host = null, int port = 55051)
        : this(
            credentialLifecycle,
            host,
            port,
            static (clientHost, clientPort, clientCredentials) => new BraviaClient(clientHost, clientPort, clientCredentials),
            static (delay, ct) => Task.Delay(delay, ct))
    {
    }

    internal BraviaEngine(
        SonyCredentials credentials,
        string? host,
        int port,
        Func<string, int, SonyCredentials, IBraviaClient> clientFactory,
        Func<TimeSpan, CancellationToken, Task> delayAsync,
        TimeProvider? timeProvider = null,
        Func<TimeSpan, CancellationToken, Task<DiscoveredDevice?>>? discoverAsync = null)
    {
        _credentials = credentials;
        _configuredHost = host;
        _configuredPort = port;
        _clientFactory = clientFactory;
        _delayAsync = delayAsync;
        _timeProvider = timeProvider ?? TimeProvider.System;
        _discoverAsync = discoverAsync ?? ((timeout, ct) => MdnsDiscovery.DiscoverAsync(timeout, SubnetProbes, ct));
    }

    internal BraviaEngine(
        SonyCredentialLifecycle credentialLifecycle,
        string? host,
        int port,
        Func<string, int, SonyCredentials, IBraviaClient> clientFactory,
        Func<TimeSpan, CancellationToken, Task> delayAsync,
        TimeProvider? timeProvider = null,
        Func<TimeSpan, CancellationToken, Task<DiscoveredDevice?>>? discoverAsync = null)
    {
        ArgumentNullException.ThrowIfNull(credentialLifecycle);
        _credentialLifecycle = credentialLifecycle;
        _credentials = new SonyCredentials();
        _configuredHost = host;
        _configuredPort = port;
        _clientFactory = clientFactory;
        _delayAsync = delayAsync;
        _timeProvider = timeProvider ?? TimeProvider.System;
        _discoverAsync = discoverAsync ?? ((timeout, ct) => MdnsDiscovery.DiscoverAsync(timeout, SubnetProbes, ct));
    }

    private void Log(string msg, DiagnosticLevel level)
    {
        try
        {
            LogAction?.Invoke($"[Engine] {msg}", level);
        }
        catch
        {
            // Logging must never affect engine lifecycle or cleanup.
        }
    }

    private SonyCredentials CurrentCredentials =>
        _credentialLifecycle?.CurrentCredentials ?? _credentials;

    private bool IsNearingExpiry(SonyCredentials credentials) =>
        credentials.SessionKeysExpiresAtUtc is { } expiresAt
        && expiresAt <= _timeProvider.GetUtcNow() + CredentialRenewalWindow;

    /// <summary>False while the backoff after a failed renewal runs.</summary>
    private bool IsRenewalDue()
    {
        if (_renewalBackoffStarted is not { } started) return true;

        // Credentials that replaced the failed ones (a new sign-in, not Sony's rotated-token
        // checkpoint) start without the old failures.
        var current = CurrentCredentials;
        if (!ReferenceEquals(current, _renewalBackoffCredentials)
            && !(_credentialLifecycle?.IsLocalKeyRefreshPending(current) ?? false))
        {
            ResetRenewalBackoff();
            return true;
        }

        // The backoff spares Sony's cloud while it is in trouble. A renewal that failed for lack of a
        // network says nothing about Sony: waiting it out left the soundbar disconnected for a
        // minute and a half after a wake, with the network back within seconds.
        if (_renewalFailedOffline && Volatile.Read(ref _networkChanges) != _renewalBackoffNetworkChanges)
        {
            Log("[Credential renewal] The last renewal failed without a network, which has changed since; trying again.", DiagnosticLevel.Critical);
            ResetRenewalBackoff();
            return true;
        }

        return _timeProvider.GetElapsedTime(started) >= _renewalRetryDelay;
    }

    private void StartRenewalBackoff(SonyCredentials failed, bool reachedSony)
    {
        var (first, longest) = reachedSony
            ? (FirstRenewalRetryDelay, LongestRenewalRetryDelay)
            : (FirstOfflineRenewalRetryDelay, FirstRenewalRetryDelay);
        var repeated = _renewalBackoffStarted.HasValue && _renewalFailedOffline == !reachedSony;
        _renewalRetryDelay = !repeated ? first
            : _renewalRetryDelay * 2 > longest ? longest
            : _renewalRetryDelay * 2;
        _renewalBackoffCredentials = failed;
        _renewalBackoffStarted = _timeProvider.GetTimestamp();
        _renewalFailedOffline = !reachedSony;
        Log(reachedSony
            ? $"[Credential renewal] The next renewal waits {_renewalRetryDelay.TotalMinutes:0} minute(s)."
            : $"[Credential renewal] Sony could not be reached; the next renewal waits {_renewalRetryDelay.TotalSeconds:0} seconds or for a network change.",
            DiagnosticLevel.Critical);
    }

    private void ResetRenewalBackoff()
    {
        _renewalBackoffCredentials = null;
        _renewalBackoffStarted = null;
        _renewalRetryDelay = FirstRenewalRetryDelay;
        _renewalFailedOffline = false;
    }

    /// <summary>
    /// Renews the credentials, noting the network they were renewed on: a change while the renewal
    /// runs must count as one that came after it.
    /// </summary>
    private Task<CredentialRenewalResult> RenewAsync(
        SonyCredentialLifecycle lifecycle,
        SonyCredentials credentials,
        CancellationToken ct)
    {
        _renewalBackoffNetworkChanges = Volatile.Read(ref _networkChanges);
        return lifecycle.RefreshAsync(credentials, ct);
    }

    private static TaskCompletionSource NewWake() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>
    /// Looks at the connection now instead of at the next retry or keepalive: a disconnected engine
    /// tries to connect at once, and after a network change a connected one makes sure it still is.
    /// </summary>
    public void CheckConnection(ConnectionCheckReason reason)
    {
        if (Volatile.Read(ref _disposeRequested) != 0) return;
        if (reason == ConnectionCheckReason.NetworkChanged)
            Interlocked.Increment(ref _networkChanges);
        else if (CurrentState.Connected)
            return;

        Interlocked.Exchange(ref _wake, NewWake()).TrySetResult();
    }

    /// <summary>
    /// Waits for <paramref name="delay"/>, or until <paramref name="wake"/> completes. Take the wake
    /// task before the work that precedes the wait, so a check asked for meanwhile is not lost.
    /// </summary>
    /// <returns>True when <see cref="CheckConnection"/> cut the wait short.</returns>
    private async Task<bool> DelayOrWakeAsync(TimeSpan delay, Task wake, CancellationToken ct)
    {
        using var delayCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var delayTask = _delayAsync(delay, delayCts.Token);
        if (await Task.WhenAny(delayTask, wake) == delayTask)
        {
            await delayTask;
            return false;
        }

        delayCts.Cancel();
        try
        {
            await delayTask;
        }
        catch (OperationCanceledException)
        {
        }

        ct.ThrowIfCancellationRequested();
        return true;
    }

    /// <summary>True when the attempt failed because this PC has no network at all.</summary>
    private static bool IsNetworkMissing(Exception? error)
    {
        if (error is RpcException rpc) error = rpc.Status.DebugException ?? rpc.InnerException;
        for (; error != null; error = error.InnerException)
        {
            if (error is SocketException { SocketErrorCode: SocketError.NetworkUnreachable or SocketError.NetworkDown })
                return true;
        }

        return false;
    }

    internal static string DescribeFailure(Exception error)
    {
        if (error is not RpcException rpcError)
            return error.GetType().Name;

        // A transport failure arrives as StatusCode=Unknown or Unavailable whatever happened.
        // The types underneath (never their messages, which carry addresses) tell a reset
        // connection from a stream the device ended or a request that timed out.
        var causes = new List<string>();
        for (var cause = rpcError.Status.DebugException; cause != null && causes.Count < 4; cause = cause.InnerException)
        {
            causes.Add(cause switch
            {
                SocketException socket => $"{cause.GetType().Name}({socket.SocketErrorCode})",
                System.Net.Http.HttpRequestException request => $"{cause.GetType().Name}({request.HttpRequestError})",
                System.Net.Http.HttpProtocolException protocol => $"{cause.GetType().Name}({protocol.ErrorCode})",
                _ => cause.GetType().Name
            });
        }

        return causes.Count == 0
            ? $"{nameof(RpcException)} (StatusCode={rpcError.StatusCode})"
            : $"{nameof(RpcException)} (StatusCode={rpcError.StatusCode}, Cause={string.Join(" <- ", causes)})";
    }

    private bool TryUseRenewalResult(
        CredentialRenewalResult renewal,
        ref SonyCredentials credentials,
        ref bool authRequired,
        bool authenticatedHandshakeRejected)
    {
        if (renewal.Status == CredentialRenewalStatus.Succeeded
            && renewal.Credentials != null)
        {
            credentials = renewal.Credentials;
            authRequired = false;
            ResetRenewalBackoff();
            _authenticationRequiredCredentials = null;
            _deviceAssociationRequiredCredentials = null;
            _refreshSuppressedCredentials = null;
            _proactiveRenewalSuppressedCredentials = IsNearingExpiry(credentials)
                ? credentials
                : null;
            Log(credentials.SessionKeysExpiresAtUtc is { } expiresAt
                ? $"Local session credentials renewed; expire at {expiresAt:O}."
                : "Local session credentials renewed; Sony did not provide an expiry.", DiagnosticLevel.Info);
            return true;
        }

        switch (renewal.Status)
        {
            case CredentialRenewalStatus.Unavailable:
                if (authenticatedHandshakeRejected)
                {
                    _authenticationRequiredCredentials = credentials;
                    authRequired = true;
                    Log("Silent credential renewal unavailable; interactive authentication required.", DiagnosticLevel.Critical);
                    return false;
                }

                authRequired = false;
                Log("Silent credential renewal unavailable; trying the current local credentials.", DiagnosticLevel.Info);
                return true;
            case CredentialRenewalStatus.AuthenticationRequired:
                _deviceAssociationRequiredCredentials = null;
                _authenticationRequiredCredentials = credentials;
                authRequired = true;
                Log("Sony authorization was rejected; interactive authentication required.", DiagnosticLevel.Critical);
                return false;
            case CredentialRenewalStatus.DeviceAssociationRequired:
                _deviceAssociationRequiredCredentials = CurrentCredentials;
                authRequired = false;
                Log("Sony soundbar association needs attention; account authorization remains available.", DiagnosticLevel.Critical);
                return false;
            case CredentialRenewalStatus.TransientFailure:
                authRequired = false;
                Log("Sony credential renewal is temporarily unavailable; retrying without requiring sign-in.", DiagnosticLevel.Info);
                StartRenewalBackoff(credentials, renewal.ReachedSony);
                return !authenticatedHandshakeRejected;
            default:
                authRequired = false;
                Log("Sony credential renewal failed; retrying without requiring sign-in.", DiagnosticLevel.Critical);
                StartRenewalBackoff(credentials, renewal.ReachedSony);
                return !authenticatedHandshakeRejected;
        }
    }

    public void Start()
    {
        lock (_lifecycleLock)
        {
            ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposeRequested) != 0, this);
            _workerTask ??= Task.Run(WorkerLoopAsync);
        }
    }

    private async Task WorkerLoopAsync()
    {
        try
        {
            await WorkerLoopCoreAsync();
        }
        catch (OperationCanceledException) when (_cts.Token.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            Log($"Engine worker stopped unexpectedly: {DescribeFailure(ex)}", DiagnosticLevel.Critical);
        }
        finally
        {
            SetDisconnectedState();
        }
    }

    private async Task WorkerLoopCoreAsync()
    {
        var backoffSec = FirstReconnectDelaySeconds;

        // Sticky across retry attempts once a handshake proves auth is required;
        // cleared by replacement credentials or a successful authenticated handshake.
        bool authRequired = false;

        while (!_cts.Token.IsCancellationRequested)
        {
            var wake = Volatile.Read(ref _wake).Task;
            string host = _configuredHost ?? string.Empty;
            int port = _configuredPort;
            // A static host skips discovery, so there is no advertised name to show; use
            // the neutral product name rather than assuming a particular model.
            string deviceName = DefaultDeviceName;
            var reusingLastDiscovery = false;

            if (string.IsNullOrEmpty(host) && _lastDiscovered is { } known)
            {
                // A reconnect (the daily credential renewal, a network blip) almost always
                // finds the soundbar where it was, so try it there before multicasting and
                // probing the subnet again. A failed attempt forgets it.
                host = known.Host;
                port = known.Port;
                deviceName = known.Name;
                reusingLastDiscovery = true;
                Log($"Trying the last discovered soundbar at {host}:{port}.", DiagnosticLevel.Info);
            }
            else if (string.IsNullOrEmpty(host))
            {
                Log("Discovering soundbar on local network (mDNS + LAN probe)...", DiagnosticLevel.Verbose);
                var discovered = await _discoverAsync(TimeSpan.FromSeconds(6), _cts.Token);
                if (discovered != null)
                {
                    host = discovered.Host;
                    port = discovered.Port;
                    deviceName = discovered.Name;
                    Log($"Discovered soundbar at {host}:{port} ({deviceName})", DiagnosticLevel.Info);
                }
                else
                {
                    Log("Discovery returned no devices. Retrying...", DiagnosticLevel.Verbose);
                }
            }

            if (string.IsNullOrEmpty(host))
            {
                backoffSec = await WaitForRetryAsync(backoffSec, wake);
                continue;
            }

            var sessionEstablished = false;
            var networkMissing = false;

            IBraviaClient? client = null;
            using var connectionCts = CancellationTokenSource.CreateLinkedTokenSource(_cts.Token);
            var connectionTasks = new List<Task>();
            var connectionGeneration = Interlocked.Increment(ref _nextConnectionGeneration);
            var connectionFailure = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

            try
            {
                var credentials = CurrentCredentials;
                var refreshedForHandshake = false;
                CredentialRenewalStatus? preflightRenewalStatus = null;
                var suppressKeepaliveRenewal = false;
                var readyToConnect = true;

                if (_authenticationRequiredCredentials != null
                    && !ReferenceEquals(credentials, _authenticationRequiredCredentials))
                {
                    _authenticationRequiredCredentials = null;
                    authRequired = false;
                }
                if (!ReferenceEquals(credentials, _refreshSuppressedCredentials))
                    _refreshSuppressedCredentials = null;
                if (!ReferenceEquals(credentials, _deviceAssociationRequiredCredentials))
                    _deviceAssociationRequiredCredentials = null;
                if (!ReferenceEquals(credentials, _proactiveRenewalSuppressedCredentials))
                    _proactiveRenewalSuppressedCredentials = null;

                if (ReferenceEquals(credentials, _authenticationRequiredCredentials))
                {
                    authRequired = true;
                    readyToConnect = false;
                }
                else if (ReferenceEquals(credentials, _deviceAssociationRequiredCredentials))
                {
                    // Only replacement credentials can resolve this snapshot, so retrying would
                    // re-exchange the refresh token and re-read the device list on every backoff
                    // to reach the same decision that is waiting on the user.
                    authRequired = false;
                    readyToConnect = false;
                }
                else if (_credentialLifecycle != null
                    && IsNearingExpiry(credentials)
                    && !ReferenceEquals(credentials, _proactiveRenewalSuppressedCredentials)
                    && !IsRenewalDue())
                {
                    // The keys still work until they expire; the keepalive renews once the backoff ends.
                    Log("Local credentials nearing expiry; the last renewal failed, so connecting with them until the next attempt.", DiagnosticLevel.Verbose);
                }
                else if (_credentialLifecycle != null
                    && IsNearingExpiry(credentials)
                    && !ReferenceEquals(credentials, _proactiveRenewalSuppressedCredentials))
                {
                    Log("[Credential renewal] Trigger=proactive; local credentials nearing expiry; refreshing before authenticated connect.", DiagnosticLevel.Critical);
                    var renewal = await RenewAsync(_credentialLifecycle, credentials, connectionCts.Token);
                    preflightRenewalStatus = renewal.Status;
                    readyToConnect = TryUseRenewalResult(
                        renewal,
                        ref credentials,
                        ref authRequired,
                        authenticatedHandshakeRejected: false);
                    refreshedForHandshake = renewal.Status == CredentialRenewalStatus.Succeeded
                        && !_credentialLifecycle.IsLocalKeyRefreshPending(credentials);
                    suppressKeepaliveRenewal = renewal.Status != CredentialRenewalStatus.Succeeded;
                }

                var initialized = false;
                while (readyToConnect && !initialized)
                {
                    if (_credentialLifecycle?.CurrentCredentials is { } latestCredentials
                        && !ReferenceEquals(credentials, latestCredentials))
                    {
                        credentials = latestCredentials;
                        _authenticationRequiredCredentials = null;
                        authRequired = false;
                        if (!ReferenceEquals(credentials, _refreshSuppressedCredentials))
                            _refreshSuppressedCredentials = null;
                        if (!ReferenceEquals(credentials, _proactiveRenewalSuppressedCredentials))
                            _proactiveRenewalSuppressedCredentials = null;
                        refreshedForHandshake = !_credentialLifecycle.IsLocalKeyRefreshPending(credentials);
                    }

                    Log($"Connecting gRPC channel to {host}:{port}...", DiagnosticLevel.Info);
                    client = _clientFactory(host, port, credentials);
                    client.LogAction = Log;

                    try
                    {
                        await client.InitializeSessionAsync(connectionCts.Token);
                        authRequired = false;
                        if (ReferenceEquals(credentials, _refreshSuppressedCredentials))
                            _refreshSuppressedCredentials = null;
                        initialized = true;
                    }
                    catch (RpcException ex) when (ex.StatusCode == StatusCode.InvalidArgument)
                    {
                        if (!credentials.IsValid)
                        {
                            Log("Authenticated handshake failed: StatusCode=InvalidArgument, Classification=request_failure (credentials incomplete).", DiagnosticLevel.Critical);
                            throw;
                        }

                        Log("Authenticated handshake rejected with InvalidArgument.", DiagnosticLevel.Critical);
                        if (_credentialLifecycle == null)
                        {
                            _authenticationRequiredCredentials = credentials;
                            authRequired = true;
                            Log("Silent credential renewal unavailable; interactive authentication required.", DiagnosticLevel.Critical);
                            break;
                        }

                        if (refreshedForHandshake)
                        {
                            _refreshSuppressedCredentials = credentials;
                            authRequired = false;
                            Log("Authenticated handshake rejected renewed credentials; Classification=request_failure. Further refresh is suppressed for this credential snapshot.", DiagnosticLevel.Critical);
                            break;
                        }

                        if (ReferenceEquals(credentials, _refreshSuppressedCredentials))
                        {
                            authRequired = false;
                            Log("Authenticated handshake still rejects the current renewed credentials; Classification=request_failure. Retrying without another refresh.", DiagnosticLevel.Info);
                            break;
                        }

                        if (preflightRenewalStatus is { } preflightStatus)
                        {
                            if (preflightStatus == CredentialRenewalStatus.Unavailable)
                            {
                                _authenticationRequiredCredentials = credentials;
                                authRequired = true;
                                Log("Authenticated handshake rejected and silent renewal is unavailable; interactive authentication required.", DiagnosticLevel.Critical);
                            }
                            else
                            {
                                authRequired = false;
                                Log("Authenticated handshake rejected after a failed preflight renewal; retrying later without requiring sign-in.", DiagnosticLevel.Critical);
                            }
                            break;
                        }

                        if (!IsRenewalDue())
                        {
                            authRequired = false;
                            Log("Authenticated handshake rejected; the last renewal failed, so the next one waits for its backoff.", DiagnosticLevel.Info);
                            break;
                        }

                        Log("[Credential renewal] Trigger=reactive; authenticated handshake rejected; attempting one credential refresh.", DiagnosticLevel.Critical);
                        var renewal = await RenewAsync(_credentialLifecycle, credentials, connectionCts.Token);
                        if (!TryUseRenewalResult(
                                renewal,
                                ref credentials,
                                ref authRequired,
                                authenticatedHandshakeRejected: true))
                            break;

                        refreshedForHandshake = renewal.Status == CredentialRenewalStatus.Succeeded
                            && !_credentialLifecycle.IsLocalKeyRefreshPending(credentials);
                        try
                        {
                            client.Dispose();
                        }
                        catch (Exception disposeError)
                        {
                            Log($"Rejected client dispose warning: {DescribeFailure(disposeError)}", DiagnosticLevel.Info);
                        }
                        client = null;
                    }
                    catch (RpcException ex)
                    {
                        var classification = ex.StatusCode switch
                        {
                            StatusCode.Unavailable => "network_failure",
                            StatusCode.NotFound or StatusCode.OutOfRange => "request_failure",
                            _ => "unknown"
                        };
                        Log($"Authenticated handshake failed: StatusCode={ex.StatusCode}, Classification={classification}.", DiagnosticLevel.Critical);
                        throw;
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        // A malformed device response (for example a session random of the
                        // wrong length, or an hmac_key that is not usable) is not a transport
                        // fault. Classifying it here keeps it out of the generic connection
                        // handler, which reported only an exception type name and gave no
                        // indication that the device, not the network, is at fault.
                        Log($"Authenticated handshake failed: ExceptionType={DescribeFailure(ex)}, Classification=protocol_failure. Retrying without requiring sign-in.", DiagnosticLevel.Critical);
                        authRequired = false;
                        break;
                    }
                }

                if (initialized && client != null)
                {
                    Log("Full security handshake completed (ConfirmSignin + ConfirmKeys).", DiagnosticLevel.Info);
                    sessionEstablished = true;
                    if (string.IsNullOrEmpty(_configuredHost))
                    {
                        _lastDiscovered = new DiscoveredDevice(host, port, deviceName);
                        RecordSoundbarNetwork(host);
                    }

                    var connectedAt = _timeProvider.GetTimestamp();
                    ActivateConnection(connectionGeneration);

                    var notifyStream = new NotifyStreamGate();
                    var notifyTask = NotifyLoopAsync(client, connectionGeneration, notifyStream, connectionCts.Token);
                    connectionTasks.Add(notifyTask);
                    Log("Live notify stream started.", DiagnosticLevel.Info);

                    var initialSnapshotTask = InitialSnapshotAsync(
                        client,
                        deviceName,
                        connectionGeneration,
                        connectionFailure,
                        connectionCts.Token);
                    connectionTasks.Add(initialSnapshotTask);

                    // Start command drain loop and keepalive loop
                    var cmdDrainTask = CommandDrainLoopAsync(client, deviceName, connectionGeneration, connectionCts.Token);
                    connectionTasks.Add(cmdDrainTask);

                    var keepAliveTask = KeepAlivePollLoopAsync(
                        client,
                        deviceName,
                        connectionGeneration,
                        suppressKeepaliveRenewal,
                        notifyStream,
                        connectionCts.Token);
                    connectionTasks.Add(keepAliveTask);

                    var connectionEnded = Task.WhenAny(notifyTask, cmdDrainTask, keepAliveTask, connectionFailure.Task);
                    if (await Task.WhenAny(initialSnapshotTask, connectionEnded) == initialSnapshotTask
                        && await initialSnapshotTask)
                    {
                        await connectionEnded;
                        // A connection that held for a while is worth trying again almost at once;
                        // one that the soundbar drops right away keeps the full delay.
                        backoffSec = _timeProvider.GetElapsedTime(connectedAt) >= SettledConnection
                            ? QuickReconnectDelaySeconds
                            : FirstReconnectDelaySeconds;
                        // Checks asked for while it was connected do not concern the next retry.
                        wake = Volatile.Read(ref _wake).Task;
                    }
                }
            }
            catch (OperationCanceledException) when (_cts.Token.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                networkMissing = IsNetworkMissing(ex);
                Log($"Connection/Stream error: {DescribeFailure(ex)}", DiagnosticLevel.Critical);
            }
            finally
            {
                // While this PC has no network, the failure says nothing about the soundbar's
                // address; forgetting it cost a five-second search after every wake.
                if (reusingLastDiscovery && !sessionEstablished && !networkMissing)
                    _lastDiscovered = null;

                try
                {
                    connectionCts.Cancel();
                }
                catch (Exception ex)
                {
                    Log($"Connection cancellation warning: {DescribeFailure(ex)}", DiagnosticLevel.Info);
                }

                // A renewal on the open connection that finds sign-in needed records it in the
                // field, not in this loop's flag; without it the sign-in prompt waited one backoff.
                var currentCredentials = CurrentCredentials;
                SetDisconnectedState(connectionGeneration,
                    authRequired || ReferenceEquals(currentCredentials, _authenticationRequiredCredentials),
                    ReferenceEquals(currentCredentials, _deviceAssociationRequiredCredentials));

                try
                {
                    await AwaitConnectionTasksAsync(connectionTasks, connectionCts.Token);
                }
                finally
                {
                    try
                    {
                        client?.Dispose();
                    }
                    catch (Exception ex)
                    {
                        Log($"Client dispose warning: {DescribeFailure(ex)}", DiagnosticLevel.Info);
                    }
                }
            }

            if (!_cts.Token.IsCancellationRequested)
                backoffSec = await WaitForRetryAsync(backoffSec, wake);
        }
    }

    /// <returns>The backoff for the retry after this one: doubled, or short again after a wake.</returns>
    private async Task<int> WaitForRetryAsync(int backoffSec, Task wake)
    {
        if (!await DelayOrWakeAsync(TimeSpan.FromSeconds(backoffSec), wake, _cts.Token))
            return Math.Clamp(backoffSec * 2, FirstReconnectDelaySeconds, LongestReconnectDelaySeconds);

        Log("Connection check requested; retrying now.", DiagnosticLevel.Verbose);
        return FirstReconnectDelaySeconds;
    }

    private void RecordSoundbarNetwork(string host)
    {
        try
        {
            SubnetProbes.RecordSoundbar(host);
        }
        catch (Exception ex)
        {
            // Remembering the network only narrows later sweeps; it must not cost the connection.
            Log($"Could not record the soundbar's network: {DescribeFailure(ex)}", DiagnosticLevel.Info);
        }
    }

    internal Task Completion
    {
        get
        {
            lock (_lifecycleLock)
            {
                return _workerTask ?? Task.CompletedTask;
            }
        }
    }

    internal int ActiveCommandDrainReaders => Volatile.Read(ref _activeCommandDrainReaders);
    internal int MaxConcurrentCommandDrainReaders => Volatile.Read(ref _maxConcurrentCommandDrainReaders);
    internal int UnansweredCommands
    {
        get { lock (_stateLock) return _ownWrites.Values.Sum(writes => writes.Unanswered); }
    }
    internal long ActiveConnectionGeneration
    {
        get { lock (_stateLock) return _activeConnectionGeneration; }
    }

    private async Task NotifyLoopAsync(
        IBraviaClient client,
        long connectionGeneration,
        NotifyStreamGate notifyStream,
        CancellationToken ct)
    {
        try
        {
            var reopened = false;
            while (true)
            {
                var stream = await notifyStream.OpenStreamAsync(ct);
                if (reopened) Log("Live notify stream started on the renewed session.", DiagnosticLevel.Info);

                try
                {
                    await foreach (var msgBytes in client.ReadNotificationsAsync(stream.Token))
                    {
                        stream.Token.ThrowIfCancellationRequested();
                        foreach (var (path, value) in NotifyParser.ParseNotifyEntries(msgBytes))
                            ApplyDeltaForConnection(connectionGeneration, path, value);
                    }

                    return;
                }
                catch (Exception) when (stream.IsCancellationRequested && !ct.IsCancellationRequested)
                {
                    // A device-session renewal closed this stream; the next one binds to the
                    // renewed session.
                    reopened = true;
                }
                finally
                {
                    notifyStream.CloseStream(stream);
                }
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
        }
        catch (RpcException ex) when (ex.StatusCode == StatusCode.Cancelled && ct.IsCancellationRequested)
        {
            // gRPC reports the engine's own cancellation this way; it is not a failure.
        }
        catch (Exception ex)
        {
            Log($"Notify stream ended: {DescribeFailure(ex)}", DiagnosticLevel.Critical);
        }
    }

    private async Task<bool> InitialSnapshotAsync(
        IBraviaClient client,
        string deviceName,
        long connectionGeneration,
        TaskCompletionSource<bool> connectionFailure,
        CancellationToken ct)
    {
        try
        {
            var baselineRevision = CaptureSnapshotRevision(connectionGeneration);
            if (baselineRevision == null) return false;

            var initialStates = await client.GetInitialStatesAsync(MonitoredPaths, ct);
            ct.ThrowIfCancellationRequested();

            if (initialStates.Count == 0)
            {
                Log("Initial snapshot returned no monitored state.", DiagnosticLevel.Critical);
                connectionFailure.TrySetResult(true);
                return false;
            }

            Log($"Snapshot received ({initialStates.Count} paths). Applying state...", DiagnosticLevel.Verbose);
            ApplySnapshotForConnection(initialStates, deviceName, connectionGeneration, baselineRevision.Value);
            return true;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return false;
        }
        catch (Exception ex)
        {
            Log($"Initial snapshot warning: {DescribeFailure(ex)}", DiagnosticLevel.Critical);
            connectionFailure.TrySetResult(true);
            return false;
        }
    }

    private async Task AwaitConnectionTasksAsync(IReadOnlyCollection<Task> tasks, CancellationToken connectionToken)
    {
        if (tasks.Count == 0) return;

        try
        {
            await Task.WhenAll(tasks);
        }
        catch (OperationCanceledException) when (connectionToken.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            Log($"Connection worker cleanup warning: {DescribeFailure(ex)}", DiagnosticLevel.Info);
        }
    }

    // Nothing is known about the soundbar yet, so nothing is published: this used to announce
    // Connected with volume 0 in standby, which the flyout and the tray showed until the first
    // snapshot arrived. That snapshot makes the connection visible and opens it for commands.
    private void ActivateConnection(long connectionGeneration)
    {
        lock (_stateLock)
        {
            _activeConnectionGeneration = connectionGeneration;
            _fieldRevisions.Clear();
            _ownWrites.Clear();
            _stateRevision++;
        }
    }

    private void SetDisconnectedState(long? connectionGeneration = null, bool authRequired = false, bool deviceAssociationRequired = false)
    {
        SoundbarState? disconnectedState = null;
        var sequence = 0L;

        lock (_stateLock)
        {
            // Never clobber a state owned by a different, still-active connection,
            // but a connection that never activated (e.g. handshake rejected)
            // must still be able to publish the auth-required flag.
            if (connectionGeneration.HasValue
                && _activeConnectionGeneration != 0
                && _activeConnectionGeneration != connectionGeneration.Value)
                return;

            _activeConnectionGeneration = 0;
            _fieldRevisions.Clear();
            _ownWrites.Clear();
            _stateRevision++;

            var disconnected = SoundbarState.Disconnected with
            {
                AuthRequired = authRequired,
                DeviceAssociationRequired = !authRequired && deviceAssociationRequired
            };
            if (_currentState != disconnected)
            {
                _currentState = disconnected;
                disconnectedState = _currentState;
                sequence = ++_publishSequence;
            }
        }

        if (disconnectedState != null)
        {
            PublishState(disconnectedState, sequence);
        }
    }

    private long? CaptureSnapshotRevision(long connectionGeneration)
    {
        lock (_stateLock)
        {
            return _activeConnectionGeneration == connectionGeneration
                ? _stateRevision
                : null;
        }
    }

    private void PublishState(SoundbarState state, long sequence)
    {
        lock (_publishLock)
        {
            if (sequence <= _publishedSequence)
                return;
            _publishedSequence = sequence;

            var handlers = StateChanged;
            if (handlers == null) return;

            foreach (Action<SoundbarState> handler in handlers.GetInvocationList())
            {
                try
                {
                    handler(state);
                }
                catch (Exception ex)
                {
                    Log($"StateChanged subscriber warning: {DescribeFailure(ex)}", DiagnosticLevel.Critical);
                }
            }
        }
    }

    private async Task CommandDrainLoopAsync(IBraviaClient client, string deviceName, long connectionGeneration, CancellationToken ct)
    {
        var activeReaders = Interlocked.Increment(ref _activeCommandDrainReaders);
        UpdateMaximum(ref _maxConcurrentCommandDrainReaders, activeReaders);

        try
        {
            await CommandDrainCoreAsync(client, deviceName, connectionGeneration, ct);
        }
        finally
        {
            Interlocked.Decrement(ref _activeCommandDrainReaders);
        }
    }

    private async Task CommandDrainCoreAsync(IBraviaClient client, string deviceName, long connectionGeneration, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                if (!await _cmdChannel.Reader.WaitToReadAsync(ct))
                    break;

                while (_cmdChannel.Reader.TryRead(out var cmd))
                {
                    if (cmd.Generation != connectionGeneration)
                        continue;

                    var path = cmd.Path;
                    var value = cmd.Value;

                    // A slider drag queues a command per step, each costing two round trips;
                    // only the last value of a run of the same slider matters.
                    if (path is "volume" or "sound_setting.volume.rear")
                    {
                        while (_cmdChannel.Reader.TryPeek(out var next)
                            && next.Generation == connectionGeneration
                            && next.Path == path)
                        {
                            CommandFinished(cmd, CommandResult.Superseded);
                            _cmdChannel.Reader.TryRead(out cmd);
                            value = cmd.Value;
                        }
                    }

                    if (ct.IsCancellationRequested || !IsConnectionActive(connectionGeneration))
                        break;

                    CommandSent(cmd);
                    try
                    {
                        bool succeeded;
                        if (value is int intVal)
                        {
                            succeeded = await client.ExecCommandAsync(path, intValue: intVal, ct: ct);
                        }
                        else if (value is bool boolVal)
                        {
                            succeeded = await client.ExecCommandAsync(path, boolValue: boolVal, ct: ct);
                        }
                        else if (value is string strVal)
                        {
                            succeeded = await client.ExecCommandAsync(path, stringValue: strVal, ct: ct);
                        }
                        else
                        {
                            Log($"Command '{path}' has an unsupported value type.", DiagnosticLevel.Critical);
                            return;
                        }

                        CommandFinished(cmd, succeeded ? CommandResult.Accepted : CommandResult.Refused);
                        if (!succeeded)
                        {
                            Log($"Command '{path}' was rejected by the device.", DiagnosticLevel.Info);
                            if (!await RestoreDeviceStateAsync(client, deviceName, connectionGeneration, ct))
                                return;
                        }
                    }
                    catch (OperationCanceledException) when (ct.IsCancellationRequested)
                    {
                        break;
                    }
                    catch (RpcException ex) when (BraviaClient.IsUnsupportedPathStatus(ex.StatusCode))
                    {
                        // How the soundbar answers a control this model lacks, such as the rear level
                        // without rear speakers or an input it does not have.
                        CommandFinished(cmd, CommandResult.Refused);
                        Log($"Command '{path}' was rejected by the device ({ex.StatusCode}).", DiagnosticLevel.Info);
                        if (!await RestoreDeviceStateAsync(client, deviceName, connectionGeneration, ct))
                            return;
                    }
                    catch (Exception ex)
                    {
                        CommandFinished(cmd, CommandResult.Refused);
                        Log($"Command '{path}' exec error: {DescribeFailure(ex)}", DiagnosticLevel.Critical);
                        if (!await RestoreDeviceStateAsync(client, deviceName, connectionGeneration, ct))
                            return;
                    }
                }
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                Log($"Command drain error: {DescribeFailure(ex)}", DiagnosticLevel.Critical);
                return;
            }
        }
    }

    private void CommandSent(QueuedCommand command)
    {
        lock (_stateLock)
        {
            if (_activeConnectionGeneration != command.Generation) return;

            var now = _timeProvider.GetTimestamp();
            foreach (var change in command.Changes)
                _ownWrites[change.Field].Sent.Add((change.Value, now));
        }
    }

    private void CommandFinished(QueuedCommand command, CommandResult result)
    {
        lock (_stateLock)
        {
            if (_activeConnectionGeneration != command.Generation) return;

            foreach (var change in command.Changes)
            {
                var writes = _ownWrites[change.Field];
                writes.Unanswered--;
                if (result == CommandResult.Accepted)
                {
                    writes.AcceptedAt = _timeProvider.GetTimestamp();
                }
                else if (result == CommandResult.Refused)
                {
                    // The soundbar reports no change it refused, and its own value is wanted back.
                    writes.AcceptedAt = null;
                    var refused = writes.Sent.FindLastIndex(sent => Equals(sent.Value, change.Value));
                    if (refused >= 0) writes.Sent.RemoveAt(refused);
                }
            }
        }
    }

    /// <summary>
    /// True when a report is one of this app's own commands coming back after a newer one was made.
    /// Taking it for news moved the slider back and lost the wheel steps made in the meantime.
    /// </summary>
    /// <remarks>
    /// The soundbar reports changes in the order it made them, so the oldest unreported value that
    /// matches is the one being reported. A change made elsewhere matches none, and is news.
    /// </remarks>
    private bool IsSupersededEchoLocked(string field, object value)
    {
        if (!_ownWrites.TryGetValue(field, out var writes)) return false;

        writes.Sent.RemoveAll(sent => _timeProvider.GetElapsedTime(sent.SentAt) > SettleWindow);
        var echo = writes.Sent.FindIndex(sent => Equals(sent.Value, value));
        if (echo < 0) return false;

        var newerSent = echo < writes.Sent.Count - 1;
        writes.Sent.RemoveRange(0, echo + 1);
        return newerSent || (writes.Unanswered > 0 && !Equals(writes.Newest, value));
    }

    /// <summary>
    /// True while a value read from the soundbar may be from before a command of this app: one that
    /// it has not answered, or accepted only just now and may still be carrying out.
    /// </summary>
    private bool IsSettlingLocked(string field) =>
        _ownWrites.TryGetValue(field, out var writes)
        && (writes.Unanswered > 0
            || (writes.AcceptedAt is { } acceptedAt && _timeProvider.GetElapsedTime(acceptedAt) < SettleWindow));

    // A command that fails leaves its optimistic change on screen. It used to end the connection
    // (Disconnected, a backoff, a new handshake) every time, also when the soundbar merely lacked the
    // control. Reading the device's state again replaces the optimistic change; only a failed read
    // means the connection itself is in trouble.
    private async Task<bool> RestoreDeviceStateAsync(
        IBraviaClient client,
        string deviceName,
        long connectionGeneration,
        CancellationToken ct)
    {
        try
        {
            var baselineRevision = CaptureSnapshotRevision(connectionGeneration);
            if (baselineRevision == null) return false;

            var snapshot = await client.GetInitialStatesAsync(MonitoredPaths, ct);
            ct.ThrowIfCancellationRequested();
            if (snapshot.Count == 0)
            {
                Log("The device returned no state after a failed command; reconnecting.", DiagnosticLevel.Critical);
                return false;
            }

            ApplySnapshotForConnection(snapshot, deviceName, connectionGeneration, baselineRevision.Value);
            return true;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return false;
        }
        catch (Exception ex)
        {
            Log($"Reading the device state after a failed command failed: {DescribeFailure(ex)}; reconnecting.", DiagnosticLevel.Critical);
            return false;
        }
    }

    private bool IsConnectionActive(long connectionGeneration)
    {
        lock (_stateLock)
        {
            return _activeConnectionGeneration == connectionGeneration;
        }
    }

    private async Task KeepAlivePollLoopAsync(
        IBraviaClient client,
        string deviceName,
        long connectionGeneration,
        bool suppressCredentialRenewal,
        NotifyStreamGate notifyStream,
        CancellationToken ct)
    {
        var sessionStarted = _timeProvider.GetTimestamp();
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await DelayOrWakeAsync(TimeSpan.FromSeconds(25), Volatile.Read(ref _wake).Task, ct);
                ct.ThrowIfCancellationRequested();

                var credentials = CurrentCredentials;
                if (!suppressCredentialRenewal
                    && _credentialLifecycle != null
                    && IsNearingExpiry(credentials)
                    && !ReferenceEquals(credentials, _proactiveRenewalSuppressedCredentials)
                    && IsRenewalDue())
                {
                    switch (await RenewCredentialsInPlaceAsync(_credentialLifecycle, client, credentials, notifyStream, ct))
                    {
                        case InPlaceRenewal.Renewed:
                            sessionStarted = _timeProvider.GetTimestamp();
                            break;
                        case InPlaceRenewal.KeepCurrent:
                            // As after a failed renewal before connecting: the current keys work
                            // until they expire, and the device's rejection then starts a reactive
                            // renewal. Retrying on every poll would only repeat the failure.
                            suppressCredentialRenewal = true;
                            break;
                        default:
                            Log("Local credentials nearing expiry; reconnecting for renewal.", DiagnosticLevel.Info);
                            return;
                    }
                }

                if (_timeProvider.GetElapsedTime(sessionStarted) >= DeviceSessionRenewalInterval)
                {
                    Log("Device session is due for renewal.", DiagnosticLevel.Verbose);
                    await RenewDeviceSessionAsync(client, notifyStream, ct);
                    sessionStarted = _timeProvider.GetTimestamp();
                }

                var baselineRevision = CaptureSnapshotRevision(connectionGeneration);
                if (baselineRevision == null) return;

                var snapshot = await client.GetInitialStatesAsync(MonitoredPaths, ct);
                ct.ThrowIfCancellationRequested();

                if (snapshot.Count == 0)
                {
                    // Every path was rejected, which means the device ended the session. Renew it
                    // once on the open connection; if that does not restore it, reconnect.
                    Log("Device rejected every state query; renewing the device session.", DiagnosticLevel.Info);
                    await RenewDeviceSessionAsync(client, notifyStream, ct);
                    sessionStarted = _timeProvider.GetTimestamp();

                    baselineRevision = CaptureSnapshotRevision(connectionGeneration);
                    if (baselineRevision == null) return;

                    snapshot = await client.GetInitialStatesAsync(MonitoredPaths, ct);
                    ct.ThrowIfCancellationRequested();
                }

                if (snapshot.Count == 0)
                    throw new InvalidOperationException("Keepalive returned no monitored state.");

                ApplySnapshotForConnection(snapshot, deviceName, connectionGeneration, baselineRevision.Value);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                break;
            }
            catch (RpcException ex) when (ex.StatusCode == StatusCode.Cancelled && ct.IsCancellationRequested)
            {
                // gRPC reports the engine's own cancellation this way; it is not a failure.
                break;
            }
            catch (Exception ex)
            {
                Log($"Keepalive poll failed: {DescribeFailure(ex)}", DiagnosticLevel.Critical);
                throw;
            }
        }
    }

    private enum InPlaceRenewal
    {
        Renewed,
        KeepCurrent,
        Reconnect
    }

    // Renewing the daily credentials used to end the connection and build a new one, so the
    // soundbar showed as disconnected once a day. The device accepts a new handshake on the open
    // connection, as the hourly session renewal relies on, so renew and repeat the handshake
    // there. Any outcome but a clean success leads to the reconnect path, which handles them all.
    private async Task<InPlaceRenewal> RenewCredentialsInPlaceAsync(
        SonyCredentialLifecycle lifecycle,
        IBraviaClient client,
        SonyCredentials credentials,
        NotifyStreamGate notifyStream,
        CancellationToken ct)
    {
        Log("[Credential renewal] Trigger=proactive; local credentials nearing expiry; renewing on the open connection.", DiagnosticLevel.Critical);
        var renewal = await RenewAsync(lifecycle, credentials, ct);
        var renewed = credentials;
        var authRequired = false;

        // Sign-in or a soundbar choice is needed; ending the connection reports it.
        if (!TryUseRenewalResult(renewal, ref renewed, ref authRequired, authenticatedHandshakeRejected: false))
            return InPlaceRenewal.Reconnect;
        if (renewal.Status != CredentialRenewalStatus.Succeeded || lifecycle.IsLocalKeyRefreshPending(renewed))
            return InPlaceRenewal.KeepCurrent;

        // The notification stream belongs to the old session, as in a device-session renewal.
        notifyStream.BeginRenewal();
        try
        {
            await client.ReauthenticateAsync(renewed, ct);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            Log($"[Credential renewal] The handshake with renewed credentials failed on the open connection ({DescribeFailure(ex)}); reconnecting with them.", DiagnosticLevel.Critical);
            return InPlaceRenewal.Reconnect;
        }
        finally
        {
            notifyStream.EndRenewal();
        }

        Log("[Credential renewal] Handshake completed with the renewed credentials on the open connection.", DiagnosticLevel.Critical);
        return InPlaceRenewal.Renewed;
    }

    private async Task RenewDeviceSessionAsync(
        IBraviaClient client,
        NotifyStreamGate notifyStream,
        CancellationToken ct)
    {
        // The notification stream is bound to the old session, so close it before the handshake
        // and let its replacement open once the new session exists.
        notifyStream.BeginRenewal();
        try
        {
            await client.InitializeSessionAsync(ct);
        }
        finally
        {
            notifyStream.EndRenewal();
        }

        Log("Device session renewed; handshake completed on the open connection.", DiagnosticLevel.Info);
    }

    internal void ApplySnapshot(Dictionary<string, object?> snapshot, string deviceName) =>
        ApplySnapshotCore(snapshot, deviceName, null, long.MaxValue);

    internal void ApplySnapshotForConnection(
        Dictionary<string, object?> snapshot,
        string deviceName,
        long connectionGeneration,
        long baselineRevision) =>
        ApplySnapshotCore(snapshot, deviceName, connectionGeneration, baselineRevision);

    private void ApplySnapshotCore(
        Dictionary<string, object?> snapshot,
        string deviceName,
        long? connectionGeneration,
        long baselineRevision)
    {
        SoundbarState? stateToPublish = null;
        var sequence = 0L;

        lock (_stateLock)
        {
            if (connectionGeneration.HasValue
                && _activeConnectionGeneration != connectionGeneration.Value)
                return;

            var cur = _currentState;
            var next = cur with
            {
                Connected = true,
                DeviceName = deviceName,
                AuthRequired = false,
                DeviceAssociationRequired = false
            };
            var appliedFields = new List<string>();

            bool CanApply(string field) => baselineRevision == long.MaxValue
                || ((!_fieldRevisions.TryGetValue(field, out var revision) || revision <= baselineRevision)
                    && !IsSettlingLocked(field));

            foreach (var field in StateFields)
            {
                if (!TryGetFirst(snapshot, field.Paths, out var value)
                    || value is null
                    || !CanApply(field.Name)
                    || field.Apply(next, value) is not { } applied)
                {
                    continue;
                }

                next = applied;
                appliedFields.Add(field.Name);
            }

            var codec = next.Codec;
            var channel = next.Channel;
            bool codecPresent = TryGetFirst(snapshot, CodecPaths, out var codecValue);
            bool noAudioApplied = false;

            if (codecPresent && CanApply(nameof(SoundbarState.Codec)))
            {
                var normalizedCodec = NormalizeAudioValue(codecValue);
                if (normalizedCodec != null)
                {
                    codec = normalizedCodec;
                    appliedFields.Add(nameof(SoundbarState.Codec));
                }
                else if (CanApply(nameof(SoundbarState.Channel)))
                {
                    codec = null;
                    channel = null;
                    noAudioApplied = true;
                    appliedFields.Add(nameof(SoundbarState.Codec));
                    appliedFields.Add(nameof(SoundbarState.Channel));
                }
            }

            bool channelPresent = TryGetFirst(snapshot, ChannelPaths, out var channelValue);

            if (channelPresent && !noAudioApplied && CanApply(nameof(SoundbarState.Channel)))
            {
                channel = NormalizeAudioValue(channelValue);
                appliedFields.Add(nameof(SoundbarState.Channel));
            }

            MarkFieldsLocked(appliedFields);

            next = next with { Codec = codec, Channel = channel };

            if (next != cur)
            {
                _currentState = next;
                stateToPublish = next;
                sequence = ++_publishSequence;
            }
        }

        if (stateToPublish != null)
            PublishState(stateToPublish, sequence);
    }

    internal void ApplyDelta(string path, object? value) => ApplyDeltaCore(null, path, value);

    internal void ApplyDeltaForConnection(long connectionGeneration, string path, object? value) =>
        ApplyDeltaCore(connectionGeneration, path, value);

    private void ApplyDeltaCore(long? connectionGeneration, string path, object? value)
    {
        SoundbarState? stateToPublish = null;
        var sequence = 0L;

        lock (_stateLock)
        {
            if (connectionGeneration.HasValue
                && _activeConnectionGeneration != connectionGeneration.Value)
                return;

            var cur = _currentState;
            var next = cur;
            var updatedFields = new List<string>();

            if (CodecPaths.Contains(path))
            {
                var codec = NormalizeAudioValue(value);
                next = codec == null
                    ? cur with { Codec = null, Channel = null }
                    : cur with { Codec = codec };
                updatedFields.Add(nameof(SoundbarState.Codec));
                if (codec == null) updatedFields.Add(nameof(SoundbarState.Channel));
            }
            else if (ChannelPaths.Contains(path))
            {
                next = cur with { Channel = NormalizeAudioValue(value) };
                updatedFields.Add(nameof(SoundbarState.Channel));
            }
            else if (value != null
                && StateFieldsByPath.TryGetValue(path, out var field)
                && field.Apply(cur, value) is { } applied)
            {
                if (IsSupersededEchoLocked(field.Name, field.Read(applied))) return;
                next = applied;
                updatedFields.Add(field.Name);
            }
            else
            {
                return;
            }

            MarkFieldsLocked(updatedFields);
            if (next != cur)
            {
                _currentState = next;
                // Before the first snapshot the rest of the state is still unknown; it publishes both.
                if (next.Connected || connectionGeneration == null)
                {
                    stateToPublish = next;
                    sequence = ++_publishSequence;
                }
            }
        }

        if (stateToPublish != null)
            PublishState(stateToPublish, sequence);
    }

    private void MarkFieldsLocked(IEnumerable<string> fields)
    {
        long? revision = null;
        foreach (var field in fields)
        {
            revision ??= ++_stateRevision;
            _fieldRevisions[field] = revision.Value;
        }
    }

    private static bool TryGetFirst(Dictionary<string, object?> snapshot, string[] paths, out object? value)
    {
        foreach (var candidate in paths)
        {
            if (snapshot.TryGetValue(candidate, out value))
                return true;
        }

        value = null;
        return false;
    }

    private static string? NormalizeBass(object value) =>
        value.ToString()?.Trim().ToLowerInvariant() is { } bass and ("min" or "mid" or "max") ? bass : null;

    private static string? NormalizeFunction(object value)
    {
        var function = value.ToString()?.Trim();
        return string.IsNullOrEmpty(function)
            || function.Equals("unknown", StringComparison.OrdinalIgnoreCase)
            || function.Equals("none", StringComparison.OrdinalIgnoreCase)
                ? null
                : function;
    }

    private static bool ParseBoolean(object value)
    {
        if (value is bool boolean) return boolean;
        var text = value.ToString()?.Trim();
        return text is not null
            && (text.Equals("on", StringComparison.OrdinalIgnoreCase)
                || text.Equals("active", StringComparison.OrdinalIgnoreCase)
                || text == "1"
                || text.Equals("true", StringComparison.OrdinalIgnoreCase));
    }

    private static void UpdateMaximum(ref int maximum, int candidate)
    {
        var current = Volatile.Read(ref maximum);
        while (candidate > current)
        {
            var observed = Interlocked.CompareExchange(ref maximum, candidate, current);
            if (observed == current) return;
            current = observed;
        }
    }

    private static string? NormalizeAudioValue(object? value)
    {
        var text = value?.ToString()?.Trim();
        if (string.IsNullOrEmpty(text)) return null;

        return text.Equals("NoAudio", StringComparison.OrdinalIgnoreCase)
            || text.Equals("NoChannel", StringComparison.OrdinalIgnoreCase)
            || text.Equals("none", StringComparison.OrdinalIgnoreCase)
            || text.Equals("unknown", StringComparison.OrdinalIgnoreCase)
            || text.Equals("invalid", StringComparison.OrdinalIgnoreCase)
                ? null
                : text;
    }

    public Task<bool> SetVolumeAsync(int volume)
    {
        volume = Math.Clamp(volume, 0, 100);
        return Task.FromResult(TryQueueCommand(
            "volume",
            state => !state.Power || state.Volume == volume
                ? null
                : (state with { Volume = volume, Mute = false }, volume)));
    }

    /// <summary>
    /// Moves the volume from where it is now, so steps made faster than the soundbar answers add up.
    /// </summary>
    public Task<bool> StepVolumeAsync(int steps)
    {
        return Task.FromResult(TryQueueCommand(
            "volume",
            state =>
            {
                var volume = Math.Clamp(state.Volume + steps, 0, 100);
                return !state.Power || volume == state.Volume
                    ? null
                    : (state with { Volume = volume, Mute = false }, volume);
            }));
    }

    public Task<bool> SetBassAsync(string level)
    {
        if (string.IsNullOrWhiteSpace(level)) return Task.FromResult(false);
        level = level.Trim().ToLowerInvariant();
        if (level != "min" && level != "mid" && level != "max") return Task.FromResult(false);

        return Task.FromResult(TryQueueCommand(
            "sound_setting.volume.bass",
            state => !state.Power || state.Bass == level
                ? null
                : (state with { Bass = level }, level)));
    }

    public Task<bool> SetFunctionAsync(string function)
    {
        if (string.IsNullOrWhiteSpace(function)) return Task.FromResult(false);
        function = function.Trim().ToLowerInvariant();
        return Task.FromResult(TryQueueCommand(
            "playback_control.function",
            state => !state.Power || state.Function == function
                ? null
                : (state with { Function = function }, function)));
    }

    public Task<bool> SetRearLevelAsync(int level)
    {
        level = Math.Clamp(
            level,
            BraviaControlRanges.MinimumRearLevel,
            BraviaControlRanges.MaximumRearLevel);
        return Task.FromResult(TryQueueCommand(
            "sound_setting.volume.rear",
            state => !state.Power || state.RearLevel == level
                ? null
                : (state with { RearLevel = level }, level)));
    }

    public Task<bool> ToggleMuteAsync()
    {
        return Task.FromResult(TryQueueCommand(
            "mute",
            state => !state.Power
                ? null
                : (state with { Mute = !state.Mute }, (object)!state.Mute)));
    }

    public Task<bool> ToggleNightModeAsync()
    {
        return Task.FromResult(TryQueueCommand(
            "sound_setting.night_mode",
            state => !state.Power
                ? null
                : (state with { NightMode = !state.NightMode }, (object)!state.NightMode)));
    }

    public Task<bool> ToggleSoundFieldAsync()
    {
        return Task.FromResult(TryQueueCommand(
            "sound_setting.sound_field",
            state => !state.Power
                ? null
                : (state with { SoundField = !state.SoundField }, (object)!state.SoundField)));
    }

    public Task<bool> ToggleVoiceModeAsync()
    {
        return Task.FromResult(TryQueueCommand(
            "sound_setting.voice_mode",
            state => !state.Power
                ? null
                : (state with { VoiceMode = !state.VoiceMode }, (object)!state.VoiceMode)));
    }

    public Task<bool> TogglePowerAsync()
    {
        return Task.FromResult(TryQueueCommand(
            "power",
            state =>
            {
                var target = !state.Power;
                return (state with { Power = target, Mute = target ? false : state.Mute }, (object)target);
            }));
    }

    private bool TryQueueCommand(
        string path,
        Func<SoundbarState, (SoundbarState State, object Value)?> transition)
    {
        SoundbarState? stateToPublish;
        long sequence;

        lock (_stateLock)
        {
            if (Volatile.Read(ref _disposeRequested) != 0
                || _activeConnectionGeneration == 0
                || !_currentState.Connected)
                return false;

            if (transition(_currentState) is not { } result || result.State == _currentState)
                return false;

            var changes = StateFields
                .Where(field => !Equals(field.Read(result.State), field.Read(_currentState)))
                .Select(field => new FieldChange(field.Name, field.Read(result.State)))
                .ToArray();

            if (!_cmdChannel.Writer.TryWrite(new(_activeConnectionGeneration, path, result.Value, changes)))
                return false;

            foreach (var change in changes)
            {
                if (!_ownWrites.TryGetValue(change.Field, out var writes))
                    _ownWrites[change.Field] = writes = new OwnWrites();
                writes.Unanswered++;
                writes.Newest = change.Value;
            }

            _currentState = result.State;
            MarkFieldsLocked(changes.Select(change => change.Field));
            stateToPublish = _currentState;
            sequence = ++_publishSequence;
        }

        PublishState(stateToPublish, sequence);
        return true;
    }

    private void BeginStop()
    {
        if (Interlocked.Exchange(ref _disposeRequested, 1) != 0)
            return;

        _cmdChannel.Writer.TryComplete();
        try
        {
            _cts.Cancel();
        }
        catch (Exception ex)
        {
            Log($"Engine cancellation warning: {DescribeFailure(ex)}", DiagnosticLevel.Info);
        }
    }

    public async Task StopAsync()
    {
        BeginStop();

        try
        {
            await Completion.ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            FinalizeResources();
        }
    }

    public async ValueTask DisposeAsync()
    {
        await StopAsync().ConfigureAwait(false);
        GC.SuppressFinalize(this);
    }

    public void Dispose()
    {
        BeginStop();

        var completion = Completion;
        if (completion.IsCompleted)
        {
            _ = completion.Exception;
            FinalizeResources();
        }
        else
        {
            _ = completion.ContinueWith(
                static (task, state) =>
                {
                    _ = task.Exception;
                    ((BraviaEngine)state!).FinalizeResources();
                },
                this,
                CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default);
        }

        GC.SuppressFinalize(this);
    }

    private void FinalizeResources()
    {
        if (Interlocked.Exchange(ref _resourcesDisposed, 1) != 0)
            return;

        _cts.Dispose();
    }
}
