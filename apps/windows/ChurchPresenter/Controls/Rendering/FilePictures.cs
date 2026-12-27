using System.Collections.Concurrent;
using System.Diagnostics;
using static ChurchPresenter.Controls.Rendering.SoundFile;

namespace ChurchPresenter.Controls.Rendering;

/// <summary>
/// The time of the first and the last picture in a file that is not MP4 or MOV, such as WMV and MKV. Windows says how long the file is,
/// but that is longer than its pictures, and the first picture of a WMV file comes after 0. So a video that loops would stand still at
/// the end of each round. Windows reads the start and the end of the file here, and decodes nothing.
/// </summary>
static unsafe class FilePictures
{
    const int AllStreams = -2, FirstSound = -3, FirstPicture = -4, TheFile = -1;
    /// <summary>In 100 nanoseconds, as all times of Media Foundation.</summary>
    const double Second = 10_000_000;
    /// <summary>The end of a file can have many pictures after its last whole one, and a slow disk must not hold the next cue for long.</summary>
    const int MostMs = 100;

    /// <summary>What a file had, by its path, its size and its date. A video often comes back.</summary>
    static readonly ConcurrentDictionary<(string, long, DateTime), Mp4Times> _known = [];

    /// <summary>Null when Windows cannot tell it, or not soon enough. The file then plays as it is.</summary>
    public static Mp4Times? Read(string path)
    {
        if (path.Length == 0) return null;
        try
        {
            var info = new FileInfo(path);
            var key = (path, info.Length, info.LastWriteTimeUtc);
            if (_known.TryGetValue(key, out var known)) return known;
            return Look(path) is { } times ? _known[key] = times : null;
        }
        // Windows has many errors for a bad file. None may stop the cue: the player tries the file itself and says what is wrong.
        catch (Exception) { return null; }
    }

    static Mp4Times? Look(string path)
    {
        // Opened in this way, the library can still rename or move the file.
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var stream = file.AsRandomAccessStream();
        nint reader = Reader(stream, path);
        try
        {
            long began = Stopwatch.GetTimestamp();
            Check(Select(reader, AllStreams, false));
            Check(Select(reader, FirstPicture, true));
            // Some files have their pictures out of order, so the first one is not always the first that comes.
            var starts = new List<long>();
            while (starts.Count < 16 && Next(reader, FirstPicture, out long time, out _)) starts.Add(time);
            starts.Sort();
            long step = starts.Zip(starts.Skip(1), (a, b) => b - a).Where(s => s > 0).DefaultIfEmpty().Min();
            if (step == 0) return null;
            bool hasSound = Select(reader, FirstSound, true) >= 0;

            // A PROPVARIANT with a long: the type 20, and the time.
            long* value = stackalloc long[3];
            var length = Length;
            Check(((delegate* unmanaged<nint, int, Guid*, long*, int>)Method(reader, 12))(reader, TheFile, &length, value));
            (value[0], value[1]) = (20, Math.Max(0, value[1] - (long)(Second / 2)));
            var format = Guid.Empty;
            Check(((delegate* unmanaged<nint, Guid*, long*, int>)Method(reader, 8))(reader, &format, value));
            // A sound can end long before the pictures, and it is still there.
            long last = starts[^1], sound = 1;
            while (Next(reader, FirstPicture, out long time, out _))
            {
                last = Math.Max(last, time);
                if (Stopwatch.GetElapsedTime(began).TotalMilliseconds > MostMs) return null;
            }
            while (hasSound && Next(reader, FirstSound, out _, out long end)) sound = Math.Max(sound, end);
            return new(starts[0] / Second, (last + step - starts[0]) / Second, step / Second, 0, 0, hasSound ? sound / Second : 0, []);
        }
        finally { Free(reader); }
    }

    static int Select(nint reader, int stream, bool isOn) => ((delegate* unmanaged<nint, int, int, int>)Method(reader, 4))(reader, stream, isOn ? 1 : 0);

    /// <summary>The times of the next picture or piece of sound. False at the end of the file.</summary>
    static bool Next(nint reader, int stream, out long time, out long end)
    {
        while (true)
        {
            int index, flags;
            long at, lasts = 0;
            nint sample = 0;
            Check(((delegate* unmanaged<nint, int, int, int*, int*, long*, nint*, int>)Method(reader, 9))(reader, stream, 0, &index, &flags, &at, &sample));
            if (sample != 0)
            {
                // Not each kind of file says how long a piece lasts.
                if (((delegate* unmanaged<nint, long*, int>)Method(sample, 37))(sample, &lasts) < 0) lasts = 0;
                Free(sample);
            }
            (time, end) = (at, at + lasts);
            if (sample != 0) return true;
            if ((flags & 2) != 0) return false;
        }
    }

    static readonly Guid Length = new("6c990d33-bb8e-477a-8598-0d5d96fcd88a");
}
