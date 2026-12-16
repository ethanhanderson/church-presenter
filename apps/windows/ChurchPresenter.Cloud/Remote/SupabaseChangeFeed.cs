using ChurchPresenter.Cloud.Remote.SupabaseSupport;
using Supabase.Realtime.Interfaces;
using Supabase.Realtime.PostgresChanges;
using static Supabase.Realtime.PostgresChanges.PostgresChangesOptions;

namespace ChurchPresenter.Cloud.Remote;

/// <summary>Supabase Realtime implementation of <see cref="ICloudChangeFeed"/> (postgres_changes on <c>cloud.workspace_files</c>). Not in DI.</summary>
public sealed class SupabaseChangeFeed : ICloudChangeFeed
{
    private readonly global::Supabase.Client _client;

    public SupabaseChangeFeed(global::Supabase.Client client) => _client = client;

    public async Task<IAsyncDisposable> SubscribeAsync(Guid workspaceId, Func<long, Task> onChange, CancellationToken cancellationToken = default)
    {
        var token = await CloudSession.RequireAsync(_client, cancellationToken).ConfigureAwait(false);
        return await CloudErrorMapper.GuardAsync(() => OpenChannelAsync(workspaceId, onChange, token), cancellationToken).ConfigureAwait(false);
    }

    private async Task<IAsyncDisposable> OpenChannelAsync(Guid workspaceId, Func<long, Task> onChange, string accessToken)
    {
        // The socket handshake is refused (401) when it carries the user JWT as a Bearer header next to a publishable key.
        // The socket authenticates with the key in the URL; the user token goes through SetAuth into the channel join (RLS applies).
        _client.Realtime.GetHeaders = static () => new Dictionary<string, string>();
        _client.Realtime.SetAuth(accessToken);
        if (_client.Realtime.Socket?.IsConnected != true)
            await _client.Realtime.ConnectAsync().ConfigureAwait(false);

        var channel = _client.Realtime.Channel($"cloud-files-{workspaceId:N}-{Guid.NewGuid():N}");
        channel.Register(new PostgresChangesOptions("cloud", "workspace_files", ListenType.All, $"workspace_id=eq.{workspaceId}"));
        channel.AddPostgresChangeHandler(ListenType.All, (_, change) => Dispatch(change, onChange));
        await channel.Subscribe().ConfigureAwait(false);
        return new Subscription(_client, channel);
    }

    private static void Dispatch(PostgresChangesResponse change, Func<long, Task> onChange)
    {
        var seq = change.Model<ChangeSeqRow>()?.ChangeSeq;
        if (seq is null or <= 0)
            return;
        _ = InvokeAsync(onChange, seq.Value);
    }

    private static async Task InvokeAsync(Func<long, Task> onChange, long seq)
    {
        try
        {
            await onChange(seq).ConfigureAwait(false);
        }
        catch (Exception)
        {
            // A failing callback must not break the socket; the engine polls every 60 seconds anyway (I138).
        }
    }

    private sealed class Subscription(global::Supabase.Client client, IRealtimeChannel channel) : IAsyncDisposable
    {
        public ValueTask DisposeAsync()
        {
            channel.Unsubscribe();
            client.Realtime.Remove((global::Supabase.Realtime.RealtimeChannel)channel);
            return ValueTask.CompletedTask;
        }
    }
}
