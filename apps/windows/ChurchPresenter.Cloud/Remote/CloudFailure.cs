namespace ChurchPresenter.Cloud.Remote;

/// <summary>
/// Why a cloud call failed. Closed hierarchy: a switch over the six cases is exhaustive. <paramref name="SqlState"/> is the
/// server SQLSTATE the case maps from, or null for a transport failure.
/// </summary>
/// <remarks>Ensures: carries no token, key, or URL (I136); the engine turns it into a redacted user message (I141).</remarks>
public closed record CloudFailure(string? SqlState)
{
    /// <summary>No valid session (SQLSTATE 28000).</summary>
    public sealed record NotSignedIn() : CloudFailure("28000");

    /// <summary>The role or membership does not allow the call (SQLSTATE 42501).</summary>
    public sealed record Forbidden() : CloudFailure("42501");

    /// <summary>The server refused an argument, for example an invalid path or an Owner role in <c>SetRoleAsync</c> (SQLSTATE 22023).</summary>
    public sealed record InvalidArgument() : CloudFailure("22023");

    /// <summary>The call does not fit the current state, for example a deleted workspace or an expired invite (SQLSTATE 55000).</summary>
    public sealed record StateConflict() : CloudFailure("55000");

    /// <summary>The blob is not in storage (SQLSTATE P0002).</summary>
    public sealed record BlobMissing() : CloudFailure("P0002");

    /// <summary>The network or server was unreachable (transport; no SQLSTATE).</summary>
    public sealed record Offline() : CloudFailure((string?)null);
}
