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
    public static readonly Crumb LayerSets = new("Looks and layer sets", typeof(LayerSetsSettingsPage));
    public static readonly Crumb StageLayouts = new("Stage layouts", typeof(StageLayoutsSettingsPage));
    public static readonly Crumb Groups = new("Groups and labels", typeof(GroupsSettingsPage));
    public static readonly Crumb Shortcuts = new("Keyboard shortcuts", typeof(ShortcutsSettingsPage));
    public static readonly Crumb Macros = new("Macros", typeof(MacrosSettingsPage));
    public static readonly Crumb Captures = new("Recording and streaming", typeof(CapturesSettingsPage));
    public static Crumb Output(AudioOutput o) => new(o.Title, typeof(AudioOutputPage), o);

    public static Crumb Input(AudioInput i) => new(i.Name, typeof(AudioInputPage), i);
    public static Crumb Input(VideoInput i) => new(i.Name, typeof(InputPage), i);
    public static Crumb Capture(CapturePreset c) => new(c.Name, typeof(CapturePage), c);
    public static Crumb Screen(Screen s) => new(s.Name, typeof(ScreenPage), s);
    public static Crumb Output(OutputPage.Of o) => new(o.Output?.ShortName ?? "Output", typeof(OutputPage), o);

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
