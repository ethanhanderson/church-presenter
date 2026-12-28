using System.Buffers.Binary;
using System.Text;

namespace ChurchPresenter.Controls.Rendering;

/// <summary>One coded picture, or a piece of coded sound. Time is when it is decoded and Shift how much later it shows, in seconds.</summary>
sealed record CodedSample(bool IsPicture, bool IsKey, double Time, double Shift, byte[] Data);

/// <summary>
/// Reads the fragmented MP4 of <see cref="CaptureEncoder"/> while it grows, and gives the coded pictures and the coded sound in the order of
/// their times. The file already has all that a stream needs, so the app has only one way to encode. Requires: H.264 and AAC; Feed gets the
/// bytes in order. One thread uses it.
/// </summary>
sealed class Mp4Fragments
{
    sealed class Track { public bool IsPicture; public double Scale = 1; public long Next; public uint Lasts, Size, Flags; }

    readonly MemoryStream _waits = new();
    readonly Dictionary<uint, Track> _tracks = [];
    /// <summary>A sound can come in a later fragment than the picture beside it, so the newest samples wait for the other track.</summary>
    readonly PriorityQueue<CodedSample, double> _order = new();
    readonly double[] _reached = [double.NegativeInfinity, double.NegativeInfinity];
    List<(Track Track, CodedSample Sample, long At, uint Size)> _open = [];
    long _moofAt, _at;

    /// <summary>How to decode the pictures (avcC) and the sound (AudioSpecificConfig). Null until the start of the file came.</summary>
    public byte[]? PictureSetup { get; private set; }
    public byte[]? SoundSetup { get; private set; }

    /// <summary>Takes the next bytes and returns the samples that are complete now.</summary>
    public List<CodedSample> Feed(ReadOnlySpan<byte> bytes)
    {
        _waits.Position = _waits.Length;
        _waits.Write(bytes);
        var ready = new List<CodedSample>();
        var all = _waits.GetBuffer().AsSpan(0, (int)_waits.Length);
        int used = 0;
        while (all.Length - used >= 8)
        {
            var box = all[used..];
            long size = Number(box);
            int head = 8;
            if (size == 1) { if (box.Length < 16) break; (size, head) = (BinaryPrimitives.ReadInt64BigEndian(box[8..]), 16); }
            if (size < head) throw new InvalidDataException("The encoder gave a broken file.");
            if (box.Length < size) break;
            Read(Encoding.ASCII.GetString(box.Slice(4, 4)), box[head..(int)size], _at + used, head, ready);
            used += (int)size;
        }
        _at += used;
        var rest = all[used..].ToArray();
        _waits.SetLength(0);
        _waits.Write(rest);
        return ready;
    }

    void Read(string name, ReadOnlySpan<byte> body, long at, int head, List<CodedSample> ready)
    {
        switch (name)
        {
            case "moov":
                foreach (var (kind, b) in Boxes(body)) if (kind == "trak") ReadTrack(body[b]);
                break;
            case "moof":
                _moofAt = at;
                _open = [];
                foreach (var (kind, b) in Boxes(body)) if (kind == "traf") ReadFragment(body[b]);
                break;
            case "mdat":
                foreach (var (track, sample, from, size) in _open)
                {
                    int start = (int)(from - at - head);
                    if (start < 0 || start + size > body.Length) throw new InvalidDataException("The encoder gave a broken file.");
                    _order.Enqueue(sample with { Data = body.Slice(start, (int)size).ToArray() }, sample.Time);
                    ref double reached = ref _reached[track.IsPicture ? 0 : 1];
                    reached = Math.Max(reached, sample.Time);
                }
                _open = [];
                double both = Math.Min(_reached[0], _reached[1]);
                while (_order.TryPeek(out var next, out double time) && time <= both) { _order.Dequeue(); ready.Add(next); }
                break;
        }
    }

    void ReadTrack(ReadOnlySpan<byte> trak)
    {
        uint id = 0;
        var track = new Track();
        foreach (var (kind, b) in Boxes(trak))
        {
            var body = trak[b];
            if (kind == "tkhd") id = Number(body[(body[0] == 1 ? 20 : 12)..]);
            if (kind != "mdia") continue;
            foreach (var (inner, c) in Boxes(body))
            {
                var part = body[c];
                if (inner == "mdhd") track.Scale = Number(part[(part[0] == 1 ? 20 : 12)..]);
                if (inner == "hdlr") track.IsPicture = part.Slice(8, 4).SequenceEqual("vide"u8);
                if (inner != "minf") continue;
                foreach (var (table, d) in Boxes(part)) if (table == "stbl") ReadSetup(part[d]);
            }
        }
        _tracks[id] = track;
    }

    void ReadSetup(ReadOnlySpan<byte> table)
    {
        foreach (var (kind, b) in Boxes(table))
        {
            if (kind != "stsd") continue;
            foreach (var (format, c) in Boxes(table[b][8..]))
            {
                // The entry has fixed fields before its own boxes: 78 bytes for a picture, 28 for a sound.
                var entry = table[b][8..][c];
                int skip = format is "avc1" or "avc3" ? 78 : format == "mp4a" ? 28 : -1;
                if (skip < 0) throw new InvalidDataException($"A stream cannot have {format}.");
                foreach (var (inner, d) in Boxes(entry[skip..]))
                {
                    if (inner == "avcC") PictureSetup = entry[skip..][d].ToArray();
                    if (inner == "esds") SoundSetup = SetupOf(entry[skip..][d][4..]);
                }
            }
        }
    }

    /// <summary>The part 5 of the description of an MPEG-4 sound, which is in part 4, which is in part 3.</summary>
    static byte[]? SetupOf(ReadOnlySpan<byte> parts)
    {
        while (parts.Length > 2)
        {
            byte tag = parts[0];
            int at = 1, size = 0;
            do size = size << 7 | parts[at] & 0x7F; while ((parts[at++] & 0x80) != 0);
            if (tag == 5) return parts.Slice(at, size).ToArray();
            parts = tag switch { 3 => parts[(at + 3)..], 4 => parts[(at + 13)..], _ => parts[(at + size)..] };
        }
        return null;
    }

    void ReadFragment(ReadOnlySpan<byte> traf)
    {
        Track? track = null;
        long from = _moofAt;
        foreach (var (kind, b) in Boxes(traf))
        {
            var body = traf[b];
            uint flags = Number(body) & 0xFFFFFF;
            var r = new Fields(body[4..]);
            switch (kind)
            {
                case "tfhd":
                    if (!_tracks.TryGetValue(r.Next(), out track)) return;
                    if ((flags & 1) != 0) from = r.Long();
                    if ((flags & 2) != 0) r.Next();
                    if ((flags & 8) != 0) track.Lasts = r.Next();
                    if ((flags & 0x10) != 0) track.Size = r.Next();
                    if ((flags & 0x20) != 0) track.Flags = r.Next();
                    break;
                case "tfdt" when track is not null:
                    track.Next = body[0] == 1 ? r.Long() : r.Next();
                    break;
                case "trun" when track is not null:
                    uint count = r.Next();
                    long at = from + ((flags & 1) != 0 ? (int)r.Next() : 0);
                    uint? first = (flags & 4) != 0 ? r.Next() : null;
                    for (int i = 0; i < count; i++)
                    {
                        uint lasts = (flags & 0x100) != 0 ? r.Next() : track.Lasts, size = (flags & 0x200) != 0 ? r.Next() : track.Size;
                        uint about = (flags & 0x400) != 0 ? r.Next() : i == 0 && first is { } f ? f : track.Flags;
                        int shift = (flags & 0x800) != 0 ? (int)r.Next() : 0;
                        // This bit says that a player cannot start here.
                        _open.Add((track, new(track.IsPicture, !track.IsPicture || (about & 0x10000) == 0, track.Next / track.Scale, shift / track.Scale, []), at, size));
                        at += size;
                        track.Next += lasts;
                    }
                    from = at;
                    break;
            }
        }
    }

    ref struct Fields(ReadOnlySpan<byte> from)
    {
        ReadOnlySpan<byte> _rest = from;
        public uint Next() { uint n = Number(_rest); _rest = _rest[4..]; return n; }
        public long Long() { long n = BinaryPrimitives.ReadInt64BigEndian(_rest); _rest = _rest[8..]; return n; }
    }

    static uint Number(ReadOnlySpan<byte> from) => BinaryPrimitives.ReadUInt32BigEndian(from);

    static List<(string Name, Range Body)> Boxes(ReadOnlySpan<byte> of)
    {
        var found = new List<(string, Range)>();
        for (int at = 0; at + 8 <= of.Length;)
        {
            int size = (int)Number(of[at..]);
            if (size < 8 || at + size > of.Length) break;
            found.Add((Encoding.ASCII.GetString(of.Slice(at + 4, 4)), (at + 8)..(at + size)));
            at += size;
        }
        return found;
    }
}
