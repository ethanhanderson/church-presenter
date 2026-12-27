using System.Collections.Concurrent;
using System.Runtime.InteropServices.WindowsRuntime;
using ChurchPresenter.Data;
using Windows.Media.Capture;
using Windows.Media.Capture.Frames;
using Windows.Media.Core;
using Windows.Media.MediaProperties;

namespace ChurchPresenter.Controls.Rendering;

/// <summary>
/// The picture of a video input, as a source for a player. A camera is on from here until Dispose. Make and dispose it on the UI thread.
/// It never uses a microphone: the sound of an input is an <see cref="AudioInput"/>.
/// </summary>
sealed partial class InputFeed : IDisposable
{
    /// <summary>Says why an input has no picture or no sound, in words for the operator.</summary>
    public sealed class Problem(string message) : Exception(message);

    /// <summary>The user or Windows refused the camera. To ask again and again does not help.</summary>
    public const string Refused = "Windows does not let ChurchPresenter use the camera. Turn it on in Windows Settings, Privacy & security, Camera";

    MediaCapture? _capture;
    TestSignal? _signal;
    public required MediaSource Source { get; init; }

    /// <param name="shared">Uses the camera together with another app, with the picture size that the other app chose.</param>
    /// <param name="lost">Runs on any thread when the camera stops.</param>
    public static async Task<InputFeed> OpenAsync(VideoInput input, bool shared, Action<string> lost)
    {
        if (input.Source == VideoSource.TestPicture) { var signal = new TestSignal(); return new() { _signal = signal, Source = MediaSource.CreateFromMediaStreamSource(signal.Stream) }; }
        if (input.Device.Length == 0 && input.DeviceName.Length == 0) throw new Problem("no camera is chosen");
        if (VideoDevices.Match(await VideoDevices.ListAsync(), input) is not { } device) throw new Problem($"{input.DeviceName} is not connected");
        var capture = new MediaCapture();
        try
        {
            await capture.InitializeAsync(new MediaCaptureInitializationSettings
            {
                VideoDeviceId = device.Id, StreamingCaptureMode = StreamingCaptureMode.Video,
                SharingMode = shared ? MediaCaptureSharingMode.SharedReadOnly : MediaCaptureSharingMode.ExclusiveControl,
            });
            var source = capture.FrameSources.Values.Where(s => s.Info.SourceKind == MediaFrameSourceKind.Color)
                .OrderBy(s => s.Info.MediaStreamType switch { MediaStreamType.VideoRecord => 0, MediaStreamType.VideoPreview => 1, _ => 2 }).FirstOrDefault() ?? throw new Problem($"{device.Name} sends no video");
            if (!shared && Best(source.SupportedFormats, f => (f.VideoFormat.Width, f.VideoFormat.Height, f.FrameRate.Denominator == 0 ? 0 : (double)f.FrameRate.Numerator / f.FrameRate.Denominator)) is { } format) await source.SetFormatAsync(format);
            capture.Failed += (_, e) => lost(e.Message.Trim());
            return new() { _capture = capture, Source = MediaSource.CreateFromMediaFrameSource(source) };
        }
        catch (Exception e)
        {
            capture.Dispose();
            throw e as Problem ?? new Problem(e is UnauthorizedAccessException
                ? Refused
                : $"{device.Name} did not start. Another app can have it");
        }
    }

    /// <summary>
    /// The largest picture up to Full HD that is smooth, and of these the smoothest one up to 60 pictures each second. A camera that has no
    /// such picture gives its first one.
    /// </summary>
    internal static T? Best<T>(IEnumerable<T> all, Func<T, (uint Width, uint Height, double Rate)> of) where T : class =>
        all.Select(f => (Format: f, Is: of(f))).Where(f => f.Is is { Width: > 0 and <= 1920, Height: <= 1080, Rate: >= 24 and < 61 })
            .OrderByDescending(f => (long)f.Is.Width * f.Is.Height).ThenByDescending(f => Math.Round(f.Is.Rate)).Select(f => f.Format).FirstOrDefault();

    public void Dispose()
    {
        Source.Dispose();
        _signal?.Dispose();
        _capture?.Dispose();
    }

    /// <summary>
    /// Color bars with a white line that goes from the left to the right in 4 seconds. It starts at the left with the high beep of
    /// <see cref="TestBeep"/>, so the two show how picture and sound come together.
    /// </summary>
    sealed partial class TestSignal : IDisposable
    {
        const int W = 640, H = 360, Rate = 30, Line = 8;
        static readonly uint[] Bars = [0xFFC0C0C0, 0xFFC0C000, 0xFF00C0C0, 0xFF00C000, 0xFFC000C0, 0xFFC00000, 0xFF0000C0];

        public MediaStreamSource Stream { get; }
        readonly byte[] _picture = new byte[W * H * 4];
        /// <summary>The player gives a sample back when it has shown it, so the pictures use the same memory again and again.</summary>
        readonly ConcurrentBag<byte[]> _free = [];
        long _count, _first = -1;

        public TestSignal()
        {
            var pixels = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, uint>(_picture.AsSpan());
            for (int y = 0; y < H; y++) for (int x = 0; x < W; x++) pixels[y * W + x] = y < H * 3 / 4 ? Bars[x * Bars.Length / W] : 0xFF000000 | (uint)(x * 255 / W) * 0x010101;
            var format = VideoEncodingProperties.CreateUncompressed(MediaEncodingSubtypes.Bgra8, W, H);
            (format.FrameRate.Numerator, format.FrameRate.Denominator) = (Rate, 1);
            Stream = new(new VideoStreamDescriptor(format)) { BufferTime = TimeSpan.Zero, IsLive = true };
            Stream.Starting += OnStarting;
            Stream.SampleRequested += OnSample;
        }

        static void OnStarting(MediaStreamSource sender, MediaStreamSourceStartingEventArgs e) => e.Request.SetActualStartPosition(TimeSpan.Zero);

        void OnSample(MediaStreamSource sender, MediaStreamSourceSampleRequestedEventArgs e)
        {
            long n = _count++;
            if (!_free.TryTake(out var bytes)) bytes = new byte[_picture.Length];
            _picture.CopyTo(bytes, 0);
            var pixels = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, uint>(bytes.AsSpan());
            if (_first < 0) _first = (long)Math.Round(FrameClock.Now * Rate);
            int at = (int)((_first + n) % (4 * Rate) * (W - Line) / (4 * Rate - 1));
            for (int y = 0; y < H; y++) pixels.Slice(y * W + at, Line).Fill(0xFFFFFFFF);
            var sample = MediaStreamSample.CreateFromBuffer(bytes.AsBuffer(), TimeSpan.FromSeconds((double)n / Rate));
            sample.Duration = TimeSpan.FromSeconds(1.0 / Rate);
            sample.Processed += (_, _) => _free.Add(bytes);
            e.Request.Sample = sample;
        }

        public void Dispose() { Stream.Starting -= OnStarting; Stream.SampleRequested -= OnSample; }
    }
}
