using System.Text.Json;

namespace ChurchPresenter.Cloud.Remote.SupabaseSupport;

/// <summary>Reads the in-memory session of a shared <c>Supabase.Client</c>.</summary>
internal static class CloudSession
{
    private static readonly TimeSpan RefreshMargin = TimeSpan.FromSeconds(60);

    /// <summary>Returns a valid access token. Refreshes first when it expires within 60 seconds. Throws NotSignedIn without a session.</summary>
    public static async Task<string> RequireAsync(global::Supabase.Client client, CancellationToken cancellationToken)
    {
        var session = client.Auth.CurrentSession;
        if (string.IsNullOrEmpty(session?.AccessToken))
            throw new CloudException(new CloudFailure.NotSignedIn());

        if (ExpiresAtUtc(session.AccessToken) - DateTimeOffset.UtcNow > RefreshMargin)
            return session.AccessToken;

        var refreshed = await CloudErrorMapper.GuardAsync(() => client.Auth.RefreshSession(), cancellationToken).ConfigureAwait(false);
        return refreshed?.AccessToken ?? throw new CloudException(new CloudFailure.NotSignedIn());
    }

    /// <summary>Reads <c>exp</c> from the JWT payload. A token without a readable <c>exp</c> counts as expired.</summary>
    public static DateTimeOffset ExpiresAtUtc(string accessToken)
    {
        try
        {
            var parts = accessToken.Split('.');
            var payload = parts[1].Replace('-', '+').Replace('_', '/');
            payload = payload.PadRight(payload.Length + ((4 - payload.Length % 4) % 4), '=');
            using var doc = JsonDocument.Parse(Convert.FromBase64String(payload));
            return DateTimeOffset.FromUnixTimeSeconds(doc.RootElement.GetProperty("exp").GetInt64());
        }
        catch (Exception ex) when (ex is IndexOutOfRangeException or FormatException or JsonException or KeyNotFoundException or InvalidOperationException)
        {
            return DateTimeOffset.MinValue;
        }
    }
}
