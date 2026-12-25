using System.Buffers.Binary;

namespace ChurchPresenter;

/// <summary>
/// The time of the first picture in an MP4 or MOV file, and how long the pictures last. A file that stores its pictures out of
/// order (B-frames) has its first picture a few frames after 0. The file says that a player must start there, but Windows starts at 0.
/// So a video that loops stands still for these frames at the end of each round.
/// </summary>
static class Mp4Pictures
{
    /// <summary>In seconds. Step is the time of one picture, and SoundEnd is 0 without a sound. Null for another kind of file.</summary>
    public static (double First, double Length, double Step, double SoundEnd)? Read(Stream file)
    {
        try
        {
            (double First, double Length, double Step)? pictures = null;
            double sound = 0;
            foreach (var movie in Boxes(file, 0, file.Length, "moov"))
                foreach (var track in Boxes(file, movie.At, movie.End, "trak"))
                    foreach (var media in Boxes(file, track.At, track.End, "mdia"))
                    {
                        var head = Bytes(file, Boxes(file, media.At, media.End, "mdhd").First(), 32);
                        bool isLong = head[0] == 1;
                        double scale = Number(head, isLong ? 20 : 12), length = isLong ? BinaryPrimitives.ReadInt64BigEndian(head.AsSpan(24)) : (uint)Number(head, 16);
                        var kind = Bytes(file, Boxes(file, media.At, media.End, "hdlr").First(), 12);
                        if (scale <= 0 || length <= 0) continue;
                        if (Is(kind, 8, "soun")) sound = Math.Max(sound, length / scale);
                        if (!Is(kind, 8, "vide") || pictures is not null) continue;
                        foreach (var info in Boxes(file, media.At, media.End, "minf"))
                            foreach (var table in Boxes(file, info.At, info.End, "stbl"))
                            {
                                var (first, step) = First(file, table);
                                pictures = (first / scale, length / scale, step / scale);
                            }
                    }
            return pictures is { } p ? (p.First, p.Length, p.Step, sound) : null;
        }
        catch (Exception e) when (e is IOException or InvalidOperationException or ArgumentException) { return null; }
    }

    /// <summary>The smallest time of the first pictures of a track, and the time between two. The file has them in the order of the decoder.</summary>
    static (double First, double Step) First(Stream file, (long At, long End) table)
    {
        long step = Number(Bytes(file, Boxes(file, table.At, table.End, "stts").First(), 16), 12), time = 0, first = long.MaxValue;
        if (Boxes(file, table.At, table.End, "ctts").Select(b => ((long, long)?)b).FirstOrDefault() is not { } shifts) return (0, step);
        var data = Bytes(file, shifts, 8 + 16 * 8);
        for (int i = 0, picture = 0; i < Math.Min(16, Number(data, 4)) && picture < 16; i++)
            for (int n = Number(data, 8 + i * 8); n > 0 && picture < 16; n--, picture++, time += step) first = Math.Min(first, time + Number(data, 12 + i * 8));
        return (first is > 0 and < long.MaxValue ? first : 0, step);
    }

    static IEnumerable<(long At, long End)> Boxes(Stream file, long at, long end, string name)
    {
        while (at + 8 <= end)
        {
            var head = Bytes(file, (at, end), 16);
            long size = (uint)Number(head, 0), skip = 8;
            if (size == 1) (size, skip) = (BinaryPrimitives.ReadInt64BigEndian(head.AsSpan(8)), 16);
            if (size == 0) size = end - at;
            if (size < skip || size > end - at) yield break;
            if (Is(head, 4, name)) yield return (at + skip, at + size);
            at += size;
        }
    }

    static byte[] Bytes(Stream file, (long At, long End) box, int count)
    {
        var bytes = new byte[count];
        file.Position = box.At;
        file.ReadAtLeast(bytes.AsSpan(0, (int)Math.Min(count, box.End - box.At)), 1, false);
        return bytes;
    }

    static int Number(byte[] bytes, int at) => BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(at));
    static bool Is(byte[] bytes, int at, string name) => bytes.AsSpan(at, 4).SequenceEqual(System.Text.Encoding.ASCII.GetBytes(name));
}
