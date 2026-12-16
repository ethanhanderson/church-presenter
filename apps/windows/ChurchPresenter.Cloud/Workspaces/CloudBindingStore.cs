using System.Text.Json;

using ChurchPresenter.Cloud.Sync;
using ChurchPresenter.Services.Content;

namespace ChurchPresenter.Cloud.Workspaces;

/// <summary>One content root the user has used on this PC, with the name the switcher shows.</summary>
public sealed record KnownLocalRoot(string ContentRootPath, string Name);

/// <summary>
/// Stores the <see cref="CloudWorkspaceBinding"/> list and the known local content roots in <c>&lt;MachineState&gt;/Cloud/Bindings.json</c>,
/// one entry for each content root path.
/// </summary>
/// <remarks>
/// Ensures: the file is written through a sibling temp file and a swap (I63); the path key is compared without case; a damaged file reads
/// as empty, never thrown; an old file that is a bare binding array still loads; the file stays out of the content root (I50, I134) and holds
/// no token (I136). Gap: C713.
/// </remarks>
public sealed class CloudBindingStore : ICloudBindingStore
{
    private const string FileName = "Bindings.json";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
    };

    private readonly Func<string> _machineStateDirectory;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public CloudBindingStore(IContentDirectoryService directories)
        : this(directories.GetMachineStateDirectory)
    {
    }

    internal CloudBindingStore(Func<string> machineStateDirectory) => _machineStateDirectory = machineStateDirectory;

    /// <summary>Returns the binding of one content root, or null.</summary>
    public async Task<CloudWorkspaceBinding?> GetAsync(string contentRoot, CancellationToken cancellationToken = default)
    {
        var all = await ListAsync(cancellationToken).ConfigureAwait(false);
        return all.FirstOrDefault(b => SamePath(b.ContentRootPath, contentRoot));
    }

    /// <summary>Returns every binding on this machine.</summary>
    public async Task<IReadOnlyList<CloudWorkspaceBinding>> ListAsync(CancellationToken cancellationToken = default) =>
        (await ReadLockedAsync(cancellationToken).ConfigureAwait(false)).Bindings;

    /// <summary>Returns the remembered local content roots (plain and bound).</summary>
    public async Task<IReadOnlyList<KnownLocalRoot>> ListKnownRootsAsync(CancellationToken cancellationToken = default) =>
        (await ReadLockedAsync(cancellationToken).ConfigureAwait(false)).KnownRoots;

    /// <summary>Adds or replaces the binding of its content root.</summary>
    public Task SaveAsync(CloudWorkspaceBinding binding, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(binding);
        var stored = binding with { ContentRootPath = Normalize(binding.ContentRootPath) };
        return ChangeAsync(
            file =>
            {
                file.Bindings.RemoveAll(b => SamePath(b.ContentRootPath, stored.ContentRootPath));
                file.Bindings.Add(stored);
            },
            cancellationToken);
    }

    /// <summary>Removes the binding of one content root. Ensures: a missing binding is not an error; the known root stays.</summary>
    public Task RemoveAsync(string contentRoot, CancellationToken cancellationToken = default) =>
        ChangeAsync(file => file.Bindings.RemoveAll(b => SamePath(b.ContentRootPath, contentRoot)), cancellationToken);

    /// <inheritdoc />
    public Task RemoveAsync(CloudWorkspaceBinding binding, CancellationToken cancellationToken = default) =>
        RemoveAsync(binding.ContentRootPath, cancellationToken);

    /// <summary>Remembers a local content root. Ensures: an existing entry keeps its place and gets the new name.</summary>
    public Task RememberRootAsync(string contentRoot, string name, CancellationToken cancellationToken = default)
    {
        var path = Normalize(contentRoot);
        return ChangeAsync(
            file =>
            {
                var index = file.KnownRoots.FindIndex(r => SamePath(r.ContentRootPath, path));
                var entry = new KnownLocalRoot(path, name);
                if (index < 0)
                    file.KnownRoots.Add(entry);
                else
                    file.KnownRoots[index] = entry;
            },
            cancellationToken);
    }

    /// <summary>Forgets a remembered root. Ensures: a missing entry is not an error; no file is touched.</summary>
    public Task ForgetRootAsync(string contentRoot, CancellationToken cancellationToken = default) =>
        ChangeAsync(file => file.KnownRoots.RemoveAll(r => SamePath(r.ContentRootPath, contentRoot)), cancellationToken);

    internal static string Normalize(string path) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));

    internal static bool SamePath(string left, string right) =>
        string.Equals(Normalize(left), Normalize(right), StringComparison.OrdinalIgnoreCase);

    private string FilePath => Path.Combine(_machineStateDirectory(), "Cloud", FileName);

    private async Task<StoreFile> ReadLockedAsync(CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await ReadAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task ChangeAsync(Action<StoreFile> change, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var file = await ReadAsync(cancellationToken).ConfigureAwait(false);
            if (file.Damaged)
                KeepDamagedFile();
            change(file);
            await WriteAsync(file, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<StoreFile> ReadAsync(CancellationToken cancellationToken)
    {
        var path = FilePath;
        if (!File.Exists(path))
            return new StoreFile();

        try
        {
            await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 4096, useAsync: true);
            using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken).ConfigureAwait(false);
            return Parse(document.RootElement);
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException or ArgumentException or InvalidOperationException)
        {
            // A damaged file reads as empty. A transient IOException is not caught: it must not look like "no bindings" (a write would wipe them).
            return new StoreFile { Damaged = true };
        }
    }

    private void KeepDamagedFile()
    {
        var path = FilePath;
        File.Move(path, $"{path}.bad-{DateTimeOffset.UtcNow:yyyyMMddHHmmssfff}");
    }

    /// <summary>True when the two folders are the same or one holds the other. Ensures: compares full paths without case, on whole segments.</summary>
    internal static bool Overlaps(string left, string right)
    {
        var a = Normalize(left) + Path.DirectorySeparatorChar;
        var b = Normalize(right) + Path.DirectorySeparatorChar;
        return a.StartsWith(b, StringComparison.OrdinalIgnoreCase) || b.StartsWith(a, StringComparison.OrdinalIgnoreCase);
    }

    private static StoreFile Parse(JsonElement root)
    {
        var file = root.ValueKind == JsonValueKind.Array
            ? new StoreFile { Bindings = root.Deserialize<List<CloudWorkspaceBinding>>(JsonOptions) ?? [] }
            : root.Deserialize<StoreFile>(JsonOptions) ?? new StoreFile();
        file.Bindings = file.Bindings?.Where(b => b is { ContentRootPath: not null, WorkspaceName: not null }).ToList() ?? [];
        file.KnownRoots = file.KnownRoots?.Where(r => r is { ContentRootPath: not null, Name: not null }).ToList() ?? [];
        return file;
    }

    private async Task WriteAsync(StoreFile file, CancellationToken cancellationToken)
    {
        var path = FilePath;
        var directory = Path.GetDirectoryName(path)!;
        Directory.CreateDirectory(directory);

        var tempPath = Path.Combine(directory, $"{FileName}.{Guid.NewGuid():N}.tmp");
        try
        {
            await File.WriteAllBytesAsync(tempPath, JsonSerializer.SerializeToUtf8Bytes(file, JsonOptions), cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            if (File.Exists(path))
                File.Replace(tempPath, path, destinationBackupFileName: null, ignoreMetadataErrors: true);
            else
                File.Move(tempPath, path);
        }
        catch
        {
            TryDelete(tempPath);
            throw;
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A leftover temp file is not the binding list.
        }
    }

    private sealed class StoreFile
    {
        [System.Text.Json.Serialization.JsonIgnore]
        public bool Damaged { get; init; }

        public List<CloudWorkspaceBinding> Bindings { get; set; } = [];

        public List<KnownLocalRoot> KnownRoots { get; set; } = [];
    }
}
