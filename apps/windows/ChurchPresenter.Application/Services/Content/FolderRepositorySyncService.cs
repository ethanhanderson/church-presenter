namespace ChurchPresenter.Services.Content;

/// <summary>
/// Copy preview between the live content root and a USB, SMB, or cloud-client mailbox
/// that is not the live root (REQ-ADM-013). ChurchPresenter never treats this as a git remote.
/// </summary>
public interface IFolderRepositorySyncService
{
    /// <summary>
    /// Builds a dry-run of files that would be added, replaced, skipped, or deleted.
    /// Ensures: writes nothing; blocked when the mailbox is the content root; online-only cloud placeholders are skipped;
    /// the Libraries category includes <c>Presentations/</c>; MachineState is never a row (I50).
    /// </summary>
    FolderRepositoryPreview Preview(FolderRepositoryCopyRequest request);

    /// <summary>
    /// Applies a previously previewed copy. Callers must confirm deletions when <see cref="FolderRepositoryPreview.DeleteCount"/> is greater than zero.
    /// Ensures: deletes destination-only files only when <c>ReplaceFiles</c> is set (Replace My Files); no merge and no
    /// last-write-wins preview exist yet (see <see cref="IContentSyncService"/>). Gap: C345.
    /// </summary>
    FolderRepositoryPreview Execute(FolderRepositoryCopyRequest request);
}

/// <summary>Copy direction for a folder mailbox that is not the live content root.</summary>
public enum FolderRepositoryDirection
{
    /// <summary>Mailbox → library (content root).</summary>
    CopyIntoLibrary,

    /// <summary>Library → mailbox.</summary>
    CopyFromLibrary,
}

/// <summary>Portable category copied by folder mailbox (REQ-ADM-013).</summary>
public enum FolderRepositoryCategory
{
    Libraries,
    Playlists,
    Themes,
    Media,
    SupportFiles,
}

/// <summary>Operator request for folder-copy preview or execute.</summary>
public sealed record FolderRepositoryCopyRequest(
    string MailboxPath,
    string ContentRootPath,
    FolderRepositoryDirection Direction,
    IReadOnlyList<FolderRepositoryCategory> Categories,
    bool ReplaceFiles);

/// <summary>One planned file operation in a folder-copy dry-run.</summary>
public sealed record FolderRepositoryAction(string Op, string RelativePath, bool RequiresConfirm);

/// <summary>Dry-run (and execute result) for folder copy.</summary>
public sealed record FolderRepositoryPreview(
    bool IsBlocked,
    string? BlockReason,
    IReadOnlyList<FolderRepositoryAction> Actions,
    int MissingMediaRisk,
    int DeleteCount)
{
    public static FolderRepositoryPreview Blocked(string reason) =>
        new(true, reason, Array.Empty<FolderRepositoryAction>(), 0, 0);
}

/// <summary>Filesystem copy of selected content-root categories into or out of a mailbox folder.</summary>
public sealed class FolderRepositorySyncService : IFolderRepositorySyncService
{
    private static readonly EnumerationOptions FileEnumeration = new()
    {
        RecurseSubdirectories = true,
        IgnoreInaccessible = true,
        AttributesToSkip = FileAttributes.ReparsePoint,
    };

    /// <inheritdoc />
    public FolderRepositoryPreview Preview(FolderRepositoryCopyRequest request) =>
        BuildPreview(request, apply: false);

    /// <inheritdoc />
    public FolderRepositoryPreview Execute(FolderRepositoryCopyRequest request) =>
        BuildPreview(request, apply: true);

    private static FolderRepositoryPreview BuildPreview(FolderRepositoryCopyRequest request, bool apply)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (string.IsNullOrWhiteSpace(request.MailboxPath) || string.IsNullOrWhiteSpace(request.ContentRootPath))
            return FolderRepositoryPreview.Blocked("Choose a folder first.");

        string mailbox;
        string contentRoot;
        try
        {
            mailbox = Path.GetFullPath(request.MailboxPath.Trim());
            contentRoot = Path.GetFullPath(request.ContentRootPath.Trim());
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return FolderRepositoryPreview.Blocked("That folder path is not valid.");
        }

        if (string.Equals(mailbox, contentRoot, StringComparison.OrdinalIgnoreCase))
        {
            return FolderRepositoryPreview.Blocked(
                "This folder is the library. The cloud or network app on this PC keeps it in sync.");
        }

        if (!Directory.Exists(mailbox))
            return FolderRepositoryPreview.Blocked("The folder is missing.");

        if (!Directory.Exists(contentRoot))
            return FolderRepositoryPreview.Blocked("The library folder is missing.");

        bool intoLibrary = request.Direction == FolderRepositoryDirection.CopyIntoLibrary;
        string sourceRoot = intoLibrary ? mailbox : contentRoot;
        string destRoot = intoLibrary ? contentRoot : mailbox;

        var actions = new List<FolderRepositoryAction>();
        int missingMediaRisk = 0;

        foreach (FolderRepositoryCategory category in request.Categories.Distinct())
        {
            foreach ((string sourceDir, string destDir, string prefix) in CategoryPairs(category, sourceRoot, destRoot))
            {
                missingMediaRisk += PlanCategory(
                    sourceDir,
                    destDir,
                    prefix,
                    request.ReplaceFiles,
                    apply,
                    actions);
            }
        }

        int deleteCount = actions.Count(static a => a.Op == "Delete");
        return new FolderRepositoryPreview(false, null, actions, missingMediaRisk, deleteCount);
    }

    private static IEnumerable<(string SourceDir, string DestDir, string Prefix)> CategoryPairs(
        FolderRepositoryCategory category,
        string sourceRoot,
        string destRoot)
    {
        switch (category)
        {
            case FolderRepositoryCategory.Libraries:
                yield return (Path.Combine(sourceRoot, "Libraries"), Path.Combine(destRoot, "Libraries"), "Libraries");
                yield return (Path.Combine(sourceRoot, "Presentations"), Path.Combine(destRoot, "Presentations"), "Presentations");
                break;
            case FolderRepositoryCategory.Playlists:
                yield return (Path.Combine(sourceRoot, "Playlists"), Path.Combine(destRoot, "Playlists"), "Playlists");
                break;
            case FolderRepositoryCategory.Themes:
                yield return (Path.Combine(sourceRoot, "Themes"), Path.Combine(destRoot, "Themes"), "Themes");
                break;
            case FolderRepositoryCategory.Media:
                yield return (Path.Combine(sourceRoot, "Media"), Path.Combine(destRoot, "Media"), "Media");
                break;
            case FolderRepositoryCategory.SupportFiles:
                yield return (Path.Combine(sourceRoot, "Configurations"), Path.Combine(destRoot, "Configurations"), "Configurations");
                break;
        }
    }

    private static int PlanCategory(
        string sourceDir,
        string destDir,
        string prefix,
        bool replaceFiles,
        bool apply,
        List<FolderRepositoryAction> actions)
    {
        int missingMediaRisk = 0;
        var sourceRelative = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (Directory.Exists(sourceDir))
        {
            foreach (string sourceFile in Directory.EnumerateFiles(sourceDir, "*", FileEnumeration))
            {
                string relative = Path.GetRelativePath(sourceDir, sourceFile);
                sourceRelative.Add(relative);
                string destFile = Path.Combine(destDir, relative);
                string display = Path.Combine(prefix, relative).Replace(Path.AltDirectorySeparatorChar, Path.DirectorySeparatorChar);

                if (CloudStorageFolderInspector.IsOnlineOnlyPlaceholder(sourceFile))
                {
                    missingMediaRisk++;
                    actions.Add(new FolderRepositoryAction("Skip", display, false));
                    continue;
                }

                bool exists = File.Exists(destFile);
                string op = exists ? "Replace" : "Add";
                actions.Add(new FolderRepositoryAction(op, display, false));

                if (!apply)
                    continue;

                Directory.CreateDirectory(Path.GetDirectoryName(destFile)!);
                File.Copy(sourceFile, destFile, overwrite: true);
            }
        }

        if (!replaceFiles || !Directory.Exists(destDir))
            return missingMediaRisk;

        foreach (string destFile in Directory.EnumerateFiles(destDir, "*", FileEnumeration))
        {
            string relative = Path.GetRelativePath(destDir, destFile);
            if (sourceRelative.Contains(relative))
                continue;

            string display = Path.Combine(prefix, relative).Replace(Path.AltDirectorySeparatorChar, Path.DirectorySeparatorChar);
            actions.Add(new FolderRepositoryAction("Delete", display, true));
            if (apply)
                File.Delete(destFile);
        }

        return missingMediaRisk;
    }
}
