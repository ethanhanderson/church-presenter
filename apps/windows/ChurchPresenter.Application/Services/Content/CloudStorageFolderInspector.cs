namespace ChurchPresenter.Services.Content;

/// <summary>
/// Detects consumer cloud-client folders on the local filesystem (REQ-ADM-016, REQ-CNT-019).
/// ChurchPresenter does not call vendor APIs; it only inspects paths and file attributes.
/// </summary>
public static class CloudStorageFolderInspector
{
    private const int FileAttributeUnpinned = 0x00100000;
    private const int FileAttributeRecallOnDataAccess = 0x00400000;
    private const int FileAttributeRecallOnOpen = 0x00040000;
    private const int MaxFilesToSample = 80;

    /// <summary>Classifies a directory that a cloud client may already be syncing.</summary>
    public static CloudFolderProfile Inspect(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return CloudFolderProfile.Local;

        string full;
        try
        {
            full = Path.GetFullPath(path.Trim());
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return CloudFolderProfile.Local;
        }

        CloudFolderKind kind = DetectKind(full);
        int placeholders = Directory.Exists(full) ? CountPlaceholderFiles(full) : 0;
        return new CloudFolderProfile(
            kind,
            DisplayName(kind),
            placeholders > 0,
            placeholders);
    }

    /// <summary>
    /// Folder card Description: path, then provider (and keep-on-this-device) when cloud-backed (REQ-ADM-016).
    /// </summary>
    public static string FormatSettingsDescription(string? path, CloudFolderProfile profile)
    {
        if (string.IsNullOrWhiteSpace(path))
            return string.Empty;
        if (!profile.IsCloudSynced)
            return path;

        string status = profile.HasOnlineOnlyFiles
            ? $"{profile.DisplayName} · keep files on this device"
            : profile.DisplayName;
        return path + Environment.NewLine + status;
    }

    /// <summary>True when Windows reports the file as an online-only cloud placeholder (REQ-FIL-016).</summary>
    public static bool IsOnlineOnlyPlaceholder(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            return false;

        try
        {
            FileAttributes attributes = File.GetAttributes(path);
            return ((int)attributes & (FileAttributeUnpinned | FileAttributeRecallOnDataAccess | FileAttributeRecallOnOpen)) != 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    public static CloudFolderKind DetectKind(string fullPath)
    {
        string normalized = fullPath.Replace('/', Path.DirectorySeparatorChar);
        if (ContainsSegment(normalized, "OneDrive"))
            return CloudFolderKind.OneDrive;
        if (ContainsSegment(normalized, "Dropbox"))
            return CloudFolderKind.Dropbox;
        if (ContainsSegment(normalized, "Google Drive") || ContainsSegment(normalized, "GoogleDrive"))
            return CloudFolderKind.GoogleDrive;
        if (ContainsSegment(normalized, "iCloudDrive") || ContainsSegment(normalized, "iCloud Drive")
            || ContainsSegment(normalized, "Mobile Documents"))
            return CloudFolderKind.ICloud;
        if (ContainsSegment(normalized, "CloudStorage"))
            return CloudFolderKind.OtherCloud;

        foreach (string? env in new[]
                 {
                     Environment.GetEnvironmentVariable("OneDrive"),
                     Environment.GetEnvironmentVariable("OneDriveConsumer"),
                     Environment.GetEnvironmentVariable("OneDriveCommercial"),
                 })
        {
            if (!string.IsNullOrWhiteSpace(env))
            {
                try
                {
                    if (normalized.StartsWith(Path.GetFullPath(env), StringComparison.OrdinalIgnoreCase))
                        return CloudFolderKind.OneDrive;
                }
                catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
                {
                }
            }
        }

        return CloudFolderKind.None;
    }

    private static int CountPlaceholderFiles(string root)
    {
        int count = 0;
        int sampled = 0;
        try
        {
            foreach (string file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
            {
                sampled++;
                if (IsOnlineOnlyPlaceholder(file))
                    count++;
                if (sampled >= MaxFilesToSample)
                    break;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Cloud folders can throw while enumerating placeholders; report what we sampled.
        }

        return count;
    }

    private static bool ContainsSegment(string path, string segment)
    {
        string padded = Path.DirectorySeparatorChar + path.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        string needle = Path.DirectorySeparatorChar + segment + Path.DirectorySeparatorChar;
        return padded.Contains(needle, StringComparison.OrdinalIgnoreCase);
    }

    private static string DisplayName(CloudFolderKind kind) => kind switch
    {
        CloudFolderKind.OneDrive => "OneDrive",
        CloudFolderKind.Dropbox => "Dropbox",
        CloudFolderKind.GoogleDrive => "Google Drive",
        CloudFolderKind.ICloud => "iCloud",
        CloudFolderKind.OtherCloud => "Cloud storage",
        _ => "This PC",
    };

}

public enum CloudFolderKind
{
    None,
    OneDrive,
    Dropbox,
    GoogleDrive,
    ICloud,
    OtherCloud,
}

public sealed record CloudFolderProfile(
    CloudFolderKind Kind,
    string DisplayName,
    bool HasOnlineOnlyFiles,
    int SampledOnlineOnlyCount)
{
    public static CloudFolderProfile Local { get; } = new(CloudFolderKind.None, "This PC", false, 0);

    public bool IsCloudSynced => Kind != CloudFolderKind.None;
}
