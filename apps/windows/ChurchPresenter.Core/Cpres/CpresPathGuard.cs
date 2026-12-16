namespace ChurchPresenter.Core.Cpres;

/// <summary>
/// The one path check for every archive entry name and every manifest inventory path (<c>media[].path</c>,
/// <c>fonts[].path</c>, <c>themes/**</c>). Readers, extractors, and the folder writer call it before any read or write.
/// See I64. Gap: C300.
/// </summary>
public static class CpresPathGuard
{
    /// <summary>
    /// Normalizes an archive-relative path.
    /// Requires: <paramref name="relativePath"/> comes from an archive entry or a manifest inventory row.
    /// Ensures: returns the forward-slash path; throws <see cref="CpresException"/> when the path is empty,
    /// rooted, has a drive prefix (<c>C:</c>), has a backslash, or has a <c>.</c> or <c>..</c> segment.
    /// </summary>
    public static string NormalizeEntryPath(string relativePath) =>
        throw new NotImplementedException("Skeleton stub: CpresPathGuard.NormalizeEntryPath (zip-slip guard).");

    /// <summary>
    /// Resolves an archive-relative path under a root folder.
    /// Requires: <paramref name="root"/> is an absolute folder path.
    /// Ensures: returns <c>Path.GetFullPath(Path.Combine(root, path))</c> only when it is inside <paramref name="root"/>
    /// (a separator-terminated prefix match, so <c>root2</c> is not inside <c>root</c>); else throws <see cref="CpresException"/>
    /// before any file system change.
    /// </summary>
    public static string ResolveUnderRoot(string root, string relativePath) =>
        throw new NotImplementedException("Skeleton stub: CpresPathGuard.ResolveUnderRoot (zip-slip guard).");
}
