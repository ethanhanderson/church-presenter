using System.Collections.Concurrent;
using System.Globalization;
using System.Text.RegularExpressions;
using ChurchPresenter.Controls.Rendering;

namespace ChurchPresenter.Data;

/// <summary>What moves a number of a shader. The names are in the stored text.</summary>
public enum FollowSource
{
    /// <summary>There and back again, without an end.</summary>
    Time,
    /// <summary>From the start to the end, and then from the start again.</summary>
    Loop,
    /// <summary>How loud the app plays now, with its video inputs and microphones.</summary>
    Sound,
    /// <summary>How far a timer is.</summary>
    Timer,
    /// <summary>One time, from the moment that the slide goes live.</summary>
    Live,
}

/// <summary>
/// A number that changes by itself, in the place of a fixed one. It is stored as a text, such as "0.2 to 1 with time 4", "0 to 1 with loop
/// 10", "0.3 to 0.8 with sound", "0 to 1 with timer Countdown" and "0 to 1 with live 1.5". It never changes, so a plan can hold it.
/// </summary>
/// <param name="From">The value at the start, in silence, or before the slide is live.</param>
/// <param name="Seconds">How long one round of Time or Loop takes, or the way of Live.</param>
/// <param name="Timer">The name of the timer.</param>
public sealed partial record Follow(FollowSource Source, double From, double To, double Seconds = 0, string Timer = "")
{
    public const double Shortest = 0.05, Longest = 3600;

    /// <summary>The time of <see cref="FrameClock"/> when the slide went live. It is only in a plan. Without it, Live is at its end.</summary>
    public double? Began { get; init; }

    static readonly ConcurrentDictionary<string, Follow?> _read = new();

    /// <summary>Reads a value; null when it is a fixed one.</summary>
    public static Follow? Of(string? text)
    {
        if (text is null || !text.Contains(" with ", StringComparison.Ordinal)) return null;
        if (_read.TryGetValue(text, out var known)) return known;
        if (_read.Count > 1000) _read.Clear();
        return _read[text] = Read(text);
    }

    static Follow? Read(string text)
    {
        if (Form().Match(text) is not { Success: true } m || ShaderCode.Number(m.Groups["from"].Value) is not { } from || ShaderCode.Number(m.Groups["to"].Value) is not { } to) return null;
        var rest = m.Groups["rest"].Value.Trim();
        if (!Enum.TryParse<FollowSource>(m.Groups["source"].Value, true, out var source)) return null;
        if (source == FollowSource.Sound) return rest.Length == 0 ? new(source, from, to) : null;
        if (source == FollowSource.Timer) return rest.Length > 0 ? new(source, from, to, 0, rest) : null;
        var parts = rest.Split(" at ");
        if (ShaderCode.Number(parts[0]) is not (>= Shortest and <= Longest and var seconds)) return null;
        return new(source, from, to, seconds) { Began = parts.Length > 1 ? ShaderCode.Number(parts[1]) : null };
    }

    public override string ToString() => $"{Text(From)} to {Text(To)} with {Source.ToString().ToLowerInvariant()}" + Source switch
    {
        FollowSource.Sound => "", FollowSource.Timer => $" {Timer}", _ => $" {Text(Seconds)}{(Began is { } at ? $" at {Text(at)}" : "")}",
    };
    static string Text(double n) => Math.Round(n, 4).ToString(CultureInfo.InvariantCulture);

    /// <summary>The value at a time of <see cref="FrameClock"/>. Works from every thread.</summary>
    public double At(double time) => From + (To - From) * Source switch
    {
        FollowSource.Time => 0.5 - 0.5 * Math.Cos(2 * Math.PI * time / Seconds),
        FollowSource.Loop => time / Seconds - Math.Floor(time / Seconds),
        FollowSource.Sound => LiveSignals.Sound,
        FollowSource.Timer => LiveSignals.TimerAt(Timer, time),
        _ => Began is not { } began ? 1 : Math.Clamp((time - began) / Seconds, 0, 1) is var t ? t * t * (3 - 2 * t) : 1,
    };

    /// <summary>What it is in words, for a tool tip.</summary>
    public string Words => Source switch
    {
        FollowSource.Time => $"Goes from {Text(From)} to {Text(To)} and back in {Text(Seconds)} s",
        FollowSource.Loop => $"Goes from {Text(From)} to {Text(To)} each {Text(Seconds)} s",
        FollowSource.Sound => $"Follows the sound, from {Text(From)} to {Text(To)}",
        FollowSource.Timer => $"Follows the timer {Timer}, from {Text(From)} to {Text(To)}",
        _ => $"Goes from {Text(From)} to {Text(To)} in {Text(Seconds)} s when it goes live",
    };

    [GeneratedRegex(@"^\s*(?<from>-?[\d.]+)\s+to\s+(?<to>-?[\d.]+)\s+with\s+(?<source>[A-Za-z]+)(?<rest>\s.*)?$")] private static partial Regex Form();
}

/// <summary>
/// The numbers of now that a <see cref="Follow"/> reads while an output draws. Whoever makes a number puts it here; readers get the last
/// one. Each part works from every thread and never waits.
/// </summary>
public static class LiveSignals
{
    static readonly ConcurrentDictionary<object, double> _loud = new();
    /// <summary>What each sound on Main plays: how loud its two sides are, and the channels of the app that they go to.</summary>
    static readonly ConcurrentDictionary<object, (double Left, double Right, (int Side, int Channel)[] Into)> _room = new();

    /// <summary>How loud it is now, from 0 to 1.</summary>
    public static double Sound
    {
        get
        {
            double most = 0;
            foreach (var (_, peak) in _loud) most = Math.Max(most, peak);
            // The eye sees the beat best over the loudest 40 decibels.
            return most <= 0 ? 0 : Math.Clamp(1 + 20 * Math.Log10(most) / 40, 0, 1);
        }
    }

    /// <summary>Something plays on Main, also when it is silent now or muted.</summary>
    public static bool IsRoomOn => !_room.IsEmpty;
    /// <summary>The level of the loudest sound in one channel of the app on Main, from 0 (-60 dB) to 100 (0 dB). The channels count from 1.</summary>
    public static double RoomLevel(int channel)
    {
        double most = 0;
        foreach (var (_, sound) in _room)
            foreach (var (side, into) in sound.Into)
                if (into == channel) most = Math.Max(most, side == 0 ? sound.Left : sound.Right);
        return Scale(most);
    }
    /// <summary>A sound on Main started or ended. It comes on the thread of that sound.</summary>
    public static event Action? RoomChanged;

    /// <summary>The place of a sample from 0 to 1 on the scale of a level meter.</summary>
    public static double Scale(double peak) => Math.Clamp(100 + 100 / 60.0 * 20 * Math.Log10(Math.Max(1e-6, peak)), 0, 100);

    /// <summary>Requires: one thread for each source, which calls <see cref="End"/> after its last sample.</summary>
    /// <param name="left">The largest sample that its left side plays now, from 0 to 1.</param>
    /// <param name="room">The channels of the app that each side goes to on Main, or null when it does not play on Main. A side is 0 for left and 1 for right.</param>
    public static void Loud(object source, double left, double right, (int Side, int Channel)[]? room)
    {
        double peak = Math.Max(left, right);
        if (peak >= 0.001) _loud[source] = peak; else _loud.TryRemove(source, out _);
        bool was = _room.ContainsKey(source);
        if (room is not null) _room[source] = (left, right, room); else _room.TryRemove(source, out _);
        if (was != room is not null) RoomChanged?.Invoke();
    }
    public static void End(object source) => Loud(source, 0, 0, null);

    /// <summary>A timer at one moment, and how it goes on from there.</summary>
    readonly record struct Way(double Part, double At, double PerSecond) { public double Of(double time) => Math.Clamp(Part + (time - At) * PerSecond, 0, 1); }
    static readonly ConcurrentDictionary<string, Way> _timers = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>How far a timer is, from 0 to 1. One that nobody knows is at 0.</summary>
    public static double TimerAt(string name, double time) => _timers.TryGetValue(name, out var way) ? way.Of(time) : 0;

    /// <summary>A timer counts in whole seconds. The way goes on evenly between them, so a second that comes a little late changes nothing.</summary>
    /// <param name="perSecond">0 for a timer that stands still.</param>
    public static void Timer(string name, double part, double perSecond)
    {
        double now = FrameClock.Now;
        if (_timers.TryGetValue(name, out var was) && was.PerSecond == perSecond && (perSecond == 0 ? was.Part == part : Math.Abs(was.Of(now) - part) < 0.8 * perSecond)) return;
        _timers[name] = new(part, now, perSecond);
    }
}
