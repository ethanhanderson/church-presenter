using ChurchPresenter.Cloud.Model;
using ChurchPresenter.Cloud.Remote.SupabaseSupport;
using Supabase.Gotrue;
using Supabase.Gotrue.Exceptions;

namespace ChurchPresenter.Cloud.Remote;

/// <summary>Supabase Auth implementation of <see cref="ICloudAuthClient"/>. Not in DI.</summary>
public sealed class SupabaseAuthClient : ICloudAuthClient
{
    // A JWT with exp = 1 (1970) and no signature check on read: it makes SetSession refresh with the stored refresh token.
    private const string ExpiredAccessToken = "eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9.eyJleHAiOjF9.c2ln";

    private readonly global::Supabase.Client _client;
    private readonly ICloudCredentialStore _credentials;
    private bool _signingOut;

    public SupabaseAuthClient(CloudEndpoint endpoint, global::Supabase.Client client, ICloudCredentialStore credentials)
    {
        Endpoint = endpoint;
        _client = client;
        _credentials = credentials;
        _client.Auth.AddStateChangedListener(OnAuthStateChanged);
    }

    /// <summary>Builds the one <c>Supabase.Client</c> for an endpoint; the composition root shares it with the other Supabase clients.</summary>
    /// <remarks>
    /// Ensures: session persistence is off (an in-memory session handler only), so the SDK writes no session, access token, or refresh token
    /// to disk; the refresh token goes only to <see cref="ICloudCredentialStore"/> (I55, I136). Realtime and token auto-refresh stay on.
    /// The client targets schema <c>cloud</c> (PostgREST profile headers).
    /// </remarks>
    internal static global::Supabase.Client CreateClient(CloudEndpoint endpoint)
    {
        var options = new global::Supabase.SupabaseOptions
        {
            Schema = "cloud",
            AutoRefreshToken = true,
            AutoConnectRealtime = false,
            SessionHandler = new InMemorySessionHandler(),
        };
        return new global::Supabase.Client(endpoint.Url.GetLeftPart(UriPartial.Authority), endpoint.PublishableKey, options);
    }

    public CloudEndpoint Endpoint { get; }

    public CloudAccountState State { get; private set; } = new CloudAccountState.SignedOut();

    public event EventHandler? StateChanged;

    public async Task RestoreSessionAsync(CancellationToken cancellationToken = default)
    {
        var token = await _credentials.TryLoadAsync(Endpoint.Name, cancellationToken).ConfigureAwait(false);
        if (string.IsNullOrEmpty(token))
        {
            SetState(new CloudAccountState.SignedOut());
            return;
        }

        try
        {
            var session = await CloudErrorMapper.GuardAsync(
                () => _client.Auth.SetSession(ExpiredAccessToken, token, true), cancellationToken).ConfigureAwait(false);
            await AdoptAsync(session, cancellationToken).ConfigureAwait(false);
        }
        catch (CloudException ex)
        {
            await HandleRestoreFailureAsync(ex, cancellationToken).ConfigureAwait(false);
        }
    }

    public async Task SignInWithPasswordAsync(string email, string password, CancellationToken cancellationToken = default)
    {
        var session = await CloudErrorMapper.GuardAsync(() => _client.Auth.SignInWithPassword(email, password), cancellationToken).ConfigureAwait(false);
        await AdoptAsync(session, cancellationToken).ConfigureAwait(false);
    }

    public Task SendEmailOtpAsync(string email, CancellationToken cancellationToken = default) =>
        CloudErrorMapper.GuardAsync(
            () => _client.Auth.SignInWithOtp(new SignInWithPasswordlessEmailOptions(email)), cancellationToken);

    public async Task VerifyEmailOtpAsync(string email, string code, CancellationToken cancellationToken = default)
    {
        var session = await CloudErrorMapper.GuardAsync(
            () => _client.Auth.VerifyOTP(email, code, Constants.EmailOtpType.Email), cancellationToken).ConfigureAwait(false);
        await AdoptAsync(session, cancellationToken).ConfigureAwait(false);
    }

    public async Task SignOutAsync(CancellationToken cancellationToken = default)
    {
        await _credentials.DeleteAsync(Endpoint.Name, cancellationToken).ConfigureAwait(false);
        _signingOut = true;
        try
        {
            // The server call can fail offline; the local session is gone either way.
            await _client.Auth.SignOut().ConfigureAwait(false);
        }
        catch (Exception ex) when (CloudErrorMapper.TryMap(ex, out _))
        {
        }
        finally
        {
            _signingOut = false;
        }

        SetState(new CloudAccountState.SignedOut());
    }

    public async Task<string> GetAccessTokenAsync(CancellationToken cancellationToken = default)
    {
        if (State is not CloudAccountState.SignedIn)
            throw new CloudException(new CloudFailure.NotSignedIn());

        var token = await CloudSession.RequireAsync(_client, cancellationToken).ConfigureAwait(false);
        await SaveRefreshTokenAsync(cancellationToken).ConfigureAwait(false);
        return token;
    }

    private async Task AdoptAsync(Session? session, CancellationToken cancellationToken)
    {
        if (session?.User?.Id is null || !Guid.TryParse(session.User.Id, out var userId) || string.IsNullOrEmpty(session.RefreshToken))
            throw new CloudException(new CloudFailure.NotSignedIn());

        await _credentials.SaveAsync(Endpoint.Name, session.RefreshToken, cancellationToken).ConfigureAwait(false);
        SetState(new CloudAccountState.SignedIn(userId, session.User.Email ?? string.Empty));
    }

    private async Task HandleRestoreFailureAsync(CloudException failure, CancellationToken cancellationToken)
    {
        if (failure.Failure is CloudFailure.Offline)
        {
            var (id, email) = State switch
            {
                CloudAccountState.SignedIn s => (s.UserId, s.Email),
                CloudAccountState.Offline o => (o.UserId, o.Email),
                _ => (Guid.Empty, string.Empty),
            };
            SetState(new CloudAccountState.Offline(id, email));
            return;
        }

        await _credentials.DeleteAsync(Endpoint.Name, cancellationToken).ConfigureAwait(false);
        SetState(new CloudAccountState.Expired(LastKnownEmail()));
    }

    private string LastKnownEmail() => State switch
    {
        CloudAccountState.SignedIn s => s.Email,
        CloudAccountState.Offline o => o.Email,
        CloudAccountState.Expired e => e.Email,
        _ => string.Empty,
    };

    private async Task SaveRefreshTokenAsync(CancellationToken cancellationToken)
    {
        var refresh = _client.Auth.CurrentSession?.RefreshToken;
        if (!string.IsNullOrEmpty(refresh))
            await _credentials.SaveAsync(Endpoint.Name, refresh, cancellationToken).ConfigureAwait(false);
    }

    private void OnAuthStateChanged(global::Supabase.Gotrue.Interfaces.IGotrueClient<User, Session> sender, Constants.AuthState state)
    {
        if (state == Constants.AuthState.TokenRefreshed)
            _ = SaveRotatedTokenAsync();
        else if (state == Constants.AuthState.SignedOut && !_signingOut && State is CloudAccountState.SignedIn signedIn)
            SetState(new CloudAccountState.Expired(signedIn.Email));
    }

    private async Task SaveRotatedTokenAsync()
    {
        try
        {
            await SaveRefreshTokenAsync(CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception)
        {
            // The next GetAccessTokenAsync saves the current token again; a failed vault write must not crash the refresh timer.
        }
    }

    private void SetState(CloudAccountState state)
    {
        State = state;
        StateChanged?.Invoke(this, EventArgs.Empty);
    }
}
