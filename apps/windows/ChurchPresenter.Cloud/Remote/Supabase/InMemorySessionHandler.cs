using Supabase.Gotrue;
using Supabase.Gotrue.Interfaces;

namespace ChurchPresenter.Cloud.Remote.SupabaseSupport;

/// <summary>
/// A session handler that keeps nothing: the SDK has no place to write a session, so no token reaches disk (I55, I136).
/// The refresh token goes only to <see cref="ICloudCredentialStore"/>.
/// </summary>
internal sealed class InMemorySessionHandler : IGotrueSessionPersistence<Session>
{
    public void SaveSession(Session session)
    {
    }

    public void DestroySession()
    {
    }

    public Session? LoadSession() => null;

    public Task SaveSessionAsync(Session session, CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task DestroySessionAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task<Session?> LoadSessionAsync(CancellationToken cancellationToken = default) => Task.FromResult<Session?>(null);
}
