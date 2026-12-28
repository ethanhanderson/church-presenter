using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace ChurchPresenter.Controls.Rendering;

/// <summary>One message of RTMP. Kind is the number of its type: 8 is a sound, 9 a picture, 18 facts, and 20 a command.</summary>
sealed record RtmpMessage(byte Kind, uint Stream, uint Time, byte[] Body);

/// <summary>
/// The two directions of an RTMP connection: the handshake, and messages that travel in small chunks. It is the same on both ends, so a
/// test can be the server. One task sends and one reads.
/// </summary>
sealed class RtmpLink(Stream net)
{
    const int Hello = 1536, OwnChunk = 4096;

    sealed class Lane { public uint Time, Step, Stream; public int Size; public byte Kind; public bool IsLong; public MemoryStream Body = new(); }

    readonly Dictionary<int, Lane> _lanes = [];
    int _sendChunk = 128, _readChunk = 128;

    /// <summary>Bytes that came in.</summary>
    public long Read { get; private set; }

    public async Task GreetAsync(bool isServer, CancellationToken stop)
    {
        var mine = new byte[1 + Hello];
        mine[0] = 3;
        RandomNumberGenerator.Fill(mine.AsSpan(9));
        if (!isServer) await net.WriteAsync(mine, stop);
        await net.FlushAsync(stop);
        var theirs = await BytesAsync(1 + Hello, stop);
        if (theirs[0] != 3) throw new InvalidDataException("The server does not speak RTMP.");
        if (isServer) await net.WriteAsync(mine, stop);
        // Each end sends back what the other one sent.
        await net.WriteAsync(theirs.AsMemory(1), stop);
        await net.FlushAsync(stop);
        await BytesAsync(Hello, stop);
    }

    /// <summary>Larger chunks from here on, because small ones cost more.</summary>
    public async Task GrowAsync(CancellationToken stop)
    {
        var size = new byte[4];
        BinaryPrimitives.WriteInt32BigEndian(size, OwnChunk);
        await SendAsync(2, new(1, 0, 0, size), stop);
        _sendChunk = OwnChunk;
    }

    /// <param name="lane">2 for control, 3 for commands, and one for each kind of media.</param>
    public async Task SendAsync(int lane, RtmpMessage m, CancellationToken stop)
    {
        bool isLong = m.Time >= 0xFFFFFF;
        int chunks = Math.Max(1, (m.Body.Length + _sendChunk - 1) / _sendChunk), more = isLong ? 5 : 1;
        var all = new byte[12 + (isLong ? 4 : 0) + m.Body.Length + (chunks - 1) * more];
        all[0] = (byte)lane;
        Three(all.AsSpan(1), isLong ? 0xFFFFFF : m.Time);
        Three(all.AsSpan(4), (uint)m.Body.Length);
        all[7] = m.Kind;
        BinaryPrimitives.WriteUInt32LittleEndian(all.AsSpan(8), m.Stream);
        int at = 12;
        if (isLong) { BinaryPrimitives.WriteUInt32BigEndian(all.AsSpan(at), m.Time); at += 4; }
        for (int from = 0; from < m.Body.Length || from == 0; from += _sendChunk)
        {
            if (from > 0)
            {
                all[at++] = (byte)(0xC0 | lane);
                if (isLong) { BinaryPrimitives.WriteUInt32BigEndian(all.AsSpan(at), m.Time); at += 4; }
            }
            int size = Math.Min(_sendChunk, m.Body.Length - from);
            m.Body.AsSpan(from, size).CopyTo(all.AsSpan(at));
            at += size;
        }
        await net.WriteAsync(all, stop);
        await net.FlushAsync(stop);
    }

    /// <summary>The next message for the caller. The size of the chunks is for this class.</summary>
    /// <exception cref="EndOfStreamException">The other end closed.</exception>
    public async Task<RtmpMessage> ReadAsync(CancellationToken stop)
    {
        while (true)
        {
            int first = (await BytesAsync(1, stop))[0], form = first >> 6, id = first & 0x3F;
            if (id == 0) id = 64 + (await BytesAsync(1, stop))[0];
            else if (id == 1) { var two = await BytesAsync(2, stop); id = 64 + two[0] + two[1] * 256; }
            if (!_lanes.TryGetValue(id, out var lane)) _lanes[id] = lane = new();
            var head = await BytesAsync(form switch { 0 => 11, 1 => 7, 2 => 3, _ => 0 }, stop);
            if (form < 3)
            {
                lane.Step = Three(head);
                lane.IsLong = lane.Step == 0xFFFFFF;
                if (form < 2) (lane.Size, lane.Kind) = ((int)Three(head.AsSpan(3)), head[6]);
                if (form == 0) lane.Stream = BinaryPrimitives.ReadUInt32LittleEndian(head.AsSpan(7));
            }
            if (lane.IsLong) lane.Step = BinaryPrimitives.ReadUInt32BigEndian(await BytesAsync(4, stop));
            if (lane.Body.Length == 0) lane.Time = form == 0 ? lane.Step : lane.Time + lane.Step;
            if (lane.Size > 64 << 20) throw new InvalidDataException("The server sent a message that is too long.");
            lane.Body.Write(await BytesAsync(Math.Min(_readChunk, lane.Size - (int)lane.Body.Length), stop));
            if (lane.Body.Length < lane.Size) continue;
            var message = new RtmpMessage(lane.Kind, lane.Stream, lane.Time, lane.Body.ToArray());
            lane.Body.SetLength(0);
            if (message is { Kind: 1, Body.Length: >= 4 }) { _readChunk = Math.Clamp(BinaryPrimitives.ReadInt32BigEndian(message.Body), 1, 0xFFFFFF); continue; }
            return message;
        }
    }

    async Task<byte[]> BytesAsync(int count, CancellationToken stop)
    {
        var bytes = new byte[count];
        await net.ReadExactlyAsync(bytes, stop);
        Read += count;
        return bytes;
    }

    static void Three(Span<byte> to, uint value) => (to[0], to[1], to[2]) = ((byte)(value >> 16), (byte)(value >> 8), (byte)value);
    static uint Three(ReadOnlySpan<byte> from) => (uint)(from[0] << 16 | from[1] << 8 | from[2]);

    // ---- The values of a command (AMF0) ----

    /// <summary>Packs numbers, truths, texts, null, and lists of names with values.</summary>
    public static byte[] Pack(params object?[] values)
    {
        var to = new MemoryStream();
        foreach (var v in values) Put(to, v);
        return to.ToArray();
    }

    static void Put(MemoryStream to, object? value)
    {
        Span<byte> eight = stackalloc byte[8];
        switch (value)
        {
            case null: to.WriteByte(5); break;
            case bool b: to.WriteByte(1); to.WriteByte(b ? (byte)1 : (byte)0); break;
            case string s: to.WriteByte(2); Text(to, s); break;
            case IEnumerable<(string, object?)> list:
                to.WriteByte(3);
                foreach (var (name, v) in list) { Text(to, name); Put(to, v); }
                to.Write([0, 0, 9]);
                break;
            default:
                to.WriteByte(0);
                BinaryPrimitives.WriteDoubleBigEndian(eight, Convert.ToDouble(value, System.Globalization.CultureInfo.InvariantCulture));
                to.Write(eight);
                break;
        }
        static void Text(MemoryStream to, string s)
        {
            var bytes = Encoding.UTF8.GetBytes(s);
            to.WriteByte((byte)(bytes.Length >> 8));
            to.WriteByte((byte)bytes.Length);
            to.Write(bytes);
        }
    }

    /// <summary>Reads what <see cref="Pack"/> made. A list comes back as a dictionary. It stops at a value that it does not know.</summary>
    public static List<object?> Unpack(ReadOnlySpan<byte> from)
    {
        var values = new List<object?>();
        while (from.Length > 0 && Take(ref from, out var v)) values.Add(v);
        return values;
    }

    static bool Take(ref ReadOnlySpan<byte> from, out object? value)
    {
        value = null;
        byte kind = from[0];
        from = from[1..];
        switch (kind)
        {
            case 0: value = BinaryPrimitives.ReadDoubleBigEndian(from); from = from[8..]; return true;
            case 1: value = from[0] != 0; from = from[1..]; return true;
            case 2: value = Word(ref from); return true;
            case 3 or 8:
                if (kind == 8) from = from[4..];
                var list = new Dictionary<string, object?>();
                while (from.Length >= 3)
                {
                    var name = Word(ref from);
                    if (name.Length == 0 && from[0] == 9) { from = from[1..]; break; }
                    if (!Take(ref from, out var v)) return false;
                    list[name] = v;
                }
                value = list;
                return true;
            case 5 or 6: return true;
            default: return false;
        }
        static string Word(ref ReadOnlySpan<byte> from)
        {
            int size = BinaryPrimitives.ReadUInt16BigEndian(from);
            var word = Encoding.UTF8.GetString(from.Slice(2, size));
            from = from[(2 + size)..];
            return word;
        }
    }
}
