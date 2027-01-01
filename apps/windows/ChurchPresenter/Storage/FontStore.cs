namespace ChurchPresenter.Storage;

/// <summary>A font file that a library keeps.</summary>
/// <param name="File">The full path.</param>
/// <param name="UsedAt">When the app last saw that content uses it.</param>
public sealed record StoredFont(string Sha256, string File, long Bytes, DateTime UsedAt, FontFile Facts);

/// <summary>
/// The folder with the fonts of a library: one copy of each file, and its name is the hash of its content. There is no table about them, because
/// each file says itself which font it is. So a copy of the library folder has its fonts, and a backup of the database needs nothing about them.
/// The time of the last change of a file says when content used it last. Any thread.
/// </summary>
public sealed class FontStore(LibraryPaths paths)
{
    readonly MediaFiles _files = new();
    /// <summary>The facts of a file never change, because its name is its content.</summary>
    readonly System.Collections.Concurrent.ConcurrentDictionary<string, FontFile> _facts = [];

    public string Folder => paths.Full(LibraryPaths.Fonts);
    string PlaceOf(string sha256, string extension) => Path.Combine(Folder, sha256 + extension);

    /// <summary>All fonts. A file that somebody put there, or that is damaged, is not in it.</summary>
    public IReadOnlyList<StoredFont> All()
    {
        var all = new List<StoredFont>();
        if (!Directory.Exists(Folder)) return all;
        foreach (var f in new DirectoryInfo(Folder).EnumerateFiles())
        {
            var hash = Path.GetFileNameWithoutExtension(f.Name);
            if (!IsHash(hash) || !FontFile.Extensions.Contains(f.Extension)) continue;
            if (!_facts.TryGetValue(hash, out var facts))
            {
                try { if (MediaFiles.Hash(f.FullName) != hash || FontFile.Read(f.FullName) is not { } read) continue; facts = _facts[hash] = read; }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { continue; }
            }
            all.Add(new(hash, f.FullName, f.Length, f.LastWriteTimeUtc, facts));
        }
        return all;
    }

    public static bool IsHash(string? text) => text is { Length: 64 } && text.All(char.IsAsciiHexDigitLower);

    /// <summary>Copies a font file of this PC in. Null when it is no font, or when its maker does not allow copies.</summary>
    public StoredFont? Add(string from, CancellationToken cancel = default)
    {
        using var source = new FileStream(from, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 1, FileOptions.SequentialScan);
        return source.Length > FontFile.MostBytes || Stage(source, source.Length, null, cancel) is not { } font ? null : Keep(font);
    }

    /// <summary>
    /// Writes a font beside the others, where nothing finds it before <see cref="Keep"/>. Null when it has another hash than it says, when it is no
    /// font, or when its maker does not allow copies. Throws when it is longer than it says.
    /// </summary>
    public StoredFont? Stage(Stream from, long length, string? sha256, CancellationToken cancel = default)
    {
        var file = Path.Combine(paths.Full(LibraryPaths.Incoming), $"{Guid.NewGuid():N}.font");
        bool good = false;
        try
        {
            var (hash, bytes) = _files.Copy(from, length, file, null, cancel);
            if (sha256 is not null && hash != sha256 || FontFile.Read(file) is not { MayCopy: true } facts) return null;
            good = true;
            return new(hash, file, bytes, DateTime.UtcNow, facts);
        }
        finally { if (!good) Drop(file); }
    }

    /// <summary>Puts a staged font to the others. One with the same content is enough.</summary>
    public StoredFont Keep(StoredFont staged)
    {
        var to = PlaceOf(staged.Sha256, staged.Facts.Extension);
        if (File.Exists(to)) Drop(staged.File); else _files.Move(staged.File, to);
        File.SetLastWriteTimeUtc(to, DateTime.UtcNow);
        _facts[staged.Sha256] = staged.Facts;
        return staged with { File = to };
    }

    public void Drop(StoredFont staged) => Drop(staged.File);
    void Drop(string file) { try { _files.Delete(file); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } } // The next start tidies that folder.

    /// <summary>
    /// Notes which fonts content uses now, and deletes those that nothing used for this long. Ensures: a font that somebody takes out of a song and
    /// puts back next week is still there.
    /// </summary>
    public void Tidy(IEnumerable<StoredFont> all, Func<StoredFont, bool> isUsed, TimeSpan keep)
    {
        var now = DateTime.UtcNow;
        foreach (var f in all)
            try
            {
                // Not at each start: a write wakes the programs that keep a copy of the folder on another disk.
                if (isUsed(f)) { if (now - f.UsedAt > TimeSpan.FromDays(7)) File.SetLastWriteTimeUtc(f.File, now); }
                else if (now - f.UsedAt > keep) _files.Delete(f.File);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}
