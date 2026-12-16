namespace ChurchPresenter.Cloud.Remote;

/// <summary>Realtime change notices for one workspace. Not registered in DI.</summary>
/// <remarks>
/// Ensures: a message only triggers a pull and carries no data the engine trusts (I138); a lost message is harmless
/// because the engine also polls every 60 seconds.
/// </remarks>
public interface ICloudChangeFeed
{
    /// <summary>Subscribes to row changes of the workspace.</summary>
    /// <remarks>Ensures: <paramref name="onChange"/> receives the new <c>change_seq</c>; disposing the result unsubscribes. Throws <see cref="CloudException"/>: NotSignedIn, Forbidden, Offline.</remarks>
    Task<IAsyncDisposable> SubscribeAsync(Guid workspaceId, Func<long, Task> onChange, CancellationToken cancellationToken = default);
}
