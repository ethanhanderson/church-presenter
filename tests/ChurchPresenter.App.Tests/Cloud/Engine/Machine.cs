using ChurchPresenter.Cloud.Model;
using ChurchPresenter.Cloud.Sync;
using ChurchPresenter.Cloud.Workspaces;
using ChurchPresenter.Models.Content;
using ChurchPresenter.Services.Content;

using Microsoft.Extensions.Logging.Abstractions;

namespace ChurchPresenter.App.Tests.Cloud.Engine;

/// <summary>One PC: a real temp content root, a real state store, scanner, and conflict writer, and one engine over the fake server.</summary>
internal sealed class Machine : IAsyncDisposable
{
    private readonly string _temp;

    public Machine(FakeCloudServer server, Guid workspace, string name, ManualTimeProvider? time = null, ILocalSnapshotScanner? scanner = null, IConflictCopyWriter? conflictWriter = null)
    {
        _temp = Path.Combine(Path.GetTempPath(), "cp-engine-" + Guid.NewGuid().ToString("N"));
        Root = Path.Combine(_temp, "content");
        MachineState = Path.Combine(_temp, "appdata", "MachineState");
        Directory.CreateDirectory(Root);
        Workspace = workspace;
        Time = time ?? new ManualTimeProvider(new DateTimeOffset(2026, 11, 14, 9, 0, 0, TimeSpan.Zero));
        Client = new FakeCloudClient(server, workspace);
        Bus = new ContentChangeBus(NullLogger<ContentChangeBus>.Instance);
        Bus.Changed += (_, e) => Events.Add(e);
        Bindings = new RecordingBindingStore();
        Store = new SyncStateStore(() => MachineState);
        Engine = new WorkspaceSyncEngine(Client, Client, Client, scanner ?? new LocalSnapshotScanner(), Store, conflictWriter ?? new ConflictCopyWriter(), Bus, Bindings, Time, null, name);
        Binding = new CloudWorkspaceBinding(Root, workspace, "Test", Time.GetUtcNow());
    }

    public string Root { get; }

    public string MachineState { get; }

    public Guid Workspace { get; }

    public ManualTimeProvider Time { get; }

    public FakeCloudClient Client { get; }

    public ContentChangeBus Bus { get; }

    public List<ContentChangeEvent> Events { get; } = [];

    public RecordingBindingStore Bindings { get; }

    public SyncStateStore Store { get; }

    public WorkspaceSyncEngine Engine { get; }

    public CloudWorkspaceBinding Binding { get; }

    public string Full(string relative) => Path.Combine(Root, relative.Replace('/', Path.DirectorySeparatorChar));

    public void Write(string relative, string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Full(relative))!);
        File.WriteAllText(Full(relative), content);
    }

    public string Read(string relative) => File.ReadAllText(Full(relative));

    public bool Exists(string relative) => File.Exists(Full(relative));

    public void Delete(string relative) => File.Delete(Full(relative));

    /// <summary>Every file under the root (forward slashes), without <c>.cloud-trash</c>.</summary>
    public IReadOnlyList<string> Files() =>
        Directory.EnumerateFiles(Root, "*", SearchOption.AllDirectories)
            .Select(f => Path.GetRelativePath(Root, f).Replace('\\', '/'))
            .Where(f => !f.StartsWith(".cloud-trash/", StringComparison.Ordinal))
            .OrderBy(f => f, StringComparer.Ordinal)
            .ToList();

    public Task StartAsync() => Engine.StartAsync(Binding);

    public Task<SyncState?> LoadStateAsync() => Store.LoadAsync(Workspace);

    public async ValueTask DisposeAsync()
    {
        await Engine.StopAsync();
        try
        {
            Directory.Delete(_temp, recursive: true);
        }
        catch (IOException)
        {
            // A temp folder left behind is harmless.
        }
    }
}

/// <summary>A stand-in for the workspace service's binding store.</summary>
internal sealed class RecordingBindingStore : ICloudBindingStore
{
    public List<CloudWorkspaceBinding> Removed { get; } = [];

    public Task RemoveAsync(CloudWorkspaceBinding binding, CancellationToken cancellationToken = default)
    {
        Removed.Add(binding);
        return Task.CompletedTask;
    }
}

/// <summary>The real scanner, plus a hook that runs after each scan (to edit a file "between scan and apply").</summary>
internal sealed class HookedScanner(LocalSnapshotScanner inner) : ILocalSnapshotScanner
{
    public Action? AfterScan { get; set; }

    public async Task<IReadOnlyDictionary<SyncPath, FileStamp>> ScanAsync(string contentRoot, CancellationToken cancellationToken = default)
    {
        var result = await inner.ScanAsync(contentRoot, cancellationToken);
        AfterScan?.Invoke();
        return result;
    }
}

/// <summary>The real conflict copy writer, plus a hook that runs after each copy (to edit a file "between the copy and the replace").</summary>
internal sealed class HookedConflictWriter(ConflictCopyWriter inner) : IConflictCopyWriter
{
    public Action? AfterCopy { get; set; }

    public async Task<SyncPath> WriteConflictCopyAsync(string contentRoot, SyncItemKey item, string device, DateTimeOffset at, CancellationToken cancellationToken = default)
    {
        var copy = await inner.WriteConflictCopyAsync(contentRoot, item, device, at, cancellationToken);
        AfterCopy?.Invoke();
        return copy;
    }
}
