using System.Security.Cryptography;
using System.Text.Json.Nodes;
using ChurchPresenter.Data;
using ChurchPresenter.Storage;

namespace ChurchPresenter.Commands;

/// <summary>
/// A PowerPoint file that is read, and that can come into the open library with its pictures and videos. Nothing changes before
/// <see cref="BringAsync"/>. Its pictures are in a folder for temporary files, so dispose it at the end.
/// </summary>
public sealed class PowerPointImport : IDisposable
{
    static string Root => Path.Combine(Path.GetTempPath(), "ChurchPresenter", "PowerPoint");

    readonly string _folder;
    readonly List<(PowerPointMedia Media, Guid Id)> _media;

    PowerPointImport(string folder, PowerPointFile file)
    {
        (_folder, File) = (folder, file);
        _media = file.Media.Select(m => (m, Guid.CreateVersion7())).ToList();
        Missing = file.Fonts.Where(f => !Controls.Editor.FontFacts.Has(f)).ToList();
    }

    public PowerPointFile File { get; }
    /// <summary>The fonts of the slides that this PC does not have.</summary>
    public IReadOnlyList<string> Missing { get; }

    /// <summary>Reads a file on another thread. A file that is no good gives an IOException with a message for the user.</summary>
    public static async Task<PowerPointImport> OpenAsync(string path, IProgress<double>? progress = null, CancellationToken cancel = default)
    {
        var folder = Path.Combine(Root, Guid.NewGuid().ToString("N"));
        try
        {
            return new(folder, await Task.Run(() =>
            {
                // What an app that ended in the middle left there.
                if (Directory.Exists(Root)) foreach (var old in Directory.GetDirectories(Root)) if (Directory.GetCreationTimeUtc(old) < DateTime.UtcNow.AddDays(-1)) Remove(old);
                Directory.CreateDirectory(folder);
                return PowerPointFile.Read(path, folder, progress, cancel);
            }, cancel));
        }
        catch { Remove(folder); throw; }
    }

    public void Dispose() => Task.Run(() => Remove(_folder));

    /// <summary>A picture can be open for a moment longer. A later import removes the rest.</summary>
    static void Remove(string folder)
    {
        try { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>The changes that bring in the pictures and videos, in a media folder with the title of the presentation. The presentation is not in it.</summary>
    /// <param name="names">Gets the name in the library for each name that the slides use.</param>
    internal List<Change> MediaChanges(Batch batch, Dictionary<string, string> names)
    {
        var changes = new List<Change>();
        if (_media.Count == 0) return changes;
        var folder = File.Item.Title;
        foreach (var kind in _media.Select(m => m.Media.Kind == MediaKind.Audio ? FolderKind.Audio : FolderKind.Media).Distinct())
            if (!Library.FoldersOf(kind).Any(f => f.Name.Equals(folder, StringComparison.OrdinalIgnoreCase)))
                changes.Add(Kinds.Of("folder").Prepare(new(Kinds.Of("folder"), null, null, folder, null, new JsonObject { ["Holds"] = kind.ToString() }, folder), batch));
        var taken = ShaderCatalog.Taken(ShaderUse.Background).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var docs = new List<(Document, MediaKind)>();
        foreach (var (m, id) in _media)
        {
            var name = names[m.Key] = Library.FreeName(Path.GetFileNameWithoutExtension(m.Path), taken);
            taken.Add(name);
            // It plays as a file does that the user imports.
            var cue = new StoredCue { Name = name };
            MediaSettings.Current.Apply(cue, TypeOf(m));
            var content = new JsonObject { ["AtEnd"] = cue.AtEnd.ToString() };
            if (m.Kind != MediaKind.Audio) (content["Scale"], content["Foreground"]) = (cue.Scale, cue.Foreground);
            docs.Add((new(Kinds.Media, id.ToString(), null, name, folder, content, name), m.Kind));
        }
        changes.AddRange(Kinds.Media.Arrive(docs, batch));
        return changes;
    }

    static MediaType TypeOf(PowerPointMedia m) => m.Kind switch { MediaKind.Audio => MediaType.Audio, MediaKind.Image => MediaType.Image, _ => MediaType.Video };

    /// <summary>
    /// Copies the pictures and videos into the library, and then lets the caller do the changes with the presentation, as one undo step. Ensures: on an
    /// error or a cancel the library is as before, and a CommandException or an OperationCanceledException says so.
    /// </summary>
    /// <param name="step">Does the changes, before the presentation comes in. The slides have the names of the library by then.</param>
    internal async Task<T> BringAsync<T>(Func<List<Change>, Batch, T> step, IProgress<double>? progress = null, CancellationToken cancel = default)
    {
        using var job = LongJobs.Begin("An import of a PowerPoint file", cancel);
        cancel = job.Token;
        Editor.SaveFirst();
        var (store, paths) = (AppLibrary.Media!, AppLibrary.Store!.Paths);
        var added = new List<Guid>();
        try
        {
            if (_media.Count > 0) await Task.Run(() => Copy(store, paths, added, progress, cancel), CancellationToken.None);
            // The library can have changed during a long copy.
            Editor.SaveFirst();
            if (!ReferenceEquals(store, AppLibrary.Media)) throw new CommandException("not-open", "Another library is open now, so nothing was imported.");
            var (batch, names) = (new Batch { KeepsIds = true }, new Dictionary<string, string>());
            var changes = MediaChanges(batch, names);
            Rename(names);
            try { return step(changes, batch); }
            catch { Rename(names.ToDictionary(n => n.Value, n => n.Key)); throw; } // The user can try again.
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

    void Rename(Dictionary<string, string> names) => ContentLinks.Visit(File.Item, (kind, name) => kind == ContentKind.MediaCue ? names.GetValueOrDefault(name, name) : name);

    void Copy(MediaStore store, LibraryPaths paths, List<Guid> added, IProgress<double>? progress, CancellationToken cancel)
    {
        for (int i = 0; i < _media.Count; i++)
        {
            cancel.ThrowIfCancellationRequested();
            var (m, id) = _media[i];
            string sha;
            using (var file = System.IO.File.OpenRead(m.Path)) sha = Convert.ToHexStringLower(SHA256.HashData(file));
            store.Stage(id, m.Kind == MediaKind.Audio, Path.GetFileName(m.Path), sha, new FileInfo(m.Path).Length, () => System.IO.File.OpenRead(m.Path), f => MediaProbe.Read(f, paths, out _), null, cancel);
            added.Add(id);
            progress?.Report((i + 1.0) / _media.Count);
        }
    }

    // ---- For agents ----

    /// <summary>Brings in the presentation and says what came and what did not.</summary>
    internal async Task<JsonObject> RunAsync(string? folder, bool dryRun)
    {
        JsonObject Do(List<Change> changes, Batch batch)
        {
            changes.Add(Kinds.Presentation.ChangeTo(new(Kinds.Presentation, null, null, File.Item.Title, folder, Json.Object(), File.Item.Title), File.Item, folder, batch));
            return Editor.Commit(changes, batch, dryRun, dryRun ? null : $"Import {File.Item.Title}");
        }
        File.Item.Title = Library.FreeName(File.Item.Title, Kinds.Presentation.List().Select(i => i.Name));
        JsonObject result;
        if (dryRun) result = Do(MediaChanges(new Batch { KeepsIds = true }, []), new Batch());
        else result = await BringAsync(Do);
        result["slides"] = File.Item.Slides.Count;
        if (File.Notes.Count > 0) result["differences"] = Editor.Lines(File.Notes.Select(n => n.Slides.Count > 0 ? $"{n.Text} {n.Where}." : n.Text));
        if (Missing.Count > 0) result["missingFonts"] = Editor.Lines(Missing);
        if (!dryRun) LiveState.Current.Announce($"{Caller.Now.Subject} imported {File.Item.Title}");
        return result;
    }
}
