using System.Runtime.InteropServices;
using Windows.Storage.Streams;

namespace ChurchPresenter.Controls.Rendering;

/// <summary>Where a <see cref="MixedSound"/> gets its samples from. One thread uses it.</summary>
interface ISamples : IDisposable
{
    int Channels { get; }
    /// <summary>
    /// Fills the span with the samples from this one on, with silence where there are none. Returns how many came before the end: fewer
    /// than the span holds only at the end.
    /// </summary>
    int Take(long at, Span<float> to);
}

/// <summary>The sound track of a video or a song. Media Foundation, a part of Windows, decodes it and gives it the rate of the device.</summary>
sealed unsafe class SoundFile : ISamples
{
    /// <summary>The errors of Media Foundation for a file with no sound, and for a kind of sound that Windows cannot read.</summary>
    public const int NoSound = unchecked((int)0xC00D36B3);
    const int AllStreams = -2, FirstSound = -3;

    readonly int _rate;
    readonly Stream _file;
    readonly IRandomAccessStream _stream;
    nint _reader;
    /// <summary>The decoded samples that nobody took yet: this many, from this place in the array on. The first one is sample <see cref="_at"/> of the file.</summary>
    float[] _have = [];
    int _from, _count;
    long _at;
    bool _isOver, _moved = true;

    public int Channels { get; }

    /// <summary>Throws: IOException or UnauthorizedAccessException for the file, COMException when Windows cannot read its sound.</summary>
    public SoundFile(string path, int rate)
    {
        _rate = rate;
        // Opened in this way, the library can still rename or move the file while it plays.
        _file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        _stream = _file.AsRandomAccessStream();
        nint wanted = 0, type = 0;
        try
        {
            _reader = Reader(_stream, path);
            Check(((delegate* unmanaged<nint, int, int, int>)Method(_reader, 4))(_reader, AllStreams, 0));
            Check(((delegate* unmanaged<nint, int, int, int>)Method(_reader, 4))(_reader, FirstSound, 1));
            Check(((delegate* unmanaged<nint, int, int, nint*, int>)Method(_reader, 5))(_reader, FirstSound, 0, &type));
            uint channels = Number(type, ChannelsKey);
            Free(type);
            type = 0;

            Check(MFCreateMediaType(out wanted));
            Set(wanted, MajorKey, Audio);
            Set(wanted, SubtypeKey, Float);
            Set(wanted, BitsKey, 32);
            Set(wanted, RateKey, (uint)rate);
            // Windows mixes a sound with more channels down to two.
            Set(wanted, ChannelsKey, Math.Clamp(channels, 1, 2));
            Check(((delegate* unmanaged<nint, int, nint, nint, int>)Method(_reader, 7))(_reader, FirstSound, 0, wanted));
            Check(((delegate* unmanaged<nint, int, nint*, int>)Method(_reader, 6))(_reader, FirstSound, &type));
            Channels = (int)Number(type, ChannelsKey);
        }
        catch { Dispose(); throw; }
        finally { Free(type); Free(wanted); }
    }

    public int Take(long at, Span<float> to)
    {
        to.Clear();
        int frames = to.Length / Channels, done = 0;
        if (_isOver && _count == 0 && at >= _at) return 0;
        // A decoder gives the first samples after a jump too quiet, so it starts a little before.
        if (at < _at || at > _at + _count + _rate) Jump(at - _rate / 10);
        while (done < frames)
        {
            if (_count == 0 && !Decode()) return done;
            long wanted = at + done;
            if (_at > wanted) { done += (int)Math.Min(frames - done, _at - wanted); continue; }
            Skip((int)Math.Min(_count, wanted - _at));
            int n = Math.Min(_count, frames - done);
            _have.AsSpan(_from * Channels, n * Channels).CopyTo(to[(done * Channels)..]);
            Skip(n);
            done += n;
        }
        return done;
    }

    void Skip(int frames) { _from += frames; _count -= frames; _at += frames; }

    void Jump(long at)
    {
        // A PROPVARIANT with a long: the type 20, and the time in 100 nanoseconds.
        long* time = stackalloc long[3];
        (time[0], time[1]) = (20, Math.Max(0, (long)(at * 1e7 / _rate)));
        var format = Guid.Empty;
        Check(((delegate* unmanaged<nint, Guid*, long*, int>)Method(_reader, 8))(_reader, &format, time));
        (_at, _from, _count, _isOver, _moved) = (at, 0, 0, false, true);
    }

    /// <summary>Decodes the next samples. False at the end of the file.</summary>
    bool Decode()
    {
        while (!_isOver)
        {
            int index, flags;
            long time;
            nint sample = 0, buffer = 0;
            Check(((delegate* unmanaged<nint, int, int, int*, int*, long*, nint*, int>)Method(_reader, 9))(_reader, FirstSound, 0, &index, &flags, &time, &sample));
            _isOver = (flags & 2) != 0;
            if (sample == 0) continue;
            try
            {
                Check(((delegate* unmanaged<nint, nint*, int>)Method(sample, 41))(sample, &buffer));
                byte* data;
                uint most, size;
                Check(((delegate* unmanaged<nint, byte**, uint*, uint*, int>)Method(buffer, 3))(buffer, &data, &most, &size));
                int numbers = (int)size / sizeof(float);
                if (_have.Length < numbers) _have = new float[numbers];
                new ReadOnlySpan<float>(data, numbers).CopyTo(_have);
                ((delegate* unmanaged<nint, int>)Method(buffer, 4))(buffer);
                // The times of the samples are rounded, so only a real gap counts.
                long says = (long)Math.Round(time * (double)_rate / 1e7);
                if (_moved || Math.Abs(says - _at) > _rate / 100) _at = says;
                (_from, _count, _moved) = (0, numbers / Channels, false);
            }
            finally { Free(buffer); Free(sample); }
            if (_count > 0) return true;
        }
        return false;
    }

    public void Dispose()
    {
        Free(_reader);
        _reader = 0;
        _stream.Dispose();
        _file.Dispose();
    }

    // ---- Media Foundation ----

    /// <summary>A source reader for a file. The caller frees it.</summary>
    internal static nint Reader(IRandomAccessStream file, string path)
    {
        nint stream = 0, bytes = 0;
        try
        {
            Check(MFStartup(0x20070, 0));
            stream = WinRT.MarshalInspectable<object>.FromManaged(file);
            Check(MFCreateMFByteStreamOnStreamEx(stream, out bytes));
            Say(bytes, PlayerFiles.TypeOf(path));
            Check(MFCreateSourceReaderFromByteStream(bytes, 0, out nint reader));
            return reader;
        }
        finally { Free(stream); Free(bytes); }
    }

    /// <summary>A stream has no name, so it must say itself what it holds.</summary>
    static void Say(nint bytes, string type)
    {
        if (Marshal.QueryInterface(bytes, in Attributes, out var attributes) < 0) return;
        var key = ContentType;
        fixed (char* text = type) ((delegate* unmanaged<nint, Guid*, char*, int>)Method(attributes, 25))(attributes, &key, text);
        Free(attributes);
    }

    static uint Number(nint type, Guid key) { uint value = 0; ((delegate* unmanaged<nint, Guid*, uint*, int>)Method(type, 7))(type, &key, &value); return value; }
    static void Set(nint type, Guid key, uint value) => Check(((delegate* unmanaged<nint, Guid*, uint, int>)Method(type, 21))(type, &key, value));
    static void Set(nint type, Guid key, Guid value) => Check(((delegate* unmanaged<nint, Guid*, Guid*, int>)Method(type, 24))(type, &key, &value));

    internal static nint Method(nint thing, int number) => (*(nint**)thing)[number];
    internal static void Check(int result) => Marshal.ThrowExceptionForHR(result);
    internal static void Free(nint thing) { if (thing != 0) Marshal.Release(thing); }

    static readonly Guid MajorKey = new("48eba18e-f8c9-4687-bf11-0a74c9f96a8f"), SubtypeKey = new("f7e34c9a-42e8-4714-b74b-cb29d72c35e5"),
        RateKey = new("5faeeae7-0290-4c31-9e8a-c534f68d9dba"), ChannelsKey = new("37e48bf5-645e-4c5b-89de-ada9e29b696a"), BitsKey = new("f2deb57f-40fa-4764-aa33-ed4f2d1ff669"),
        Audio = new("73647561-0000-0010-8000-00AA00389B71"), Float = new("00000003-0000-0010-8000-00AA00389B71"),
        Attributes = new("2cd2d921-c447-44a7-a13c-4adabfc247e3"), ContentType = new("fc358289-3cb6-460c-a424-b6681260375a");

    [DllImport("mfplat.dll")] static extern int MFStartup(uint version, uint flags);
    [DllImport("mfplat.dll")] static extern int MFCreateMediaType(out nint type);
    [DllImport("mfplat.dll")] static extern int MFCreateMFByteStreamOnStreamEx(nint stream, out nint bytes);
    [DllImport("mfreadwrite.dll")] static extern int MFCreateSourceReaderFromByteStream(nint bytes, nint attributes, out nint reader);
}

/// <summary>A tone without an end, to find a channel. It is quieter than a loud song, because it comes without a warning.</summary>
sealed class Tone(int rate) : ISamples
{
    const double Hertz = 440;
    static readonly double Loud = Math.Pow(10, -18 / 20d);

    public int Channels => 1;
    public int Take(long at, Span<float> to)
    {
        // The tone repeats after each second, so the sine keeps its precision.
        for (int i = 0; i < to.Length; i++) to[i] = (float)(Loud * Math.Sin(2 * Math.PI * Hertz * ((at + i) % rate) / rate));
        return to.Length;
    }
    public void Dispose() { }
}
