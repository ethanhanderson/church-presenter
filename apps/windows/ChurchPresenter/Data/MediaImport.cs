using ChurchPresenter.Storage;

namespace ChurchPresenter.Data;

/// <summary>
/// The jobs that take a while and that the end of the app, or another workspace, would cut off. The user is asked before that. Use it on the UI thread.
/// </summary>
public static class LongJobs
{
    public sealed class Job(string name, CancellationToken cancel) : IDisposable
    {
        readonly CancellationTokenSource _stop = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        public string Name { get; } = name;
        /// <summary>The job stops when this says so: the one who began it, or the user who leaves.</summary>
        public CancellationToken Token => _stop.Token;
        internal void Stop() => _stop.Cancel();
        public void Dispose() { _now.Remove(this); _stop.Dispose(); }
    }
    static readonly List<Job> _now = [];

    /// <summary>Such as "An export".</summary>
    public static IReadOnlyList<string> Now => _now.Select(j => j.Name).ToList();
    public static Job Begin(string name, CancellationToken cancel = default) { var job = new Job(name, cancel); _now.Add(job); return job; }

    /// <summary>Stops all jobs, and waits until each one put away what it had begun. False when one still works after 15 seconds.</summary>
    public static async Task<bool> StopAsync()
    {
        foreach (var job in _now.ToList()) job.Stop();
        for (int i = 0; i < 150 && _now.Count > 0; i++) await Task.Delay(100);
        return _now.Count == 0;
    }
}

/// <summary>
/// The import that runs now, if one does. It is apart from the pages, so an import goes on while the user is on another page,
/// and the media bin shows its progress again when they come back. One import runs at a time. Use it on the UI thread.
/// </summary>
public static class MediaImport
{
    static CancellationTokenSource? _running;
    static double _shown;

    public static bool IsRunning => _running is not null;
    public static bool IsCancelling => _running?.IsCancellationRequested == true;
    /// <summary>The name of the file being copied, its number, and the part of the whole import that is done, 0 to 1.</summary>
    public static string File { get; private set; } = "";
    public static int Number { get; private set; }
    public static int Count { get; private set; }
    public static double Progress { get; private set; }
    /// <summary>A line for each file of the last import that was not added.</summary>
    public static IReadOnlyList<string> Failed { get; private set; } = [];

    public static event Action? Changed;

    /// <summary>
    /// Imports files, and every media file inside a folder. Returns what was added; nothing when an import runs already.
    /// </summary>
    public static async Task<List<BinItem>> RunAsync(IEnumerable<string> paths, Guid? mediaFolder, Guid? audioFolder)
    {
        if (IsRunning || !MediaBin.CanChange) return [];
        using var cancel = _running = new();
        using var job = LongJobs.Begin("An import of media", cancel.Token);
        (File, Number, Count, Progress, Failed) = ("", 0, 0, 0, []);
        Changed?.Invoke();
        try
        {
            var files = await Task.Run(() => paths.SelectMany(Files).ToList(), job.Token);
            Count = files.Count;
            var (added, failed) = await MediaBin.ImportAsync(files, mediaFolder, audioFolder, (at, part) =>
            {
                double now = (at + part) / files.Count;
                if (at + 1 == Number && now - _shown < 0.01) return;
                (File, Number, Progress, _shown) = (Path.GetFileName(files[at]), at + 1, now, now);
                if (IsRunning) Changed?.Invoke();
            }, job.Token);
            Failed = failed;
            AppLibrary.RefreshStillsAsync().Watch();
            return added;
        }
        catch (OperationCanceledException) { return []; } // Cancelled while the files were still being listed.
        finally { _running = null; Changed?.Invoke(); }
    }

    static IEnumerable<string> Files(string path) => !Directory.Exists(path) ? new[] { path }
        : Directory.EnumerateFiles(path, "*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true }).Where(f => MediaStore.Types.ContainsKey(Path.GetExtension(f))).Order(Library.ByName);

    public static void Cancel() { _running?.Cancel(); Changed?.Invoke(); }
    public static void Dismiss() { Failed = []; Changed?.Invoke(); }
}
