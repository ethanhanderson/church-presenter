using ChurchPresenter.Cloud.Model;

namespace ChurchPresenter.Cloud.Sync;

/// <summary>What under the content root takes part in sync.</summary>
public static class SyncScope
{
    /// <summary>Tells whether a file syncs.</summary>
    /// <remarks>
    /// Requires: <paramref name="path"/> is valid; <c>default</c> returns false.
    /// Ensures: false when the first segment is <c>MachineState</c> (I50, I134) or <c>.cloud-trash</c> (I138), compared case-insensitively
    /// and on the first segment only; false for a temp name at any depth (<c>*.tmp</c>, or a name that starts with <c>~</c>); false for a cloud
    /// online-only placeholder. True for every other file. Pure.
    /// <see cref="SyncPath.Parse"/> already rejects the two reserved first segments, so a scanner checks the reserved folders on the raw
    /// relative name before it parses, and leaves out any file whose name fails <see cref="SyncPath.Parse"/>.    /// </remarks>
    public static bool IsSynced(SyncPath path)
    {
        if (!path.IsValid)
            return false;

        var segments = path.Value!.Split('/');
        if (segments[0].Equals("MachineState", StringComparison.OrdinalIgnoreCase)
            || segments[0].Equals(".cloud-trash", StringComparison.OrdinalIgnoreCase))
            return false;

        return !segments.Any(IsTempName) && !IsPlaceholder(segments[^1]);
    }

    private static bool IsTempName(string segment) =>
        segment.StartsWith('~') || segment.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase);

    /// <summary>An iCloud online-only stub (<c>.name.icloud</c>). OneDrive and Dropbox mark placeholders with file attributes; the scanner owns those.</summary>
    private static bool IsPlaceholder(string fileName) =>
        fileName.StartsWith('.') && fileName.EndsWith(".icloud", StringComparison.OrdinalIgnoreCase);
}
