namespace ChurchPresenter.Cloud.Model;

/// <summary>
/// The sign-in state of one cloud endpoint. Closed hierarchy: a switch over the four cases is exhaustive.
/// </summary>
/// <remarks>Ensures: no case carries a token or password (I136).</remarks>
public closed record CloudAccountState
{
    /// <summary>No session and no stored refresh token.</summary>
    public sealed record SignedOut : CloudAccountState;

    /// <summary>A live session.</summary>
    public sealed record SignedIn(Guid UserId, string Email) : CloudAccountState;

    /// <summary>A stored session that cannot refresh now because the network is down. Local work continues.</summary>
    public sealed record Offline(Guid UserId, string Email) : CloudAccountState;

    /// <summary>The stored refresh token was rejected. The user must sign in again.</summary>
    public sealed record Expired(string Email) : CloudAccountState;
}
