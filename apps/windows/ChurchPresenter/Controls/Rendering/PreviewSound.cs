using ChurchPresenter.Data;
using Microsoft.UI.Dispatching;

namespace ChurchPresenter.Controls.Rendering;

/// <summary>
/// Plays one file of the bins on Preview, so the operator hears it before the room does. Ensures: the live state does not know about it, no
/// screen moves with it, and no recording has it. Without a device for Preview it is silent. UI thread.
/// </summary>
static class PreviewSound
{
    static MixedSound? _sound;
    static bool _hasEnded;

    public static BinItem? Item { get; private set; }
    public static bool IsPlaying { get; private set; }
    /// <summary>The problem of a video that has a picture only. Nothing is wrong with it.</summary>
    public const string NoSound = "This video has no sound.";
    /// <summary>Why the file does not play; empty when it does.</summary>
    public static string Problem { get; private set; } = "";
    public static double Position => _hasEnded ? Item?.Seconds ?? 0 : _sound?.Position ?? 0;

    /// <summary>It started, ended or failed.</summary>
    public static event Action? Changed;

    static AudioOutput Output => AudioSetup.Current.Output("preview");

    /// <summary>True for a file that can have a sound.</summary>
    public static bool CanPlay(BinItem item) => item is { File.Length: > 0, IsMissing: false, Content: null, Kind: MediaKind.Audio or MediaKind.Video };

    /// <summary>Starts the file at its start. Requires: <see cref="CanPlay"/>.</summary>
    public static void Start(BinItem item)
    {
        Stop();
        var queue = DispatcherQueue.GetForCurrentThread();
        var sound = _sound = PlayerFiles.Hear(item).First;
        void On(Action act) => queue.TryEnqueue(() => { if (_sound == sound) { act(); Changed?.Invoke(); } });
        sound.Ended += () => On(() => (_hasEnded, IsPlaying) = (true, false));
        sound.Failed += e => On(() => (Problem, IsPlaying) = (e?.HResult == SoundFile.NoSound ? NoSound : $"It cannot play: {PlayerFiles.Why(item, e)}.", false));
        (Item, IsPlaying) = (item, true);
        Follow();
        Changed?.Invoke();
    }

    public static void Toggle()
    {
        if (_sound is null || Problem.Length > 0) return;
        if (_hasEnded) Seek(0);
        IsPlaying = !IsPlaying;
        Follow();
        Changed?.Invoke();
    }

    public static void Seek(double seconds)
    {
        _hasEnded = false;
        _sound?.Seek(seconds);
    }

    public static void Stop()
    {
        _sound?.Dispose();
        (_sound, Item, IsPlaying, _hasEnded, Problem) = (null, null, false, false, "");
    }

    /// <summary>Takes the volume, the device and the routes of Preview as they are now.</summary>
    public static void Follow()
    {
        if (_sound is { } sound && Item is { } item) sound.Wish = new(IsPlaying, false, Math.Clamp(item.Volume * AudioSetup.LevelOf(Output), 0, 1), 0, SoundPath.Of(Output, 0));
    }
}
