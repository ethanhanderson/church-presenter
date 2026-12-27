using System.Buffers.Binary;

namespace ChurchPresenter;

/// <summary>
/// The times in a video file, in seconds. First is the first picture, Length is how long the pictures last, or 0 without pictures,
/// and Step is the time of one picture. SoundEnd is 0 without a sound. PictureStart and SoundStart are the times in the two tracks that
/// belong together: an MP4 or MOV file says so in its edit lists, and Windows does not read them. SoundTracks holds the places in the file
/// of the names of the sound tracks. Another kind of file has 0 and no places here.
/// </summary>
sealed record Mp4Times(double First, double Length, double Step, double PictureStart, double SoundStart, double SoundEnd, long[] SoundTracks);

/// <summary>
/// The time of the first picture in an MP4 or MOV file, and how long the pictures last. A file that stores its pictures out of
/// order (B-frames) has its first picture a few frames after 0. The file says that a player must start there, but Windows starts at 0.
/// So a video that loops stands still for these frames at the end of each round.
/// </summary>
static class Mp4Pictures
{
    /// <summary>Null for a file without pictures, and for another kind of file.</summary>
    public static Mp4Times? Read(Stream file) => Times(file) is { Length: > 0 } times ? times : null;

    /// <summary>Null for another kind of file, or one with no pictures and no sound.</summary>
    public static Mp4Times? Times(Stream file)
    {
        try
        {
            (double First, double Length, double Step)? pictures = null;
            double sound = 0, pictureStart = 0, soundStart = 0;
            var tracks = new List<long>();
            foreach (var movie in Boxes(file, 0, file.Length, "moov"))
            {
                var clock = Bytes(file, Boxes(file, movie.At, movie.End, "mvhd").First(), 24);
                double movieScale = Number(clock, clock[0] == 1 ? 20 : 12);
                foreach (var track in Boxes(file, movie.At, movie.End, "trak"))
                    foreach (var media in Boxes(file, track.At, track.End, "mdia"))
                    {
                        var head = Bytes(file, Boxes(file, media.At, media.End, "mdhd").First(), 32);
                        bool isLong = head[0] == 1;
                        double scale = Number(head, isLong ? 20 : 12), length = isLong ? BinaryPrimitives.ReadInt64BigEndian(head.AsSpan(24)) : (uint)Number(head, 16);
                        var kind = Bytes(file, Boxes(file, media.At, media.End, "hdlr").First(), 12);
                        if (scale <= 0 || length <= 0) continue;
                        if (Is(kind, 8, "soun"))
                        {
                            // The first sound track is the one that plays.
                            if (tracks.Count == 0) soundStart = Start(file, track, scale, movieScale);
                            tracks.Add(track.At - 4);
                            sound = Math.Max(sound, length / scale);
                        }
                        if (!Is(kind, 8, "vide") || pictures is not null) continue;
                        foreach (var info in Boxes(file, media.At, media.End, "minf"))
                            foreach (var table in Boxes(file, info.At, info.End, "stbl"))
                            {
                                var (first, step) = First(file, table);
                                pictures = (first / scale, length / scale, step / scale);
                                pictureStart = Start(file, track, scale, movieScale);
                            }
                    }
            }
            if (pictures is null && sound == 0) return null;
            var (at, all, one) = pictures ?? default;
            return new(at, all, one, pictureStart, soundStart, sound, [.. tracks]);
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

    /// <summary>
    /// The time in a track that belongs to the start of the movie, from its edit list. It is less than 0 for a track that starts later
    /// than the movie.
    /// </summary>
    static double Start(Stream file, (long At, long End) track, double scale, double movieScale)
    {
        foreach (var edits in Boxes(file, track.At, track.End, "edts"))
            foreach (var list in Boxes(file, edits.At, edits.End, "elst"))
            {
                var data = Bytes(file, list, 8 + 8 * 20);
                bool isLong = data[0] == 1;
                double waits = 0;
                for (int i = 0, at = 8; i < Math.Min(8, Number(data, 4)); i++, at += isLong ? 20 : 12)
                {
                    long time = isLong ? BinaryPrimitives.ReadInt64BigEndian(data.AsSpan(at + 8)) : Number(data, at + 4);
                    // An edit without a place in the track is a wait.
                    if (time >= 0) return time / scale - waits;
                    if (movieScale > 0) waits += (isLong ? BinaryPrimitives.ReadInt64BigEndian(data.AsSpan(at)) : (uint)Number(data, at)) / movieScale;
                }
            }
        return 0;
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

/// <summary>
/// A video file without its sound tracks, for the player that shows only the picture. With a sound track, also a muted one, the player
/// moves the picture by up to 40 ms at the end of each round of a loop. The file stays as it is: a reader of this stream sees the
/// type "free" in place of the type of each sound track.
/// </summary>
sealed class SilentStream(Stream file, long[] soundTracks) : Stream
{
    public override int Read(Span<byte> to)
    {
        long from = file.Position;
        int read = file.Read(to);
        foreach (long track in soundTracks)
            for (int i = 0; i < 4; i++)
                if (track + i >= from && track + i < from + read) to[(int)(track + i - from)] = "free"u8[i];
        return read;
    }
    public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

    public override bool CanRead => true;
    public override bool CanSeek => true;
    public override bool CanWrite => false;
    public override long Length => file.Length;
    public override long Position { get => file.Position; set => file.Position = value; }
    public override long Seek(long offset, SeekOrigin origin) => file.Seek(offset, origin);
    public override void Flush() { }
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    protected override void Dispose(bool disposing) { if (disposing) file.Dispose(); base.Dispose(disposing); }
}
