using ChurchPresenter.Data;
using ChurchPresenter.Storage;

namespace ChurchPresenter.Commands;

/// <summary>An import with files: they go into the library first, where nobody sees them, and then all of it comes in as one undo step.</summary>
static class StagedImport
{
    /// <summary>
    /// Copies the files on another thread, and then lets the caller do the changes. Ensures: on an error or a cancel the library is as before, and a
    /// CommandException or an OperationCanceledException says so.
    /// </summary>
    /// <param name="job">What runs, such as "An import of a PowerPoint file".</param>
    /// <param name="copy">Puts the files into the store with <see cref="MediaStore.Stage"/>, and adds the id of each one to the list.</param>
    /// <param name="step">Does the changes, with the media among them, on the UI thread.</param>
    public static async Task<T> RunAsync<T>(string job, Action<MediaStore, LibraryPaths, List<Guid>, CancellationToken> copy, Func<T> step, CancellationToken cancel)
    {
        using var run = LongJobs.Begin(job, cancel);
        cancel = run.Token;
        Editor.SaveFirst();
        var (store, paths) = (AppLibrary.Media!, AppLibrary.Store!.Paths);
        var added = new List<Guid>();
        try
        {
            await Task.Run(() => copy(store, paths, added, cancel), CancellationToken.None);
            // The library can have changed during a long copy.
            Editor.SaveFirst();
            if (!ReferenceEquals(store, AppLibrary.Media)) throw new CommandException("not-open", "Another library is open now, so nothing was imported.");
            return step();
        }
        catch (Exception e) when (AppLibrary.IsDiskError(e)) { throw new CommandException("not-saved", $"Nothing was imported. {(e.InnerException ?? e).Message}"); }
        finally
        {
            // Those that did not get into the bins. After a step that worked there are none.
            var lost = added.Where(id => MediaBin.Items.All(b => b.Id != id)).ToList();
            if (lost.Count > 0) await Task.Run(() => { try { store.Delete(lost); store.Purge(lost); } catch (Exception e) when (AppLibrary.IsDiskError(e)) { } }, CancellationToken.None);
            AppLibrary.RefreshStillsAsync().Watch();
        }
    }
}
