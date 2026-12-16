namespace ChurchPresenter.Core.Cpres;

/// <summary>Kind of a problem between a manifest inventory row and the stored bytes.</summary>
public enum CpresInventoryIssueKind
{
    /// <summary>The inventory names a path that has no entry (bundle mode: open fails; document mode: relink diagnostic).</summary>
    MissingEntry,

    /// <summary>The entry exists, but its SHA-256 or byte size differs from the inventory.</summary>
    HashMismatch,
}

/// <summary>One inventory problem. <c>Path</c> is the normalized archive-relative path.</summary>
public sealed record CpresInventoryIssue(CpresInventoryIssueKind Kind, string Path, string Message);

/// <summary>
/// Checks <c>media[]</c> and <c>fonts[]</c> inventory rows against the stored entries (spec cpres REQ-005, REQ-006, §4.5). Gap: C307.
/// </summary>
public static class CpresInventoryVerifier
{
    /// <summary>
    /// Requires: <paramref name="manifestJson"/> parses; <paramref name="openEntry"/> returns null for a missing entry.
    /// Ensures: one <see cref="CpresInventoryIssueKind.MissingEntry"/> per inventory row with no entry; one
    /// <see cref="CpresInventoryIssueKind.HashMismatch"/> per present entry whose lowercase hex SHA-256 (when the row has
    /// <c>sha256</c>) or length (when the row has <c>byteSize</c>) differs. Reads only; never writes.
    /// Paths pass <see cref="CpresPathGuard.NormalizeEntryPath"/> first. See I64.
    /// </summary>
    public static IReadOnlyList<CpresInventoryIssue> Verify(string manifestJson, Func<string, Stream?> openEntry) =>
        throw new NotImplementedException("Skeleton stub: CpresInventoryVerifier.Verify.");
}
