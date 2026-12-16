namespace ChurchPresenter.Cloud.Model;

/// <summary>
/// One Supabase project the app can sign in to. <paramref name="PublishableKey"/> is the public client key, never a secret.
/// </summary>
/// <remarks>
/// Requires: <paramref name="Name"/> is a stable id; it names the credential-vault entry (I55, I136).
/// Ensures: holds no token, refresh token, or password.
/// </remarks>
public sealed record CloudEndpoint(Uri Url, string PublishableKey, string Name);
