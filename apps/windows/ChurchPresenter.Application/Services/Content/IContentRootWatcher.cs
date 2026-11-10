namespace ChurchPresenter.Services.Content;

/// <summary>
/// Watches the portable content root and publishes <see cref="IContentChangeBus"/> events for external edits.
/// </summary>
public interface IContentRootWatcher : IDisposable
{
    /// <summary>Starts watching the active content root.</summary>
    void Start();

    /// <summary>Stops watching and disposes underlying watchers.</summary>
    void Stop();
}
