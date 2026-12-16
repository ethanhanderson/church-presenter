using ChurchPresenter.Cloud.Model;

namespace ChurchPresenter.Cloud.Remote;

/// <summary>Sign-in to one cloud endpoint. Not registered in DI.</summary>
/// <remarks>
/// Ensures: the refresh token lives only in <see cref="ICloudCredentialStore"/> (I55, I136); no method returns or logs a password.
/// </remarks>
public interface ICloudAuthClient
{
    /// <summary>The project this client talks to.</summary>
    CloudEndpoint Endpoint { get; }

    /// <summary>The current state.</summary>
    CloudAccountState State { get; }

    /// <summary>Raised after <see cref="State"/> changes.</summary>
    event EventHandler? StateChanged;

    /// <summary>Loads the stored refresh token and refreshes the session.</summary>
    /// <remarks>Ensures: SignedOut when none is stored; Offline when the network is down; Expired when the token is rejected.</remarks>
    Task RestoreSessionAsync(CancellationToken cancellationToken = default);

    /// <summary>Signs in with email and password. Ensures: on success the refresh token is saved to the store.</summary>
    Task SignInWithPasswordAsync(string email, string password, CancellationToken cancellationToken = default);

    /// <summary>Sends a one-time code to the email.</summary>
    Task SendEmailOtpAsync(string email, CancellationToken cancellationToken = default);

    /// <summary>Checks the one-time code. Ensures: on success the refresh token is saved to the store.</summary>
    Task VerifyEmailOtpAsync(string email, string code, CancellationToken cancellationToken = default);

    /// <summary>Ends the session. Ensures: the stored refresh token is deleted; local content is untouched.</summary>
    Task SignOutAsync(CancellationToken cancellationToken = default);

    /// <summary>Returns a valid access token for API calls.</summary>
    /// <remarks>Requires: State is SignedIn. Ensures: refreshes when near expiry; the token is never persisted.</remarks>
    Task<string> GetAccessTokenAsync(CancellationToken cancellationToken = default);
}
