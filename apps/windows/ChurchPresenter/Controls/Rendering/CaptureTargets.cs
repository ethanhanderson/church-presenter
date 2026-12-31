using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;

namespace ChurchPresenter.Controls.Rendering;

/// <summary>
/// Where the MP4 of a capture goes while the encoder writes it. Ensures: a write never throws and never waits for a network, because it
/// comes from the encoder. What goes wrong is in <see cref="Problem"/>. The thread of the capture uses it.
/// </summary>
abstract class CaptureTarget : Stream
{
    long _at, _length;
    volatile string _problem = "";

    /// <summary>Why the capture cannot go on, in words for the operator. Empty while it can.</summary>
    public string Problem { get => _problem; protected set => _problem = value; }
    /// <summary>Something can arrive: a stream reached its server.</summary>
    public virtual bool IsReady => true;
    /// <summary>Why nothing arrives now. The target tries again by itself. Empty while all is well.</summary>
    public virtual string Trouble => "";
    /// <summary>What the operator can look for later: the file.</summary>
    public virtual string Place => "";

    /// <summary>A new MP4 starts here.</summary>
    public virtual void Begin() => (_at, _length) = (0, 0);
    /// <summary>The MP4 is complete. Returns when what is left has gone out, or after a few seconds.</summary>
    public abstract void End();
    protected abstract void Put(long at, ReadOnlySpan<byte> bytes);
    protected virtual int Get(long at, Span<byte> to) => 0;

    public sealed override void Write(ReadOnlySpan<byte> bytes)
    {
        if (_problem.Length == 0) Put(_at, bytes);
        _at += bytes.Length;
        _length = Math.Max(_length, _at);
    }
    public sealed override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));
    public sealed override int Read(Span<byte> to) { int read = _problem.Length == 0 ? Get(_at, to) : 0; _at += read; return read; }
    public sealed override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));
    public sealed override long Seek(long offset, SeekOrigin origin) => _at = offset + origin switch { SeekOrigin.Begin => 0, SeekOrigin.Current => _at, _ => _length };
    public sealed override bool CanRead => true;
    public sealed override bool CanSeek => true;
    public sealed override bool CanWrite => true;
    public sealed override long Length => _length;
    public sealed override long Position { get => _at; set => _at = value; }
    public sealed override void Flush() { }
    public sealed override void SetLength(long value) => _length = value;
}

/// <summary>A file in a folder. When the capture must start again, it goes on in a second file, because the first one is good up to there.</summary>
sealed class FileTarget(string folder, string name, CaptureFormat format) : CaptureTarget
{
    /// <summary>In seconds: the room below which it warns, and how often it looks.</summary>
    const double Little = 600, Looks = 10;

    FileStream? _file;
    string _place = "", _trouble = "";
    double _looked = double.NegativeInfinity;
    public override string Trouble => _trouble;
    public override string Place => _place;

    /// <exception cref="InputFeed.Problem">The folder takes no file.</exception>
    public override void Begin()
    {
        base.Begin();
        End();
        try
        {
            Directory.CreateDirectory(folder);
            for (int n = 1; ; n++)
            {
                _place = Path.Combine(folder, n == 1 ? $"{name}.mp4" : $"{name} ({n}).mp4");
                if (File.Exists(_place)) continue;
                // Others can read it, so a person can copy or watch it while it grows.
                _file = new(_place, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.Read, 1 << 20);
                return;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { throw new InputFeed.Problem($"the folder {folder} takes no file: {Why(e)}"); }
    }

    protected override void Put(long at, ReadOnlySpan<byte> bytes)
    {
        try { _file!.Position = at; _file.Write(bytes); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Problem = Why(e); }
        if (FrameClock.Now - _looked < Looks) return;
        _looked = FrameClock.Now;
        double room = RoomFor(folder, format.VideoBits + format.SoundBits);
        _trouble = room >= Little ? "" : room < 60 ? "the disk is full in less than a minute" : $"the disk is full in {room / 60:0} minutes";
    }

    protected override int Get(long at, Span<byte> to)
    {
        try { _file!.Position = at; return _file.Read(to); }
        catch (IOException e) { Problem = Why(e); return 0; }
    }

    public override void End()
    {
        try { _file?.Dispose(); }
        catch (IOException e) { Problem = Why(e); }
        _file = null;
    }

    static string Why(Exception e) => (uint)e.HResult is 0x80070070 or 0x80070027 ? "the disk is full" : e.Message.TrimEnd('.');

    /// <summary>Seconds that fit on the disk of a folder, or infinity when nobody can say.</summary>
    public static double RoomFor(string folder, double bitsPerSecond)
    {
        try { return new DriveInfo(Path.GetFullPath(folder)).AvailableFreeSpace * 8 / bitsPerSecond; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { return double.PositiveInfinity; }
    }

    /// <summary>A name that Windows takes for a file.</summary>
    public static string NameOf(string text) => string.Join("-", text.Split(Path.GetInvalidFileNameChars())).Trim(' ', '.') is { Length: > 0 } name ? name : "Recording";
}

/// <summary>
/// A stream to a server with RTMP or RTMPS, as the large video services take it. A task of its own sends, at the speed of the clock. When
/// the connection breaks, it connects again, for as long as the capture runs, and goes on with the next whole picture. Ensures: the key is in no
/// message of this class.
/// </summary>
sealed class StreamTarget : CaptureTarget
{
    /// <summary>In seconds: how much can wait for a slow network, the first and the longest pause before the next try, and the longest wait for an answer.</summary>
    const double Longest = 10, FirstPause = 1, LongestPause = 10, Answer = 10;

    /// <summary>The server heard us and said no. To ask again and again does not help before the first success.</summary>
    sealed class Refused(string message) : Exception(message);

    /// <summary>A sample, and the file that says how to decode it.</summary>
    sealed record Waiting(Mp4Fragments From, CodedSample Sample);

    readonly Uri _server;
    readonly string _key;
    readonly CaptureFormat _format;
    readonly LinkedList<Waiting> _queue = new();
    readonly SemaphoreSlim _more = new(0);
    readonly CancellationTokenSource _stop = new();
    readonly Task _work;
    Mp4Fragments _from = new();
    volatile string _trouble = "";
    volatile bool _sends, _ended, _worked;

    public override bool IsReady => _worked;
    public override string Trouble => _trouble;
    /// <summary>Raised on any thread when <see cref="Trouble"/> or the problem changed.</summary>
    public event Action? Changed;

    /// <exception cref="InputFeed.Problem">The address is none of RTMP.</exception>
    public StreamTarget(string server, string key, CaptureFormat format)
    {
        _server = Check(server) ?? throw new InputFeed.Problem($"it needs {WhyNot(server)}");
        if (key.Trim().Length == 0) throw new InputFeed.Problem("the stream key is missing");
        (_key, _format) = (key.Trim(), format);
        _work = Task.Run(WorkAsync);
    }

    /// <summary>The address when it is one that a stream can go to, or null.</summary>
    public static Uri? Check(string server) =>
        Uri.TryCreate(server.Trim(), UriKind.Absolute, out var uri) && uri.Scheme is "rtmp" or "rtmps" && uri!.Host.Length > 0 && uri.AbsolutePath.Trim('/').Length > 0 ? uri : null;

    /// <summary>What is wrong with an address, in words that follow "needs"; empty when it is good.</summary>
    public static string WhyNot(string server)
    {
        server = server.Trim();
        if (Check(server) is not null) return "";
        if (server.Length == 0) return "a server address";
        if (!server.StartsWith("rtmp://", StringComparison.OrdinalIgnoreCase) && !server.StartsWith("rtmps://", StringComparison.OrdinalIgnoreCase)) return "a server address that starts with rtmp:// or rtmps://";
        return "the whole server address, with the part after the name of the server, such as /live2 or /app";
    }

    // ---- The thread of the capture ----

    public override void Begin() { base.Begin(); _from = new(); }

    protected override void Put(long at, ReadOnlySpan<byte> bytes)
    {
        // At its end, a file gets its length near its start. A stream is past that.
        if (at < Length) return;
        try
        {
            foreach (var s in _from.Feed(bytes)) Add(new(_from, s));
        }
        catch (InvalidDataException e) { Problem = e.Message; }
    }

    void Add(Waiting next)
    {
        lock (_queue)
        {
            // Without a connection only the newest whole picture and what follows it are of use.
            bool slow = _sends && _queue.First is { } first && first.Value.From == next.From && next.Sample.Time - first.Value.Sample.Time > Longest;
            if (next.Sample is { IsPicture: true, IsKey: true } && (!_sends || slow)) _queue.Clear();
            if (slow) Say("the network is too slow, so parts of the stream are missing");
            _queue.AddLast(next);
        }
        _more.Release();
    }

    public override void End()
    {
        _ended = true;
        _more.Release();
        if (!_work.Wait(TimeSpan.FromSeconds(4))) { _stop.Cancel(); _work.Wait(TimeSpan.FromSeconds(2)); }
    }

    void Say(string trouble) { if (_trouble == trouble) return; _trouble = trouble; Changed?.Invoke(); }

    // ---- The task that sends ----

    async Task WorkAsync()
    {
        double pause = FirstPause;
        while (!_ended && !_stop.IsCancellationRequested)
        {
            try
            {
                using var net = new TcpClient { NoDelay = true };
                using var over = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
                over.CancelAfter(TimeSpan.FromSeconds(Answer));
                await net.ConnectAsync(_server.Host, _server.Port > 0 ? _server.Port : _server.Scheme == "rtmps" ? 443 : 1935, over.Token);
                Stream line = net.GetStream();
                if (_server.Scheme == "rtmps")
                {
                    var safe = new SslStream(line);
                    await safe.AuthenticateAsClientAsync(new SslClientAuthenticationOptions { TargetHost = _server.Host }, over.Token);
                    line = safe;
                }
                await using var closes = line;
                var link = new RtmpLink(line);
                await link.GreetAsync(false, over.Token);
                using var session = new Session(link, _stop.Token);
                await session.PublishAsync(_server, _key, over.Token);
                over.CancelAfter(Timeout.InfiniteTimeSpan);
                (_worked, pause) = (true, FirstPause);
                _sends = true;
                Say("");
                await SendAsync(session);
                await session.LeaveAsync(_key);
                return;
            }
            catch (Refused e) when (!_worked) { Problem = Hide($"the server refused the stream: {e.Message}"); Changed?.Invoke(); return; }
            catch (AuthenticationException) when (!_worked) { Problem = "the server has no valid certificate"; Changed?.Invoke(); return; }
            catch (OperationCanceledException) when (_stop.IsCancellationRequested) { return; }
            catch (Exception e) when (e is IOException or SocketException or OperationCanceledException or InvalidDataException or Refused or AuthenticationException or ArgumentException or IndexOutOfRangeException)
            {
                Say(Hide(e switch
                {
                    SocketException { SocketErrorCode: SocketError.HostNotFound or SocketError.NoData or SocketError.TryAgain } => $"there is no server {_server.Host}, or no internet",
                    Refused => $"the server refused the stream: {e.Message}",
                    _ => _worked ? "the connection broke" : $"{_server.Host} does not answer",
                }));
            }
            _sends = false;
            for (double waited = 0; waited < pause && !_ended; waited += 0.1) await Task.Delay(100, CancellationToken.None);
            pause = Math.Min(pause * 2, LongestPause);
        }
    }

    string Hide(string text) => text.Replace(_key, "(key)", StringComparison.OrdinalIgnoreCase);

    /// <summary>Sends what the encoder makes until the end of the capture.</summary>
    async Task SendAsync(Session session)
    {
        Mp4Fragments? setup = null;
        double from = 0, began = 0, stamp = 0;
        while (true)
        {
            session.Check();
            if (await TakeAsync() is not { } next) return;
            var s = next.Sample;
            if (next.From != setup)
            {
                // A stream starts with a whole picture.
                if (s is not { IsPicture: true, IsKey: true }) continue;
                if (setup is null) await session.DescribeAsync(_format);
                setup = next.From;
                await session.SetupAsync(setup, Stamp(stamp));
                (from, began) = (s.Time - stamp, FrameClock.Now - stamp);
            }
            double at = s.Time - from;
            // The file grows in steps of a second. The server gets the pictures one after the other, as they were taken.
            if (began + at - FrameClock.Now is > 0.002 and var early && !_ended) await Task.Delay(TimeSpan.FromSeconds(Math.Min(early, 2)), _stop.Token);
            await session.SendAsync(s, Stamp(Math.Max(0, at)));
            stamp = Math.Max(stamp, at + 1.0 / _format.Rate);
        }
        static uint Stamp(double seconds) => (uint)Math.Round(seconds * 1000);
    }

    /// <summary>The next sample, or null at the end of the capture.</summary>
    async Task<Waiting?> TakeAsync()
    {
        while (true)
        {
            lock (_queue)
            {
                if (_queue.First is { } first) { _queue.RemoveFirst(); return first.Value; }
                if (_ended) return null;
            }
            await _more.WaitAsync(TimeSpan.FromSeconds(1), _stop.Token);
        }
    }

    protected override void Dispose(bool disposing) { if (disposing) _stop.Cancel(); base.Dispose(disposing); }

    /// <summary>One connection that the server took. A second task reads what the server says.</summary>
    sealed class Session : IDisposable
    {
        readonly RtmpLink _link;
        readonly CancellationTokenSource _over;
        readonly SemaphoreSlim _turn = new(1);
        readonly Dictionary<double, TaskCompletionSource<List<object?>>> _asked = [];
        readonly TaskCompletionSource _starts = new(TaskCreationOptions.RunContinuationsAsynchronously);
        readonly Task _reads;
        uint _stream, _window = 2_500_000;
        long _said;

        public Session(RtmpLink link, CancellationToken stop)
        {
            _link = link;
            _over = CancellationTokenSource.CreateLinkedTokenSource(stop);
            _reads = Task.Run(ReadAsync);
        }

        /// <summary>Throws what ended the connection.</summary>
        public void Check() { if (_reads.IsCompleted) { _reads.GetAwaiter().GetResult(); throw new IOException("The server closed the connection."); } }

        async Task ReadAsync()
        {
            try
            {
                while (true)
                {
                    var m = await _link.ReadAsync(_over.Token);
                    if (m.Kind == 5 && m.Body.Length >= 4) _window = Math.Max(1, System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(m.Body));
                    // A ping. The answer has the same time in it.
                    if (m.Kind == 4 && m.Body is [0, 6, _, _, _, _, ..]) { var pong = m.Body[..6]; pong[1] = 7; await PutAsync(2, new(4, 0, 0, pong)); }
                    if (m.Kind is 20 or 17) Hear(RtmpLink.Unpack(m.Kind == 17 ? m.Body.AsSpan(1) : m.Body));
                    if (_link.Read - _said < _window / 2) continue;
                    _said = _link.Read;
                    var count = new byte[4];
                    System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(count, (uint)_said);
                    await PutAsync(2, new(3, 0, 0, count));
                }
            }
            catch (Exception e)
            {
                lock (_asked) foreach (var a in _asked.Values) a.TrySetException(e);
                _starts.TrySetException(e);
                _ = _starts.Task.Exception;
                throw;
            }
        }

        void Hear(List<object?> words)
        {
            if (words is not [string name, var number, ..]) return;
            if (name is "_result" or "_error" && number is double id)
                lock (_asked)
                    if (_asked.Remove(id, out var asked))
                    {
                        if (name == "_result") asked.TrySetResult(words); else asked.TrySetException(new Refused(Says(words)));
                    }
            if (name != "onStatus" || words is not [_, _, _, Dictionary<string, object?> about, ..]) return;
            if (about.GetValueOrDefault("level") as string == "error") { var no = new Refused(Says(words)); if (!_starts.TrySetException(no)) throw no; }
            else if (about.GetValueOrDefault("code") as string == "NetStream.Publish.Start") _starts.TrySetResult();
        }

        static string Says(List<object?> words) =>
            words.OfType<Dictionary<string, object?>>().Select(d => d.GetValueOrDefault("description") as string ?? d.GetValueOrDefault("code") as string).LastOrDefault(t => t is { Length: > 0 }) ?? "it gave no reason";

        async Task<List<object?>> AskAsync(double id, string name, CancellationToken stop, params object?[] more)
        {
            var asked = new TaskCompletionSource<List<object?>>(TaskCreationOptions.RunContinuationsAsynchronously);
            lock (_asked) _asked[id] = asked;
            await PutAsync(3, new(20, 0, 0, RtmpLink.Pack([name, id, .. more])));
            return await asked.Task.WaitAsync(stop);
        }

        /// <summary>Opens the application of the address and starts to publish.</summary>
        public async Task PublishAsync(Uri server, string key, CancellationToken stop)
        {
            await _link.GrowAsync(stop);
            var app = (server.AbsolutePath.Trim('/') + server.Query);
            await AskAsync(1, "connect", stop, new List<(string, object?)>
            {
                ("app", app), ("type", "nonprivate"), ("flashVer", "FMLE/3.0 (compatible; ChurchPresenter)"),
                ("tcUrl", $"{server.Scheme}://{server.Authority}/{app}"),
            });
            // Old servers want these two, and the others leave them without an answer.
            await PutAsync(3, new(20, 0, 0, RtmpLink.Pack("releaseStream", 2, null, key)));
            await PutAsync(3, new(20, 0, 0, RtmpLink.Pack("FCPublish", 3, null, key)));
            _stream = (await AskAsync(4, "createStream", stop, [null])) is [_, _, _, double number, ..] ? (uint)number : throw new InvalidDataException("The server gave no stream.");
            await PutAsync(3, new(20, _stream, 0, RtmpLink.Pack("publish", 5, null, key, "live")));
            await _starts.Task.WaitAsync(stop);
        }

        public Task DescribeAsync(CaptureFormat f) => PutAsync(4, new(18, _stream, 0, RtmpLink.Pack("@setDataFrame", "onMetaData", new List<(string, object?)>
        {
            ("width", f.Width), ("height", f.Height), ("framerate", f.Rate), ("videocodecid", 7), ("videodatarate", f.VideoBits / 1000),
            ("audiocodecid", 10), ("audiodatarate", f.SoundBits / 1000), ("audiosamplerate", CaptureFormat.SoundRate), ("audiosamplesize", 16), ("audiochannels", 2), ("stereo", true), ("encoder", "ChurchPresenter"),
        })));

        /// <summary>Tells how to decode what follows.</summary>
        public async Task SetupAsync(Mp4Fragments from, uint stamp)
        {
            await PutAsync(6, new(9, _stream, stamp, [0x17, 0, 0, 0, 0, .. from.PictureSetup ?? throw new InvalidDataException("The encoder gave no H.264.")]));
            await PutAsync(5, new(8, _stream, stamp, [0xAF, 0, .. from.SoundSetup ?? throw new InvalidDataException("The encoder gave no AAC.")]));
        }

        public Task SendAsync(CodedSample s, uint stamp)
        {
            if (!s.IsPicture) return PutAsync(5, new(8, _stream, stamp, [0xAF, 1, .. s.Data]));
            int shift = (int)Math.Round(s.Shift * 1000);
            return PutAsync(6, new(9, _stream, stamp, [(byte)(s.IsKey ? 0x17 : 0x27), 1, (byte)(shift >> 16), (byte)(shift >> 8), (byte)shift, .. s.Data]));
        }

        /// <summary>Tells the server that the stream is over, so that viewers do not wait for more.</summary>
        public async Task LeaveAsync(string key)
        {
            await PutAsync(3, new(20, 0, 0, RtmpLink.Pack("FCUnpublish", 6, null, key)));
            await PutAsync(3, new(20, 0, 0, RtmpLink.Pack("deleteStream", 7, null, _stream)));
        }

        async Task PutAsync(int lane, RtmpMessage m)
        {
            await _turn.WaitAsync(_over.Token);
            try { await _link.SendAsync(lane, m, _over.Token); } finally { _turn.Release(); }
        }

        public void Dispose() { _over.Cancel(); _ = _reads.ContinueWith(t => _ = t.Exception, TaskScheduler.Default); }
    }
}
