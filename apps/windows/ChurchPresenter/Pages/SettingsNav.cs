using ChurchPresenter.Data;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Animation;

namespace ChurchPresenter.Pages;

/// <summary>
/// The trail at the top of a settings sub-page, as Windows Settings shows it: "Settings › Audio › Main".
/// Each crumb but the last opens its page again.
/// </summary>
public static class SettingsNav
{
    public sealed record Crumb(string Name, Type Page, object? Parameter = null)
    {
        public override string ToString() => Name;
    }

    public static readonly Crumb Root = new("Settings", typeof(SettingsPage));
    public static readonly Crumb Library = new("Library", typeof(LibrarySettingsPage));
    public static readonly Crumb Media = new("Media", typeof(MediaSettingsPage));
    public static readonly Crumb Inputs = new("Video inputs", typeof(InputsSettingsPage));
    public static readonly Crumb Audio = new("Audio", typeof(AudioSettingsPage));
    public static readonly Crumb Screens = new("Screens", typeof(ScreensSettingsPage));
    public static readonly Crumb Looks = new("Looks", typeof(LooksSettingsPage));
    public static readonly Crumb StageLayouts = new("Stage layouts", typeof(StageLayoutsSettingsPage));
    public static readonly Crumb Groups = new("Groups and labels", typeof(GroupsSettingsPage));
    public static readonly Crumb Shortcuts = new("Keyboard shortcuts", typeof(ShortcutsSettingsPage));
    public static readonly Crumb Midi = new("MIDI", typeof(MidiSettingsPage));
    public static readonly Crumb Remote = new("Remote control", typeof(RemoteSettingsPage));
    public static readonly Crumb Macros = new("Macros", typeof(MacrosSettingsPage));
    public static readonly Crumb Captures = new("Recording and streaming", typeof(CapturesSettingsPage));
    public static Crumb Output(AudioOutput o) => new(o.Title, typeof(AudioOutputPage), o);

    public static Crumb Input(AudioInput i) => new(i.Name, typeof(AudioInputPage), i);
    public static Crumb Input(VideoInput i) => new(i.Name, typeof(InputPage), i);
    public static Crumb Capture(CapturePreset c) => new(c.Name, typeof(CapturePage), c);
    public static Crumb Screen(Screen s) => new(s.Name, typeof(ScreenPage), s);
    public static Crumb Output(OutputPage.Of o) => new(o.Output?.ShortName ?? "Output", typeof(OutputPage), o);

    /// <summary>The pages that a person often needs after this one.</summary>
    public static IReadOnlyList<Crumb> RelatedTo(Type page) =>
        page == typeof(LibrarySettingsPage) ? new[] { Media } :
        page == typeof(MediaSettingsPage) ? new[] { Library, Inputs, Audio } :
        page == typeof(InputsSettingsPage) ? new[] { Audio, Captures } :
        page == typeof(AudioSettingsPage) ? new[] { Inputs, Captures } :
        page == typeof(ScreensSettingsPage) ? new[] { Looks, StageLayouts, Captures } :
        page == typeof(LooksSettingsPage) ? new[] { Screens, Macros } :
        page == typeof(StageLayoutsSettingsPage) ? new[] { Screens } :
        page == typeof(CapturesSettingsPage) ? new[] { Screens, Audio, Macros } :
        page == typeof(GroupsSettingsPage) ? new[] { Shortcuts } :
        page == typeof(ShortcutsSettingsPage) ? new[] { Macros, Midi, Groups } :
        page == typeof(MidiSettingsPage) ? new[] { Macros, Shortcuts, Remote } :
        page == typeof(RemoteSettingsPage) ? new[] { Macros, Midi } : Array.Empty<Crumb>();

    /// <summary>What the search in the title bar can open. Words are other names for it. Part is the card of the Settings page that has it.</summary>
    public sealed record Place(string Name, Type Page, string Words, string? Part = null)
    {
        /// <summary>0 for a name that starts with the text, 1 for a name that has it, 2 for another word; null when it does not fit.</summary>
        public int? Fits(string text) => Name.StartsWith(text, StringComparison.OrdinalIgnoreCase) ? 0 : Name.Contains(text, StringComparison.OrdinalIgnoreCase) ? 1
            : text.Length > 2 && Words.Split(", ").Any(w => w.StartsWith(text, StringComparison.OrdinalIgnoreCase)) ? 2 : null;
    }

    public static readonly Place[] Places =
    {
        new("Screens", typeof(ScreensSettingsPage), "displays, projectors, monitors, test pattern, identify, wall, outputs"),
        new("Looks", typeof(LooksSettingsPage), "layers, layer sets, masks"),
        new("Stage layouts", typeof(StageLayoutsSettingsPage), "confidence monitor, clock"),
        new("Recording and streaming", typeof(CapturesSettingsPage), "stream, record, rtmp, live stream, video file"),
        new("Audio", typeof(AudioSettingsPage), "sound, speakers, microphones, volume, delay, channels, routing, headphones, preview, lobby, click"),
        new("Macros", typeof(MacrosSettingsPage), "triggers, variables, steps, automation"),
        new("Keyboard shortcuts", typeof(ShortcutsSettingsPage), "keys, hotkeys"),
        new("MIDI", typeof(MidiSettingsPage), "pads, pedals, knobs, faders, keyboard, light desk, lights, controller, notes"),
        new("Remote control", typeof(RemoteSettingsPage), "phone, tablet, network, stream deck, controller, api, port, key, wifi, wi-fi"),
        new("Clear groups", typeof(SettingsPage), "clear buttons", "clear"),
        new("Workspaces", typeof(LibrarySettingsPage), "demo, samples, switch, library folder, training"),
        new("Library", typeof(LibrarySettingsPage), "backups, restore, deleted items, missing files, folder"),
        new("Move content to another PC or workspace", typeof(LibrarySettingsPage), "import, export, package, copy, share, transfer, usb"),
        new("Media", typeof(MediaSettingsPage), "unused media, images, videos, clean up"),
        new("Video inputs", typeof(InputsSettingsPage), "cameras, capture cards"),
        new("Groups and labels", typeof(GroupsSettingsPage), "verse, chorus, colors"),
        new("Theme of new presentations", typeof(SettingsPage), "default theme, new songs", "newtheme"),
        new("App theme", typeof(SettingsPage), "dark, light, appearance, colors", "theme"),
        new("Agents", typeof(SettingsPage), "cpres, permissions, live output", "agents"),
        new("About ChurchPresenter", typeof(SettingsPage), "version, error log, crash log, setup, first start, samples", "about"),
    };

    /// <summary>Opens the page where a problem can be put right, on the item that has it.</summary>
    public static void Open(Frame frame, SetupProblem problem)
    {
        // A cue and an item to do have no slides to edit: their menu in the service has what they need.
        if (problem.Item is ServiceItem { HasWords: false } row) { LiveState.Current.SelectedItem = row; MainWindow.Current?.GoTo("show"); return; }
        if (problem.Item is ServiceItem item) { EditPage.Open(item); return; }
        if (problem.Item is Macro m) (MacrosSettingsPage.PendingMacro, MacrosSettingsPage.PendingStep) = (m, problem.Step);
        var to = problem switch
        {
            { Item: Screen s } => Screen(s), { Item: CapturePreset c } => Capture(c), { Item: AudioOutput o } => Output(o), { Item: AudioInput i } => Input(i), { Item: VideoInput i } => Input(i),
            { Area: SetupArea.Screens } => Screens, { Area: SetupArea.Captures } => Captures, { Area: SetupArea.Audio } => Audio, { Area: SetupArea.Inputs } => Inputs,
            { Area: SetupArea.Macros } => Macros, { Area: SetupArea.Shortcuts } => Shortcuts, { Area: SetupArea.Midi } => Midi, { Area: SetupArea.Remote } => Remote, _ => Library,
        };
        Open(frame, to.Page, to.Parameter);
    }

    public static void Show(BreadcrumbBar bar, Frame frame, params Crumb[] trail)
    {
        bar.ItemsSource = trail;
        bar.ItemClicked += (_, a) =>
        {
            if (a.Index < trail.Length - 1) Open(frame, trail[a.Index]);
        };
    }

    /// <summary>The last crumb gets the new name of the item that the page shows.</summary>
    public static void Name(BreadcrumbBar bar, string name)
    {
        if (bar.ItemsSource is Crumb[] trail) bar.ItemsSource = trail.SkipLast(1).Append(trail[^1] with { Name = name }).ToArray();
    }

    public static void Open(Frame frame, Crumb c) =>
        frame.Navigate(c.Page, c.Parameter, new SlideNavigationTransitionInfo { Effect = SlideNavigationTransitionEffect.FromLeft });

    public static void Open(Frame frame, Type page, object? parameter = null) =>
        frame.Navigate(page, parameter, new SlideNavigationTransitionInfo { Effect = SlideNavigationTransitionEffect.FromRight });
}
