using System.Threading.Channels;

using ChurchPresenter.Cloud.Model;
using ChurchPresenter.Cloud.Remote;
using ChurchPresenter.Cloud.Sync.Engine;
using ChurchPresenter.Cloud.Workspaces;
using ChurchPresenter.Services.Content;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace ChurchPresenter.Cloud.Sync;

/// <summary>
/// The sync engine (I138 to I141). One round at a time (a one-slot gate); the only background work is the single loop that
/// <see cref="StartAsync"/> starts and <see cref="StopAsync"/> ends. The loop waits for a feed message (debounced) or the 60 second poll.
/// </summary>
/// <remarks>
/// Content watcher: the engine does not use <c>IContentWriteSuppressor</c>. A download must reach the root watcher so the catalog refreshes,
/// and the engine never starts a round from the watcher, so its own writes cannot loop: after a download the baseline equals the disk hash, so
/// the next plan holds no action for that path.
/// </remarks>
internal sealed class WorkspaceSyncEngine : IWorkspaceSyncEngine
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan MaxBackoff = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan RetryInterval = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan Debounce = TimeSpan.FromMilliseconds(500);
    private static readonly TimeSpan LocalDebounce = TimeSpan.FromSeconds(2);
    private const int MaxPasses = 3;

    private readonly ICloudFileApi _files;
    private readonly ICloudWorkspaceApi _workspaces;
    private readonly ICloudChangeFeed _feed;
    private readonly ILocalSnapshotScanner _scanner;
    private readonly ISyncStateStore _stateStore;
    private readonly IConflictCopyWriter _conflictWriter;
    private readonly IContentChangeBus _bus;
    private readonly ICloudBindingStore _bindings;
    private readonly TimeProvider _time;
    private readonly ILogger _log;
    private readonly string _deviceName;

    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly SemaphoreSlim _lifecycle = new(1, 1);
    private readonly Channel<bool> _triggers = Channel.CreateBounded<bool>(new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropWrite });

    private volatile SyncStatus _status = new SyncStatus.LocalOnly();
    private volatile IReadOnlyList<SyncConflict> _conflicts = [];
    private volatile IReadOnlyList<SyncPath> _unableToSync = [];
    private Dictionary<SyncPath, string> _unable = [];
    private CloudWorkspaceBinding? _binding;
    private SyncState? _state;
    private RoundContext? _context;
    private CancellationTokenSource? _runCts;
    private Task? _loop;
    private IAsyncDisposable? _subscription;
    private DateTimeOffset? _lastSyncAt;
    private int _offlineAttempts;
    private bool _retryPending;
    private int _roundsCompleted;
    private int _localTrigger;
    private int _localTriggerCount;

    public WorkspaceSyncEngine(
        ICloudFileApi files,
        ICloudWorkspaceApi workspaces,
        ICloudChangeFeed feed,
        ILocalSnapshotScanner scanner,
        ISyncStateStore stateStore,
        IConflictCopyWriter conflictWriter,
        IContentChangeBus bus,
        ICloudBindingStore bindings,
        TimeProvider? time = null,
        ILogger<WorkspaceSyncEngine>? log = null,
        string? deviceName = null)
    {
        _files = files;
        _workspaces = workspaces;
        _feed = feed;
        _scanner = scanner;
        _stateStore = stateStore;
        _conflictWriter = conflictWriter;
        _bus = bus;
        _bindings = bindings;
        _time = time ?? TimeProvider.System;
        _log = log ?? NullLogger<WorkspaceSyncEngine>.Instance;
        _deviceName = string.IsNullOrWhiteSpace(deviceName) ? Environment.MachineName : deviceName;
    }

    /// <inheritdoc />
    public event EventHandler? StatusChanged;

    /// <inheritdoc />
    public SyncStatus Status => _status;

    /// <inheritdoc />
    public IReadOnlyList<SyncConflict> Conflicts => _conflicts;

    /// <summary>Paths the cloud refuses (too large). Skipped every round until the file's sha256 changes. Not on the public interface (frozen).</summary>
    public IReadOnlyList<SyncPath> UnableToSync => _unableToSync;

    /// <summary>How many local edits (content change events) started a debounce. For tests.</summary>
    internal int LocalTriggerCount => Volatile.Read(ref _localTriggerCount);

    /// <summary>How many rounds ran to the end. For tests.</summary>
    internal int RoundsCompleted => Volatile.Read(ref _roundsCompleted);

    /// <inheritdoc />
    public async Task StartAsync(CloudWorkspaceBinding binding, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(binding);
        if (!Directory.Exists(binding.ContentRootPath))
            throw new DirectoryNotFoundException("The content root does not exist.");

        await _lifecycle.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await StartCoreAsync(binding, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _lifecycle.Release();
        }
    }

    private async Task StartCoreAsync(CloudWorkspaceBinding binding, CancellationToken cancellationToken)
    {
        await StopCoreAsync().ConfigureAwait(false);
        var run = new CancellationTokenSource();
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var state = await _stateStore.LoadAsync(binding.WorkspaceId, cancellationToken).ConfigureAwait(false) ?? NewState(binding);
            Attach(binding, state, run);
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, run.Token);
            await RunRoundsAsync(linked.Token).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }

        await EnsureSubscribedAsync(run.Token).ConfigureAwait(false);
        if (_runCts == run)
            _loop = Task.Run(() => LoopAsync(run.Token), CancellationToken.None); // I138: the single background loop (feed trigger and 60 s poll), ended by StopAsync.
    }

    /// <inheritdoc />
    public async Task StopAsync()
    {
        await _lifecycle.WaitAsync().ConfigureAwait(false);
        try
        {
            await StopCoreAsync().ConfigureAwait(false);
        }
        finally
        {
            _lifecycle.Release();
        }
    }

    private async Task StopCoreAsync()
    {
        var run = _runCts;
        _runCts = null;
        if (run is not null)
            await run.CancelAsync().ConfigureAwait(false);

        await AwaitLoopAsync().ConfigureAwait(false);
        _bus.Changed -= OnContentChanged;
        await DisposeSubscriptionAsync().ConfigureAwait(false);

        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (_state is not null && _binding is not null)
                await _stateStore.SaveAsync(_state, CancellationToken.None).ConfigureAwait(false);

            _binding = null;
            _state = null;
            _context = null;
        }
        finally
        {
            _gate.Release();
        }

        run?.Dispose();
        SetStatus(new SyncStatus.LocalOnly());
    }

    /// <inheritdoc />
    public Task SyncNowAsync(CancellationToken cancellationToken = default) =>
        RunLockedAsync(cancellationToken, RunRoundsAsync);

    /// <inheritdoc />
    public async Task PauseAsync(PauseDuration duration, DateTimeOffset now)
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (_state is null)
                throw new InvalidOperationException("The engine is not started.");

            var until = PauseUntil(duration, now);
            _state = _state with { PausedUntil = until };
            await _stateStore.SaveAsync(_state, CancellationToken.None).ConfigureAwait(false);
            SetStatus(new SyncStatus.Paused(until));
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <inheritdoc />
    public Task ResumeAsync() => RunLockedAsync(CancellationToken.None, async ct =>
    {
        if (_state is null)
            return;

        _state = _state with { PausedUntil = null };
        await _stateStore.SaveAsync(_state, ct).ConfigureAwait(false);
        await RunRoundsAsync(ct).ConfigureAwait(false);
    });

    /// <inheritdoc />
    public async Task DismissConflictAsync(SyncItemKey item)
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            _conflicts = _conflicts.Where(c => !c.Item.Equals(item)).ToArray();
        }
        finally
        {
            _gate.Release();
        }
    }

    private static SyncState NewState(CloudWorkspaceBinding binding) =>
        new(binding.WorkspaceId, Guid.NewGuid().ToString("N"), 0, new Dictionary<SyncPath, BaseEntry>(), null);

    private void Attach(CloudWorkspaceBinding binding, SyncState state, CancellationTokenSource run)
    {
        _binding = binding;
        _state = state;
        _context = new RoundContext(Path.GetFullPath(binding.ContentRootPath), binding.WorkspaceId, state.DeviceId, _deviceName, _time);
        _runCts = run;
        _bus.Changed -= OnContentChanged;
        _bus.Changed += OnContentChanged;
        _unable = [];
        _unableToSync = [];
        _conflicts = [];
        _offlineAttempts = 0;
        _retryPending = false;
        SetStatus(state.PausedUntil is { } until && until > _time.GetUtcNow() ? new SyncStatus.Paused(until) : new SyncStatus.Idle(null));
    }

    private DateTimeOffset PauseUntil(PauseDuration duration, DateTimeOffset now)
    {
        switch (duration)
        {
            case PauseDuration.OneHour:
                return now.AddHours(1);
            case PauseDuration.TwentyFourHours:
                return now.AddHours(24);
            default:
                var zone = _time.LocalTimeZone;
                var nextMidnight = TimeZoneInfo.ConvertTime(now, zone).Date.AddDays(1);
                return new DateTimeOffset(nextMidnight, zone.GetUtcOffset(nextMidnight));
        }
    }

    private void SetStatus(SyncStatus status)
    {
        _status = status;
        StatusChanged?.Invoke(this, EventArgs.Empty);
    }

    // ---- The loop (I138) ----

    private async Task LoopAsync(CancellationToken cancellationToken)
    {
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                var triggered = await WaitForTriggerAsync(NextDelay(), cancellationToken).ConfigureAwait(false);
                if (triggered)
                {
                    var debounce = Interlocked.Exchange(ref _localTrigger, 0) == 1 ? LocalDebounce : Debounce;
                    await Task.Delay(debounce, _time, cancellationToken).ConfigureAwait(false);
                    while (_triggers.Reader.TryRead(out _))
                    {
                    }
                }

                await RunIterationAsync(cancellationToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            // StopAsync, or a vanished workspace, ended the loop.
        }
    }

    private async Task RunIterationAsync(CancellationToken cancellationToken)
    {
        try
        {
            await SyncNowAsync(cancellationToken).ConfigureAwait(false);
            await EnsureSubscribedAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _log.LogError(ex, "A sync loop step failed.");
            await Task.Delay(RetryInterval, _time, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task<bool> WaitForTriggerAsync(TimeSpan delay, CancellationToken cancellationToken)
    {
        using var wait = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var timer = Task.Delay(delay, _time, wait.Token);
        var signal = _triggers.Reader.WaitToReadAsync(wait.Token).AsTask();
        var first = await Task.WhenAny(timer, signal).ConfigureAwait(false);
        await wait.CancelAsync().ConfigureAwait(false);
        await Task.WhenAll(timer, signal).ContinueWith(_ => { }, CancellationToken.None).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        return first == signal && signal.IsCompletedSuccessfully && signal.Result;
    }

    private TimeSpan NextDelay()
    {
        var now = _time.GetUtcNow();
        if (_state?.PausedUntil is { } until && until > now)
            return TimeSpan.FromTicks(Math.Min(PollInterval.Ticks, (until - now).Ticks));
        if (_offlineAttempts > 0)
            return TimeSpan.FromTicks(Math.Min(MaxBackoff.Ticks, TimeSpan.FromSeconds(Math.Pow(2, Math.Min(_offlineAttempts, 6))).Ticks));

        return _retryPending ? RetryInterval : PollInterval;
    }

    /// <summary>A local edit (the root watcher publishes it on the bus): schedule a round after a 2 s debounce that coalesces bursts.</summary>
    private void OnContentChanged(object? sender, ChurchPresenter.Models.Content.ContentChangeEvent change)
    {
        var context = _context;
        if (context is null || !LocalTrigger.IsRelevant(change, context.Root))
            return;

        Interlocked.Increment(ref _localTriggerCount);
        Volatile.Write(ref _localTrigger, 1);
        _triggers.Writer.TryWrite(true);
    }

    private Task OnFeedChangeAsync(long changeSeq)
    {
        _triggers.Writer.TryWrite(true);
        return Task.CompletedTask;
    }

    private async Task EnsureSubscribedAsync(CancellationToken cancellationToken)
    {
        var binding = _binding;
        if (_subscription is not null || binding is null)
            return;

        try
        {
            _subscription = await _feed.SubscribeAsync(binding.WorkspaceId, OnFeedChangeAsync, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // The poll still runs; the subscription is tried again after the next round.
            _log.LogDebug(ex, "The change feed is not available now.");
        }
    }

    private async Task DisposeSubscriptionAsync()
    {
        var subscription = _subscription;
        _subscription = null;
        if (subscription is null)
            return;

        try
        {
            await subscription.DisposeAsync().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            // The subscription is gone either way; a feed fault never stops StopAsync.
            _log.LogDebug(ex, "Disposing the change feed subscription failed.");
        }
    }

    private async Task AwaitLoopAsync()
    {
        var loop = _loop;
        _loop = null;
        if (loop is not null)
            await loop.ConfigureAwait(false);
    }

    // ---- Rounds ----

    private async Task RunLockedAsync(CancellationToken cancellationToken, Func<CancellationToken, Task> body)
    {
        var run = _runCts;
        if (run is null)
            return; // stopped, vanished, or not started: nothing to run, and no uncancellable round

        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, run.Token);
        await _gate.WaitAsync(linked.Token).ConfigureAwait(false);
        try
        {
            await body(linked.Token).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task RunRoundsAsync(CancellationToken cancellationToken)
    {
        if (_binding is null)
            return;

        try
        {
            if (!await IsPausedAsync().ConfigureAwait(false))
                await RunPassesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (WorkspaceVanishedException)
        {
            await VanishAsync().ConfigureAwait(false);
        }
        catch (CloudException ex)
        {
            await OnCloudFailureAsync(ex, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _log.LogError(ex, "A content folder could not be read.");
            SetStatus(new SyncStatus.Failed(SyncMessages.ScanFailed));
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "The sync round failed.");
            SetStatus(new SyncStatus.Failed(SyncMessages.Unexpected));
        }

        Interlocked.Increment(ref _roundsCompleted);
    }

    /// <summary>Reports Paused while the pause lasts; clears an expired pause.</summary>
    private async Task<bool> IsPausedAsync()
    {
        if (_state?.PausedUntil is not { } until)
            return false;

        if (_time.GetUtcNow() < until)
        {
            SetStatus(new SyncStatus.Paused(until));
            return true;
        }

        _state = _state with { PausedUntil = null };
        await _stateStore.SaveAsync(_state, CancellationToken.None).ConfigureAwait(false);
        return false;
    }

    private async Task RunPassesAsync(CancellationToken cancellationToken)
    {
        for (var pass = 0; pass < MaxPasses; pass++)
        {
            var result = await RunPassAsync(cancellationToken).ConfigureAwait(false);
            if (!result.State.NeedsRetry || result.State.Failures.Count > 0)
                return;
        }
    }

    private async Task<RoundResult> RunPassAsync(CancellationToken cancellationToken)
    {
        var context = _context!;
        var round = new SyncRound(context, _files, _scanner, _conflictWriter, WorkspaceExistsAsync);
        RoundResult result;
        try
        {
            result = await round.RunAsync(_state!, _unable, SetStatus, cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            await KeepProgressAsync(round.Partial, context).ConfigureAwait(false);
            throw;
        }

        var done = result.State;

        _unable = done.UnableToSync;
        _unableToSync = done.UnableToSync.Keys.ToArray();
        _state = _state! with { Baseline = done.Baseline, Cursor = result.Cursor };
        await _stateStore.SaveAsync(_state, CancellationToken.None).ConfigureAwait(false);

        var now = _time.GetUtcNow();
        ChangePublisher.Publish(_bus, context.Root, done.Touched, now);
        if (done.Conflicts.Count > 0)
            _conflicts = [.. _conflicts, .. done.Conflicts];

        _retryPending = done.NeedsRetry;
        _offlineAttempts = 0;
        _lastSyncAt = now;
        SetStatus(done.Failures.Count > 0 ? new SyncStatus.Failed(Summarize(done.Failures)) : new SyncStatus.Idle(now));
        return result;
    }

    /// <summary>An interrupted pass (offline, cancel, fault) keeps the baseline of every action that already succeeded; the cursor is held.</summary>
    private async Task KeepProgressAsync(RoundState? partial, RoundContext context)
    {
        if (partial is null || _state is null)
            return;

        _unable = partial.UnableToSync;
        _unableToSync = partial.UnableToSync.Keys.ToArray();
        _state = _state with { Baseline = partial.Baseline };
        await _stateStore.SaveAsync(_state, CancellationToken.None).ConfigureAwait(false);
        ChangePublisher.Publish(_bus, context.Root, partial.Touched, _time.GetUtcNow());
        if (partial.Conflicts.Count > 0)
            _conflicts = [.. _conflicts, .. partial.Conflicts];
    }

    private static string Summarize(IReadOnlyList<string> failures) =>
        failures.Count == 1 ? failures[0] : $"{failures[0]} ({failures.Count - 1} more problems.)";

    private async Task<bool> WorkspaceExistsAsync(CancellationToken cancellationToken)
    {
        var id = _binding!.WorkspaceId;
        var list = await _workspaces.ListWorkspacesAsync(cancellationToken).ConfigureAwait(false);
        return list.Any(w => w.Id == id);
    }

    private async Task OnCloudFailureAsync(CloudException ex, CancellationToken cancellationToken)
    {
        switch (ex.Failure)
        {
            case CloudFailure.Offline:
                _offlineAttempts++;
                SetStatus(new SyncStatus.Offline(_lastSyncAt));
                break;
            case CloudFailure.NotSignedIn:
                SetStatus(new SyncStatus.SignedOut());
                break;
            case CloudFailure.Forbidden or CloudFailure.StateConflict:
                await CheckVanishedAsync(cancellationToken).ConfigureAwait(false);
                break;
            default:
                SetStatus(new SyncStatus.Failed(SyncMessages.Refused));
                break;
        }
    }

    private async Task CheckVanishedAsync(CancellationToken cancellationToken)
    {
        try
        {
            if (await WorkspaceExistsAsync(cancellationToken).ConfigureAwait(false))
                SetStatus(new SyncStatus.Failed(SyncMessages.Refused));
            else
                await VanishAsync().ConfigureAwait(false);
        }
        catch (CloudException ex) when (ex.Failure is CloudFailure.Offline)
        {
            _offlineAttempts++;
            SetStatus(new SyncStatus.Offline(_lastSyncAt));
        }
        catch (CloudException)
        {
            SetStatus(new SyncStatus.Failed(SyncMessages.Refused));
        }
    }

    /// <summary>The workspace is gone: stop, remove the binding, keep every local file (I141). Runs inside the round gate.</summary>
    private async Task VanishAsync()
    {
        var binding = _binding;
        var run = _runCts;
        _runCts = null;
        _binding = null;
        _state = null;
        _context = null;
        if (run is not null)
            await run.CancelAsync().ConfigureAwait(false);

        _bus.Changed -= OnContentChanged;
        await DisposeSubscriptionAsync().ConfigureAwait(false);
        if (binding is not null)
            await _bindings.RemoveAsync(binding, CancellationToken.None).ConfigureAwait(false);

        SetStatus(new SyncStatus.LocalOnly());
    }
}
