using System.Text.Json;

using ChurchPresenter.Services.Content;

namespace ChurchPresenter.Cloud.Sync;

/// <summary>
/// File-backed <see cref="ISyncStateStore"/>: <c>&lt;MachineState&gt;/Cloud/&lt;workspaceId&gt;/SyncState.json</c>, written through a sibling
/// temp file and a swap (I63, I134).
/// </summary>
internal sealed class SyncStateStore : ISyncStateStore
{
    private const string FileName = "SyncState.json";

    private static readonly JsonSerializerOptions JsonOptions = CreateOptions();

    private readonly Func<string> _machineStateDirectory;

    public SyncStateStore(IContentDirectoryService directories)
        : this(directories.GetMachineStateDirectory)
    {
    }

    internal SyncStateStore(Func<string> machineStateDirectory) => _machineStateDirectory = machineStateDirectory;

    /// <inheritdoc />
    public async Task<SyncState?> LoadAsync(Guid workspaceId, CancellationToken cancellationToken = default)
    {
        var path = GetStatePath(workspaceId);
        if (!File.Exists(path))
            return null;

        try
        {
            await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 4096, useAsync: true);
            var state = await JsonSerializer.DeserializeAsync<SyncState>(stream, JsonOptions, cancellationToken).ConfigureAwait(false);
            return IsUsable(state, workspaceId) ? state : null;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            return null;
        }
    }

    /// <inheritdoc />
    public async Task SaveAsync(SyncState state, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(state);
        cancellationToken.ThrowIfCancellationRequested();

        var path = GetStatePath(state.WorkspaceId);
        var directory = Path.GetDirectoryName(path)!;
        Directory.CreateDirectory(directory);

        var bytes = JsonSerializer.SerializeToUtf8Bytes(state, JsonOptions);
        var tempPath = Path.Combine(directory, $"{FileName}.{Guid.NewGuid():N}.tmp");
        try
        {
            await File.WriteAllBytesAsync(tempPath, bytes, cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            SwapIntoPlace(tempPath, path);
        }
        catch
        {
            TryDelete(tempPath);
            throw;
        }
    }

    private string GetStatePath(Guid workspaceId) =>
        Path.Combine(_machineStateDirectory(), "Cloud", workspaceId.ToString("D"), FileName);

    private static bool IsUsable(SyncState? state, Guid workspaceId) =>
        state is { Baseline: not null, DeviceId: not null } && state.WorkspaceId == workspaceId;

    private static void SwapIntoPlace(string tempPath, string destinationPath)
    {
        if (File.Exists(destinationPath))
        {
            File.Replace(tempPath, destinationPath, destinationBackupFileName: null, ignoreMetadataErrors: true);
            return;
        }

        File.Move(tempPath, destinationPath);
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The temp file is not the state; a leftover is harmless.
        }
    }

    private static JsonSerializerOptions CreateOptions()
    {
        var options = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            WriteIndented = true,
        };
        options.Converters.Add(new SyncPathJsonConverter());
        return options;
    }
}
