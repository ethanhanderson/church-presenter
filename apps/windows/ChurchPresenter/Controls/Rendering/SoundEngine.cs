using System.Runtime.InteropServices;

namespace ChurchPresenter.Controls.Rendering;

/// <summary>The sound device is not there, or it stopped.</summary>
sealed class SoundDeviceException(int result) : Exception($"The sound device gives the error 0x{result:X8}")
{
    public static void Check(int result) { if (result < 0) throw new SoundDeviceException(result); }
}

/// <summary>
/// XAudio2 on one sound device. It is a part of Windows, and it mixes on a thread that a garbage collection of the app does not stop.
/// Each sound has an engine of its own, and Windows adds them up.
/// </summary>
sealed unsafe class SoundEngine : IDisposable
{
    /// <summary>The device that was asked for. The engine is on the Windows default when that one does not open.</summary>
    public string? Wanted { get; private init; }
    /// <summary>The device that was asked for did not open, and this is another one.</summary>
    public bool IsSubstitute { get; private init; }
    public int Channels { get; }
    public int Rate { get; }
    internal readonly nint Handle;
    readonly nint _master;

    /// <summary>Throws: SoundDeviceException when no device opens, not the Windows default either.</summary>
    public static SoundEngine Open(string? device)
    {
        if (device is null) return new(null);
        try { return new(device) { Wanted = device }; }
        catch (SoundDeviceException) { return new(null) { Wanted = device, IsSubstitute = true }; }
    }

    SoundEngine(string? device)
    {
        const int Media = 11;
        SoundDeviceException.Check(XAudio2Create(out Handle, 0, 0));
        nint master = 0;
        int result;
        // Without a device, the engine follows the default of Windows. The app counts two channels there, and Windows gives them their place.
        fixed (char* name = device)
            result = ((delegate* unmanaged<nint, nint*, uint, uint, uint, char*, nint, int, int>)Method(Handle, 7))(Handle, &master, device is null ? 2u : 0u, 0, 0, name, 0, Media);
        if (result < 0) { Marshal.Release(Handle); throw new SoundDeviceException(result); }
        _master = master;
        Details details;
        ((delegate* unmanaged<nint, Details*, void>)Method(master, 0))(master, &details);
        (Channels, Rate) = ((int)details.Channels, (int)details.Rate);
    }

    /// <summary>Seconds from a sample that the engine takes until it is heard.</summary>
    public double Latency
    {
        get
        {
            Performance now;
            ((delegate* unmanaged<nint, Performance*, void>)Method(Handle, 11))(Handle, &now);
            return now.Latency / (double)Rate;
        }
    }

    public void Dispose()
    {
        ((delegate* unmanaged<nint, void>)Method(_master, 18))(_master);
        Marshal.Release(Handle);
    }

    internal static nint Method(nint thing, int number) => (*(nint**)thing)[number];

    // The structures of XAudio2 have no space between their fields.
    [StructLayout(LayoutKind.Sequential, Pack = 1)] struct Details { public uint Creation, Active, Channels, Rate; }
    [StructLayout(LayoutKind.Sequential, Pack = 1)] struct Performance { public ulong Cycles, AllCycles; public uint Least, Most, Memory, Latency, Glitches, Sources, AllSources, Mixes, Resamplers, Filters, XmaSources, XmaStreams; }

    [DllImport("xaudio2_9.dll")] static extern int XAudio2Create(out nint engine, uint flags, uint processor);
}

/// <summary>One sound in an engine: it takes blocks of samples and plays them one after the other. One thread uses it.</summary>
sealed unsafe class SoundVoice : IDisposable
{
    readonly nint _voice;
    readonly int _channels, _deviceChannels, _blocks, _size;
    /// <summary>The engine reads the blocks while they play, so they are not in the memory that .NET moves.</summary>
    readonly float* _memory;
    int _slot;

    /// <param name="blocks">One more than ever waits at the same time, at least.</param>
    /// <param name="size">The numbers of one block.</param>
    /// <param name="rate">The samples of the sound each second, or 0 for as many as the device plays. The engine converts them.</param>
    public SoundVoice(SoundEngine engine, int channels, int blocks, int size, int rate = 0)
    {
        (_channels, _deviceChannels, _blocks, _size) = (channels, engine.Channels, blocks, size);
        if (rate == 0) rate = engine.Rate;
        var format = new Format { Tag = 3, Channels = (ushort)channels, Rate = (uint)rate, BytesPerSecond = (uint)(rate * channels * sizeof(float)), Align = (ushort)(channels * sizeof(float)), Bits = 32 };
        nint voice = 0;
        SoundDeviceException.Check(((delegate* unmanaged<nint, nint*, Format*, uint, float, nint, nint, nint, int>)SoundEngine.Method(engine.Handle, 5))(engine.Handle, &voice, &format, 0, 1.05f, 0, 0, 0));
        _voice = voice;
        _memory = (float*)NativeMemory.Alloc((nuint)blocks * (nuint)size, sizeof(float));
    }

    /// <summary>The blocks that did not play to their end yet.</summary>
    public int Queued => (int)Now.Queued;
    /// <summary>The samples that the engine took.</summary>
    public long Played => (long)Now.Played;
    State Now { get { State now; ((delegate* unmanaged<nint, State*, uint, void>)SoundEngine.Method(_voice, 25))(_voice, &now, 0); return now; } }

    public double Volume { set => SoundDeviceException.Check(((delegate* unmanaged<nint, float, uint, int>)SoundEngine.Method(_voice, 12))(_voice, (float)Math.Clamp(value, 0, 1), 0)); }
    /// <summary>1 for the speed of the file.</summary>
    public double Speed { set => SoundDeviceException.Check(((delegate* unmanaged<nint, float, uint, int>)SoundEngine.Method(_voice, 26))(_voice, (float)value, 0)); }

    /// <param name="levels">See <see cref="SoundPath.Levels"/>.</param>
    public void SetLevels(float[] levels)
    {
        fixed (float* first = levels)
            SoundDeviceException.Check(((delegate* unmanaged<nint, nint, uint, uint, float*, uint, int>)SoundEngine.Method(_voice, 16))(_voice, 0, (uint)_channels, (uint)_deviceChannels, first, 0));
    }

    public void Add(ReadOnlySpan<float> samples)
    {
        var to = _memory + (long)_slot * _size;
        samples.CopyTo(new(to, _size));
        _slot = (_slot + 1) % _blocks;
        var block = new Block { Bytes = (uint)(samples.Length * sizeof(float)), Data = to };
        SoundDeviceException.Check(((delegate* unmanaged<nint, Block*, nint, int>)SoundEngine.Method(_voice, 21))(_voice, &block, 0));
    }

    /// <summary>The samples from this one on, counted from the first one that was added. Requires: no later block took their place yet.</summary>
    public void Read(long from, Span<float> to)
    {
        while (to.Length > 0)
        {
            long at = from * _channels;
            int into = (int)(at % _size), count = Math.Min(to.Length, _size - into);
            new ReadOnlySpan<float>(_memory + at / _size % _blocks * _size + into, count).CopyTo(to);
            to = to[count..];
            from += count / _channels;
        }
    }

    public void Start() => SoundDeviceException.Check(((delegate* unmanaged<nint, uint, uint, int>)SoundEngine.Method(_voice, 19))(_voice, 0, 0));

    /// <summary>The engine is done with the memory when this method of it comes back.</summary>
    public void Dispose()
    {
        ((delegate* unmanaged<nint, void>)SoundEngine.Method(_voice, 18))(_voice);
        NativeMemory.Free(_memory);
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)] struct State { public nint Context; public uint Queued; public ulong Played; }
    [StructLayout(LayoutKind.Sequential, Pack = 1)] struct Block { public uint Flags, Bytes; public float* Data; public uint From, Length, LoopFrom, LoopLength, LoopCount; public nint Context; }
    [StructLayout(LayoutKind.Sequential, Pack = 2)] struct Format { public ushort Tag, Channels; public uint Rate, BytesPerSecond; public ushort Align, Bits, Extra; }
}
