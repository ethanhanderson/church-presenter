using ChurchPresenter.Storage;

namespace ChurchPresenter.Data;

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
        (File, Number, Count, Progress, Failed) = ("", 0, 0, 0, []);
        Changed?.Invoke();
        try
        {
            var files = await Task.Run(() => paths.SelectMany(Files).ToList(), cancel.Token);
            Count = files.Count;
            var (added, failed) = await MediaBin.ImportAsync(files, mediaFolder, audioFolder, (at, part) =>
            {
                double now = (at + part) / files.Count;
                if (at + 1 == Number && now - _shown < 0.01) return;
                (File, Number, Progress, _shown) = (Path.GetFileName(files[at]), at + 1, now, now);
                if (IsRunning) Changed?.Invoke();
            }, cancel.Token);
            Failed = failed;
            _ = AppLibrary.RefreshStillsAsync();
            return added;
        }
        catch (OperationCanceledException) { return []; } // Cancelled while the files were still being listed.
        finally { _running = null; Changed?.Invoke(); }
    }

    static IEnumerable<string> Files(string path) => !Directory.Exists(path) ? new[] { path }
        : Directory.EnumerateFiles(path, "*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true }).Where(f => MediaStore.Types.ContainsKey(Path.GetExtension(f))).Order(StringComparer.CurrentCultureIgnoreCase);

    public static void Cancel() { _running?.Cancel(); Changed?.Invoke(); }
    public static void Dismiss() { Failed = []; Changed?.Invoke(); }
}
