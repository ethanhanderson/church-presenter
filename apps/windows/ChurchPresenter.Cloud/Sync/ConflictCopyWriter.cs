using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

using ChurchPresenter.Cloud.Model;

namespace ChurchPresenter.Cloud.Sync;

/// <summary>
/// Copies the local version of a conflicted item to a new sibling. A presentation folder is copied whole and gets a new
/// <c>presentationId</c> and a title suffix; any other file is copied next to the original.
/// </summary>
internal sealed class ConflictCopyWriter : IConflictCopyWriter
{
    private const string PresentationsFolder = "Presentations";
    private const string TrashFolder = ".cloud-trash";
    private const int MaxMoveAttempts = 100;

    /// <inheritdoc />
    public Task<SyncPath> WriteConflictCopyAsync(string contentRoot, SyncItemKey item, string device, DateTimeOffset at, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var root = Path.GetFullPath(contentRoot);
        var itemPath = SyncPath.Parse(item.Value);
        var suffix = $"(conflict, {SanitizeDevice(device)}, {at.ToString("yyyy-MM-dd HH-mm", CultureInfo.InvariantCulture)})";
        var source = Path.Combine(root, itemPath.Value!.Replace('/', Path.DirectorySeparatorChar));

        return Task.Run(() => Directory.Exists(source) && IsPresentationFolder(itemPath)
            ? CopyFolder(root, source, suffix, cancellationToken)
            : CopyFile(root, source, suffix), cancellationToken);
    }

    private static bool IsPresentationFolder(SyncPath path) =>
        path.Value!.StartsWith(PresentationsFolder + "/", StringComparison.OrdinalIgnoreCase);

    private static SyncPath CopyFile(string root, string source, string suffix)
    {
        if (!File.Exists(source))
            throw new FileNotFoundException("The conflicted item does not exist locally.", source);

        var directory = Path.GetDirectoryName(source)!;
        var stem = Path.GetFileNameWithoutExtension(source);
        var extension = Path.GetExtension(source);
        for (var attempt = 1; attempt <= MaxMoveAttempts; attempt++)
        {
            var target = Path.Combine(directory, $"{stem} {suffix}{NumberSuffix(attempt)}{extension}");
            if (TryCopyNew(source, target))
                return ToSyncPath(root, target);
        }

        throw new IOException("No free conflict copy name was found.");
    }

    private static bool TryCopyNew(string source, string target)
    {
        try
        {
            using var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var output = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            input.CopyTo(output);
            return true;
        }
        catch (IOException) when (File.Exists(target))
        {
            return false;
        }
    }

    private static SyncPath CopyFolder(string root, string source, string suffix, CancellationToken cancellationToken)
    {
        var staging = Path.Combine(root, TrashFolder, "staging-" + Guid.NewGuid().ToString("N"));
        try
        {
            CopyDirectory(source, staging, cancellationToken);
            var folderName = Path.GetFileName(source);
            RewriteManifest(staging, folderName, suffix);
            return MoveStagingIntoPlace(root, staging, Path.GetDirectoryName(source)!, folderName, suffix);
        }
        finally
        {
            TryDeleteDirectory(staging);
        }
    }

    private static SyncPath MoveStagingIntoPlace(string root, string staging, string parent, string folderName, string suffix)
    {
        for (var attempt = 1; attempt <= MaxMoveAttempts; attempt++)
        {
            var target = Path.Combine(parent, $"{folderName} {suffix}{NumberSuffix(attempt)}");
            if (Directory.Exists(target) || File.Exists(target))
                continue;

            try
            {
                Directory.Move(staging, target);
                return ToSyncPath(root, target);
            }
            catch (IOException) when (Directory.Exists(target))
            {
                // Another writer took the name between the check and the move; try the next number.
            }
        }

        throw new IOException("No free conflict copy name was found.");
    }

    private static void CopyDirectory(string source, string destination, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(destination);
        foreach (var file in Directory.EnumerateFiles(source))
        {
            cancellationToken.ThrowIfCancellationRequested();
            File.Copy(file, Path.Combine(destination, Path.GetFileName(file)));
        }

        foreach (var directory in Directory.EnumerateDirectories(source))
            CopyDirectory(directory, Path.Combine(destination, Path.GetFileName(directory)), cancellationToken);
    }

    private static void RewriteManifest(string folder, string folderName, string suffix)
    {
        var manifestPath = Path.Combine(folder, "manifest.json");
        if (!File.Exists(manifestPath))
            return;

        var manifest = ReadManifest(manifestPath);
        var title = ReadTitle(manifest);
        manifest["presentationId"] = Guid.NewGuid().ToString("N");
        manifest["title"] = $"{(string.IsNullOrWhiteSpace(title) ? folderName : title)} {suffix}";
        File.WriteAllText(manifestPath, manifest.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
    }

    private static string? ReadTitle(JsonObject manifest)
    {
        try
        {
            return manifest["title"]?.GetValue<string>();
        }
        catch (Exception ex) when (ex is InvalidOperationException or FormatException)
        {
            throw new InvalidDataException("manifest.json has a title that is not text.", ex);
        }
    }

    private static JsonObject ReadManifest(string manifestPath)
    {
        try
        {
            return JsonNode.Parse(File.ReadAllText(manifestPath)) as JsonObject
                ?? throw new InvalidDataException("manifest.json is not a JSON object.");
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException("manifest.json is not valid JSON.", ex);
        }
    }

    private static string NumberSuffix(int attempt) => attempt == 1 ? string.Empty : $" {attempt}";

    private static SyncPath ToSyncPath(string root, string fullPath) =>
        SyncPath.Parse(Path.GetRelativePath(root, fullPath).Replace('\\', '/'));

    private static string SanitizeDevice(string? device)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var cleaned = new string((device ?? string.Empty).Select(c => invalid.Contains(c) || char.IsControl(c) ? '_' : c).ToArray())
            .Trim().TrimEnd('.');
        return cleaned.Length == 0 ? "device" : cleaned;
    }

    private static void TryDeleteDirectory(string path)
    {
        try
        {
            if (Directory.Exists(path))
                Directory.Delete(path, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Staging lives under .cloud-trash and never syncs; a leftover is harmless.
        }
    }
}
