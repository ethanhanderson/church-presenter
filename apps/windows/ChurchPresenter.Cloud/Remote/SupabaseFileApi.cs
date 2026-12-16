using System.Security.Cryptography;
using System.Text.Json;
using ChurchPresenter.Cloud.Model;
using ChurchPresenter.Cloud.Remote.SupabaseSupport;
using Supabase.Storage.Exceptions;

namespace ChurchPresenter.Cloud.Remote;

/// <summary>
/// Supabase implementation of <see cref="ICloudFileApi"/>: RPCs <c>cloud.list_changes</c> and <c>cloud.commit_file</c> through the SDK,
/// blobs in bucket <c>workspace-blobs</c> through SDK Storage. Not in DI.
/// </summary>
public sealed class SupabaseFileApi : ICloudFileApi
{
    private const string Bucket = "workspace-blobs";

    private readonly global::Supabase.Client _client;

    public SupabaseFileApi(global::Supabase.Client client) => _client = client;

    public async Task<RemoteChangePage> ListChangesAsync(Guid workspaceId, long sinceCursor, int limit, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(sinceCursor);
        var effective = Math.Clamp(limit, 1, 1000);
        var args = new Dictionary<string, object>
        {
            ["p_workspace"] = workspaceId.ToString(),
            ["p_since"] = sinceCursor,
            ["p_limit"] = effective,
        };
        var json = await CloudRpc.CallAsync(_client, "list_changes", args, cancellationToken).ConfigureAwait(false);
        var entries = json.ValueKind == JsonValueKind.Array ? json.EnumerateArray().Select(ReadEntry).ToList() : [];
        var next = entries.Count == 0 ? sinceCursor : entries[^1].ChangeSeq;
        return new RemoteChangePage(entries, next, entries.Count == effective);
    }

    public async Task<CommitResult> CommitFileAsync(
        Guid workspaceId, SyncPath path, long baseRevision, string sha256, long size, bool deleted, string deviceId, CancellationToken cancellationToken = default)
    {
        RequirePath(path);
        var args = new Dictionary<string, object>
        {
            ["p_workspace"] = workspaceId.ToString(),
            ["p_path"] = path.Value!,
            ["p_base_revision"] = baseRevision,
            ["p_sha256"] = sha256,
            ["p_size"] = size,
            ["p_deleted"] = deleted,
            ["p_device"] = deviceId,
        };
        var json = await CloudRpc.CallAsync(_client, "commit_file", args, cancellationToken).ConfigureAwait(false);
        var row = json.ValueKind == JsonValueKind.Array && json.GetArrayLength() > 0 ? json[0] : json;
        return ReadCommit(row);
    }

    public async Task<bool> BlobExistsAsync(Guid workspaceId, string sha256, CancellationToken cancellationToken = default)
    {
        await CloudSession.RequireAsync(_client, cancellationToken).ConfigureAwait(false);
        var options = new global::Supabase.Storage.SearchOptions { Search = sha256, Limit = 5 };
        var files = await CloudErrorMapper.GuardAsync(
            () => _client.Storage.From(Bucket).List(workspaceId.ToString(), options), cancellationToken).ConfigureAwait(false);
        return files?.Any(f => string.Equals(f.Name, sha256, StringComparison.Ordinal)) ?? false;
    }

    public async Task UploadBlobAsync(Guid workspaceId, string sha256, Stream content, CancellationToken cancellationToken = default)
    {
        var bytes = await CloudErrorMapper.GuardAsync(() => ReadAllAsync(content, cancellationToken), cancellationToken).ConfigureAwait(false);
        await CloudSession.RequireAsync(_client, cancellationToken).ConfigureAwait(false);
        if (!string.Equals(Convert.ToHexStringLower(SHA256.HashData(bytes)), sha256, StringComparison.Ordinal))
            throw new ArgumentException("The content does not hash to the given sha256.", nameof(content));

        var options = new global::Supabase.Storage.FileOptions { Upsert = false, ContentType = "application/octet-stream" };
        await CloudErrorMapper.GuardAsync(
            () => UploadIgnoringDuplicateAsync(bytes, $"{workspaceId}/{sha256}", options, cancellationToken),
            cancellationToken).ConfigureAwait(false);
    }

    private async Task UploadIgnoringDuplicateAsync(byte[] bytes, string objectName, global::Supabase.Storage.FileOptions options, CancellationToken cancellationToken)
    {
        try
        {
            await _client.Storage.From(Bucket).Upload(bytes, objectName, options, null, false, cancellationToken).ConfigureAwait(false);
        }
        catch (SupabaseStorageException storage) when (CloudErrorMapper.IsStorageDuplicate(storage))
        {
            // Objects are content-addressed and immutable: an existing object is the same bytes.
        }
    }

    public async Task DownloadBlobAsync(Guid workspaceId, string sha256, Stream destination, CancellationToken cancellationToken = default)
    {
        await BlobDownloader.DownloadAsync(_client, Bucket, $"{workspaceId}/{sha256}", destination, cancellationToken).ConfigureAwait(false);
    }

    private static void RequirePath(SyncPath path)
    {
        if (!path.IsValid)
            throw new ArgumentException("The path is default (invalid).", nameof(path));
    }

    private static async Task<byte[]> ReadAllAsync(Stream content, CancellationToken cancellationToken)
    {
        if (content.CanSeek && content.Length - content.Position > CloudLimits.MaxBlobBytes)
            throw new CloudException(new CloudFailure.InvalidArgument());

        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int read;
        while ((read = await content.ReadAsync(chunk, cancellationToken).ConfigureAwait(false)) > 0)
        {
            if (buffer.Length + read > CloudLimits.MaxBlobBytes)
                throw new CloudException(new CloudFailure.InvalidArgument());
            buffer.Write(chunk, 0, read);
        }

        return buffer.ToArray();
    }

    private static RemoteEntry ReadEntry(JsonElement row)
    {
        var path = ParsePath(row.GetProperty("path").GetString());
        var device = row.TryGetProperty("updated_device", out var d) && d.ValueKind == JsonValueKind.String ? d.GetString() : null;
        return new RemoteEntry(
            path,
            row.GetProperty("sha256").GetString() ?? string.Empty,
            row.GetProperty("size").GetInt64(),
            row.GetProperty("revision").GetInt64(),
            row.GetProperty("change_seq").GetInt64(),
            row.GetProperty("deleted").GetBoolean(),
            device,
            row.GetProperty("updated_at").GetDateTimeOffset());
    }

    private static SyncPath ParsePath(string? text)
    {
        try
        {
            return SyncPath.Parse(text ?? string.Empty);
        }
        catch (ArgumentException)
        {
            // A server path this machine cannot hold (I135) is a refused argument, not a crash.
            throw new CloudException(new CloudFailure.InvalidArgument());
        }
    }

    private static CommitResult ReadCommit(JsonElement row)
    {
        var sha = row.TryGetProperty("current_sha256", out var s) && s.ValueKind == JsonValueKind.String ? s.GetString() : null;
        return new CommitResult(
            row.GetProperty("accepted").GetBoolean(),
            row.GetProperty("revision").GetInt64(),
            row.GetProperty("change_seq").GetInt64(),
            sha);
    }
}
