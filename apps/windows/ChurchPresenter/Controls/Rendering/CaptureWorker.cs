using System.Runtime.InteropServices;
using Microsoft.Graphics.Canvas;

namespace ChurchPresenter.Controls.Rendering;

/// <summary>What a capture tells about itself. IsRunning is false until a stream reached its server. Problem ends it; Trouble goes away again. Both are empty when all is well.</summary>
sealed record CaptureReport(bool IsRunning, bool IsOver, string Problem, string Trouble, string Place, double Seconds, long Lost);

/// <summary>
/// One recording or stream: it draws a screen on a thread and a graphics device of its own, adds the sound, and gives both to the encoder.
/// It needs no display, so a screen with no output can be recorded. Ensures: no output and no page waits for it; when the graphics card goes
/// away it starts again with the last plan, in a second file; it ends by itself only with a problem, which it tells. The methods work from
/// every thread and return at once.
/// </summary>
sealed class CaptureWorker
{
    /// <summary>In seconds: the longest wait for the first pictures, one part of the sound, and how often it tells about itself.</summary>
    const double Ready = 1, Part = 0.02, Tells = 0.5;

    readonly CaptureFormat _format;
    readonly Func<CaptureTarget> _open;
    readonly IReadOnlyList<CapturedSound> _sounds;
    readonly Action<CaptureReport> _say;
    readonly Thread _thread;
    volatile OutputPlan? _plan;
    volatile bool _stop;
    long _lost;
    double _seconds, _said;

    /// <param name="open">Makes the target on the thread of the capture.</param>
    /// <param name="say">Runs on the thread of the capture.</param>
    public CaptureWorker(string name, CaptureFormat format, Func<CaptureTarget> open, IReadOnlyList<CapturedSound> sounds, Action<CaptureReport> say)
    {
        (_format, _open, _sounds, _say) = (format, open, sounds, say);
        _thread = new Thread(Work) { IsBackground = true, Name = $"Capture {name}", Priority = ThreadPriority.AboveNormal };
        // The device of an audio input is an object of the multithreaded COM.
        _thread.SetApartmentState(ApartmentState.MTA);
        _thread.Start();
    }

    public void Show(OutputPlan plan) => _plan = plan;
    /// <summary>Ends the file or the stream. The report IsOver comes when all is written.</summary>
    public void Stop() => _stop = true;
    public bool Join(int milliseconds) => _thread.Join(milliseconds);

    void Work()
    {
        string problem = "";
        CaptureTarget? target = null;
        // The computer stays awake until this thread ends.
        const uint untilTheEnd = 0x80000000, system = 1;
        SetThreadExecutionState(untilTheEnd | system);
        try
        {
            target = _open();
            int failed = 0;
            while (!_stop && target.Problem.Length == 0)
            {
                double from = FrameClock.Now;
                try { Capture(target); }
                catch (Exception e) when (e is COMException or ObjectDisposedException or InvalidOperationException && !_stop)
                {
                    // The driver was updated, or the card was taken out. Windows needs a moment before there is a device again.
                    if (FrameClock.Now - from > 30) failed = 0;
                    if (++failed > 5) throw;
                    App.LogCrash($"{Thread.CurrentThread.Name} makes its device again", e);
                    Thread.Sleep(200 * failed);
                }
            }
        }
        catch (InputFeed.Problem e) { problem = e.Message; }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            App.LogCrash(Thread.CurrentThread.Name!, e);
            problem = $"the video encoder stopped ({e.Message.TrimEnd('.')})";
        }
        if (target is not null)
        {
            target.End();
            if (problem.Length == 0) problem = target.Problem;
        }
        _say(new(false, true, problem, "", target?.Place ?? "", _seconds, _lost));
        target?.Dispose();
    }

    /// <summary>Captures until the end, a problem of the target, or the loss of the device.</summary>
    void Capture(CaptureTarget target)
    {
        using var device = new CanvasDevice();
        using var painter = new PlanPainter(device);
        using var clock = new LiveSound.Ticks(5);
        using var sound = new CaptureSound(_sounds);
        OutputPlan? drawn = null;
        void Follow() { if (_plan is { } plan && !ReferenceEquals(plan, drawn)) painter.Set(drawn = plan, _format.Width, _format.Height); }

        // The first picture is a whole one: what is on the screen now loads before the start.
        using (var first = new CanvasRenderTarget(device, _format.Width, _format.Height, 96))
            for (double from = FrameClock.Now; !_stop && FrameClock.Now - from < Ready && (drawn is null || !painter.IsReady);)
            {
                Follow();
                using (var ds = first.CreateDrawingSession()) painter.Paint(ds, FrameClock.Now);
                sound.Hear();
                clock.Wait();
            }
        if (_stop) return;

        target.Begin();
        using var encoder = new CaptureEncoder(device, _format, target);
        double start = FrameClock.Now, length = 1.0 / _format.Rate;
        long picture = 0, part = 0, lost = 0;
        var samples = new float[(int)Math.Round(Part * CaptureFormat.SoundRate) * 2];
        while (true)
        {
            sound.Hear();
            double now = FrameClock.Now - start;
            bool ends = _stop || target.Problem.Length > 0;
            // The sound is late by design. At the end it comes up to the last picture.
            while (part * Part + Part <= (ends ? picture * length : now - sound.Late))
            {
                double at = part * Part;
                sound.Mix(samples, start + at, start + at + Part);
                encoder.Add(at, samples);
                part++;
            }
            if (ends) break;
            if (now >= picture * length)
            {
                // The computer was busy for longer than a picture. The next one has the right time, so the sound still fits.
                long late = (long)((now - picture * length) / length);
                (picture, lost) = (picture + late, lost + late);
                Follow();
                encoder.Add(picture * length, ds => painter.Paint(ds, start + picture * length));
                picture++;
                _seconds += (late + 1) * length;
                Interlocked.Exchange(ref _lost, lost + encoder.Lost);
            }
            if (FrameClock.Now - _said > Tells)
            {
                _said = FrameClock.Now;
                _say(new(target.IsReady, false, "", string.Join(". ", new[] { target.Trouble, sound.Trouble }.Where(t => t.Length > 0)), target.Place, _seconds, _lost));
            }
            clock.Wait();
        }
        // A disk that is full takes no end either.
        if (target.Problem.Length == 0) encoder.Finish();
    }

    [DllImport("kernel32.dll")] static extern uint SetThreadExecutionState(uint state);
}
