using System.Security.Cryptography;

using ChurchPresenter.Cloud.Model;
using ChurchPresenter.Cloud.Remote;

namespace ChurchPresenter.App.Tests.Cloud.Engine;

/// <summary>
/// An in-memory stand-in for the hosted project (not the unit under test). It keeps server semantics: compare-and-set commits,
/// a growing change_seq, tombstones, a content-addressed blob store, and a 50 MiB-style size limit (set small in tests).
/// </summary>
internal sealed class FakeCloudServer
{
    private readonly object _gate = new();
    private readonly Dictionary<string, RemoteEntry> _rows = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, byte[]> _blobs = [];
    private readonly HashSet<Guid> _workspaces = [];
    private long _seq;

    public int BlobUploads { get; private set; }

    /// <summary>A blob above this size is refused with InvalidArgument.</summary>
    public long MaxBlobBytes { get; set; } = long.MaxValue;

    /// <summary>Runs once, right before the next commit is judged.</summary>
    public Action? BeforeNextCommit { get; set; }

    /// <summary>When true, the next uploaded blob is evicted at once, so the commit that follows fails with BlobMissing.</summary>
    public bool EvictNextUploadedBlob { get; set; }

    public void AddWorkspace(Guid id) { lock (_gate) _workspaces.Add(id); }

    public void RemoveWorkspace(Guid id) { lock (_gate) _workspaces.Remove(id); }

    public bool HasWorkspace(Guid id) { lock (_gate) return _workspaces.Contains(id); }

    public IReadOnlyList<RemoteEntry> Rows { get { lock (_gate) return _rows.Values.OrderBy(r => r.Path.Value, StringComparer.Ordinal).ToList(); } }

    public bool HasBlob(string sha) { lock (_gate) return _blobs.ContainsKey(sha); }

    public void CorruptBlob(string sha) { lock (_gate) _blobs[sha] = "corrupted bytes"u8.ToArray(); }

    public static string Sha(string text) => Convert.ToHexStringLower(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(text)));

    /// <summary>Writes a row as another device would (blob and commit), for tests that need a server change at a chosen moment.</summary>
    public void PutAsOtherDevice(Guid workspace, string path, string content)
    {
        var sha = Sha(content);
        lock (_gate)
            _blobs[sha] = System.Text.Encoding.UTF8.GetBytes(content);
        var parsed = SyncPath.Parse(path);
        long current;
        lock (_gate)
            current = _rows.TryGetValue(path, out var row) ? row.Revision : 0;
        Commit(workspace, parsed, current, sha, content.Length, false, "other-device");
    }

    public IReadOnlyList<RemoteEntry> ChangesSince(Guid workspace, long cursor, int limit)
    {
        lock (_gate)
            return _workspaces.Contains(workspace)
                ? _rows.Values.Where(r => r.ChangeSeq > cursor).OrderBy(r => r.ChangeSeq).Take(limit).ToList()
                : [];
    }

    public CommitResult Commit(Guid workspace, SyncPath path, long baseRevision, string sha, long size, bool deleted, string device)
    {
        Action? hook;
        lock (_gate)
        {
            hook = BeforeNextCommit;
            BeforeNextCommit = null;
        }

        hook?.Invoke();
        lock (_gate)
        {
            if (!_workspaces.Contains(workspace))
                throw new CloudException(new CloudFailure.Forbidden());

            _rows.TryGetValue(path.Value!, out var row);
            var current = row?.Revision ?? 0;
            if (row is not null && !string.Equals(row.Path.Value, path.Value, StringComparison.Ordinal))
                throw new CloudException(new CloudFailure.InvalidArgument()); // path_case_collision (22023)
            var matches = baseRevision == current || (baseRevision == 0 && row is { Deleted: true });
            if (!matches)
                return new CommitResult(false, current, row?.ChangeSeq ?? 0, row?.Sha256);

            if (!deleted && !_blobs.ContainsKey(sha))
                throw new CloudException(new CloudFailure.BlobMissing());

            var revision = current + 1;
            _rows[path.Value!] = new RemoteEntry(path, sha, deleted ? 0 : size, revision, ++_seq, deleted, device, DateTimeOffset.UnixEpoch);
            return new CommitResult(true, revision, _seq, sha);
        }
    }

    public bool BlobExists(string sha) { lock (_gate) return _blobs.ContainsKey(sha); }

    public void PutBlob(string sha, byte[] bytes)
    {
        lock (_gate)
        {
            if (bytes.Length > MaxBlobBytes)
                throw new CloudException(new CloudFailure.InvalidArgument());

            _blobs[sha] = bytes;
            BlobUploads++;
            if (EvictNextUploadedBlob)
            {
                EvictNextUploadedBlob = false;
                _blobs.Remove(sha);
            }
        }
    }

    public byte[] GetBlob(string sha)
    {
        lock (_gate)
            return _blobs.TryGetValue(sha, out var bytes) ? bytes : throw new CloudException(new CloudFailure.BlobMissing());
    }

    public long LatestSeq { get { lock (_gate) return _seq; } }
}

/// <summary>One machine's view of <see cref="FakeCloudServer"/>: the three remote contracts the engine uses.</summary>
internal sealed class FakeCloudClient(FakeCloudServer server, Guid workspace) : ICloudFileApi, ICloudChangeFeed, ICloudWorkspaceApi
{
    private Func<long, Task>? _onChange;

    public bool IsOffline { get; set; }

    public bool IsSubscribed => _onChange is not null;

    /// <summary>Throws this from <c>SubscribeAsync</c> (a fault that is not a <c>CloudException</c>).</summary>
    public Exception? SubscribeFault { get; set; }

    /// <summary>Throws this when a subscription is disposed.</summary>
    public Exception? DisposeFault { get; set; }

    public int ActiveSubscriptions { get; private set; }

    /// <summary>Delivers a realtime message to this machine's subscriber.</summary>
    public Task EmitChangeAsync() => _onChange?.Invoke(server.LatestSeq) ?? Task.CompletedTask;

    private void Check()
    {
        if (IsOffline)
            throw new CloudException(new CloudFailure.Offline());
    }

    public Task<RemoteChangePage> ListChangesAsync(Guid workspaceId, long sinceCursor, int limit, CancellationToken cancellationToken = default)
    {
        Check();
        var entries = server.ChangesSince(workspaceId, sinceCursor, Math.Clamp(limit, 1, 1000));
        var page = new RemoteChangePage(entries, entries.Count == 0 ? sinceCursor : entries[^1].ChangeSeq, entries.Count == Math.Clamp(limit, 1, 1000));
        return Task.FromResult(page);
    }

    public Task<CommitResult> CommitFileAsync(Guid workspaceId, SyncPath path, long baseRevision, string sha256, long size, bool deleted, string deviceId, CancellationToken cancellationToken = default)
    {
        Check();
        return Task.FromResult(server.Commit(workspaceId, path, baseRevision, sha256, size, deleted, deviceId));
    }

    public Task<bool> BlobExistsAsync(Guid workspaceId, string sha256, CancellationToken cancellationToken = default)
    {
        Check();
        return Task.FromResult(server.BlobExists(sha256));
    }

    public async Task UploadBlobAsync(Guid workspaceId, string sha256, Stream content, CancellationToken cancellationToken = default)
    {
        Check();
        using var buffer = new MemoryStream();
        await content.CopyToAsync(buffer, cancellationToken);
        server.PutBlob(sha256, buffer.ToArray());
    }

    public async Task DownloadBlobAsync(Guid workspaceId, string sha256, Stream destination, CancellationToken cancellationToken = default)
    {
        Check();
        await destination.WriteAsync(server.GetBlob(sha256), cancellationToken);
    }

    public Task<IAsyncDisposable> SubscribeAsync(Guid workspaceId, Func<long, Task> onChange, CancellationToken cancellationToken = default)
    {
        Check();
        if (SubscribeFault is not null)
            throw SubscribeFault;

        _onChange = onChange;
        ActiveSubscriptions++;
        return Task.FromResult<IAsyncDisposable>(new Subscription(() =>
        {
            _onChange = null;
            ActiveSubscriptions--;
            if (DisposeFault is not null)
                throw DisposeFault;
        }));
    }

    public Task<IReadOnlyList<CloudWorkspaceSummary>> ListWorkspacesAsync(CancellationToken cancellationToken = default)
    {
        Check();
        IReadOnlyList<CloudWorkspaceSummary> list = server.HasWorkspace(workspace)
            ? [new CloudWorkspaceSummary(workspace, "Test", CloudRole.Owner, DateTimeOffset.UnixEpoch, 0, 1)]
            : [];
        return Task.FromResult(list);
    }

    private sealed class Subscription(Action onDispose) : IAsyncDisposable
    {
        public ValueTask DisposeAsync()
        {
            onDispose();
            return ValueTask.CompletedTask;
        }
    }

    public Task<CloudWorkspaceSummary> CreateWorkspaceAsync(string name, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task DeleteWorkspaceAsync(Guid workspaceId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task<IReadOnlyList<CloudMember>> ListMembersAsync(Guid workspaceId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task<IReadOnlyList<CloudInvite>> ListInvitesAsync(Guid workspaceId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task<CloudInvite> InviteAsync(Guid workspaceId, string email, CloudRole role, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task RevokeInviteAsync(Guid inviteId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task<CloudWorkspaceSummary> AcceptInviteAsync(string token, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task SetRoleAsync(Guid workspaceId, Guid userId, CloudRole role, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task TransferOwnershipAsync(Guid workspaceId, Guid newOwnerUserId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task RemoveMemberAsync(Guid workspaceId, Guid userId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task LeaveAsync(Guid workspaceId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task RegisterDeviceAsync(Guid workspaceId, string deviceId, string deviceName, CancellationToken cancellationToken = default) => throw new NotSupportedException();
}

/// <summary>A manual clock. Timers fire only when <see cref="Advance"/> moves time past them, so no test waits on real time.</summary>
internal sealed class ManualTimeProvider(DateTimeOffset start) : TimeProvider
{
    private readonly object _gate = new();
    private readonly List<ManualTimer> _timers = [];
    private DateTimeOffset _now = start;

    public override DateTimeOffset GetUtcNow() { lock (_gate) return _now; }

    public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var timer = new ManualTimer(this, callback, state);
        timer.Change(dueTime, period);
        return timer;
    }

    /// <summary>True when a timer is due within <paramref name="span"/> (the 60 second poll is not).</summary>
    public bool HasTimerDueWithin(TimeSpan span)
    {
        lock (_gate)
            return _timers.Any(t => t.Due is { } due && due - _now <= span);
    }

    public void Advance(TimeSpan span)
    {
        List<ManualTimer> fire;
        lock (_gate)
        {
            _now += span;
            fire = _timers.Where(t => t.Due is { } due && due <= _now).ToList();
            foreach (var t in fire)
                t.Due = null;
        }

        foreach (var t in fire)
            t.Fire();
    }

    private sealed class ManualTimer(ManualTimeProvider owner, TimerCallback callback, object? state) : ITimer
    {
        public DateTimeOffset? Due { get; set; }

        public bool Change(TimeSpan dueTime, TimeSpan period)
        {
            lock (owner._gate)
            {
                owner._timers.Remove(this);
                if (dueTime == Timeout.InfiniteTimeSpan)
                {
                    Due = null;
                    return true;
                }

                Due = owner._now + dueTime;
                owner._timers.Add(this);
            }

            return true;
        }

        public void Fire() => callback(state);

        public void Dispose()
        {
            lock (owner._gate)
            {
                owner._timers.Remove(this);
                Due = null;
            }
        }

        public ValueTask DisposeAsync()
        {
            Dispose();
            return ValueTask.CompletedTask;
        }
    }
}
