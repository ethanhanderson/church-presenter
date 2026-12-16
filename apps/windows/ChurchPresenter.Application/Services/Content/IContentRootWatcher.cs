namespace ChurchPresenter.Services.Content;

/// <summary>
/// Watches the portable content root and publishes <see cref="IContentChangeBus"/> events for external edits.
/// Ensures: an external edit of <c>Presentations/{title}/*.json</c> publishes <c>PresentationUpdated</c>; registry edits reload the
/// catalog with <c>ExternalSync</c> (no write-back, no <c>CatalogRefreshed</c> loop); paths held by <see cref="IContentWriteSuppressor"/>
/// for an in-app write are dropped; it publishes change events only and never saves the catalog or changes a live layer slot.
/// </summary>
public interface IContentRootWatcher : IDisposable
{
    /// <summary>Starts watching the active content root.</summary>
    void Start();

    /// <summary>Stops watching and disposes underlying watchers.</summary>
    void Stop();
}
