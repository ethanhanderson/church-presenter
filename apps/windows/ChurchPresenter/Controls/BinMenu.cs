using ChurchPresenter.Controls.Rendering;
using ChurchPresenter.Data;
using ChurchPresenter.Storage;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Controls;

/// <summary>The commands for one media or audio item. The media bin and the Library show the same menu.</summary>
public static class BinMenu
{
    public static MenuFlyoutItem Command(string text, string glyph, bool enabled, Action act)
    {
        var item = new MenuFlyoutItem { Text = text, IsEnabled = enabled, Icon = new FontIcon { Glyph = glyph } };
        item.Click += (_, _) => act();
        return item;
    }

    /// <summary>Puts the file in the open service as its own item, as the last one under a header.</summary>
    static MenuFlyoutItemBase ToService(BinItem i)
    {
        var live = LiveState.Current;
        if (live.Service.Count < 2) return Command("Add to this service", "\uE710", true, () => live.AddMedia(i));
        var under = new MenuFlyoutSubItem { Text = "Add to this service", Icon = new FontIcon { Glyph = "\uE710" } };
        foreach (var s in live.Service) under.Items.Add(Command(s.Name, "\uE8FD", true, () => live.AddMedia(i, s)));
        return under;
    }

    /// <param name="at">The card or row that the questions open beside.</param>
    /// <param name="play">Plays the item; null where the page plays nothing.</param>
    /// <param name="ready">Puts the item on, and it waits for Play.</param>
    public static void Fill(IList<MenuFlyoutItemBase> items, BinItem i, FrameworkElement at, Action? play, Action? ready = null)
    {
        bool can = MediaBin.CanChange;
        if (play is not null)
        {
            items.Add(Command("Play", "\uE768", !i.IsMissing, play));
            if (ready is not null && i.Seconds > 0)
            {
                var wait = Command("Put on without playing", "\uE769", !i.IsMissing, ready);
                wait.KeyboardAcceleratorTextOverride = "Alt+click";
                items.Add(wait);
            }
            items.Add(ToService(i));
        }
        if (i.Kind is MediaKind.Audio or MediaKind.Video && i.Input.Length == 0) items.Add(Command("Listen on Preview…", "\uE7F6", PreviewSound.CanPlay(i), () => ListenPanel.Open(at, i)));
        if (items.Count > 0) items.Add(new MenuFlyoutSeparator());
        items.Add(Command("Rename…", "\uE8AC", can, () => Ask.Name(at, "Name", i.Name, "Rename", name => Ask.Try("Rename", () => MediaBin.Rename(i, name)))));
        if (i.Shader is { } shader) items.Add(Command("Edit", "\uE70F", can, () => Pages.EditPage.Open(shader)));
        else if (i.Content is VideoInput input) items.Add(Command("Input settings…", "\uE713", can, () => MainWindow.Current?.OpenSettings(typeof(Pages.InputPage), input)));
        else items.Add(Command("Playback options…", "\uE713", can, () => Playback(at, i)));
        if (!i.IsAudio) items.Add(Command(i.Transition is { } own ? $"Transition: {own.Text}…" : "Transition…", Pages.Edit.Glyphs.Transition, can, () => TransitionPicker.Open(at, TransitionPlace.Of(i))));
        if (!i.IsAudio) items.Add(Command(i.Filters.Count == 0 ? "Filters…" : $"Filters: {string.Join(", ", i.Filters.Select(f => f.Name).Take(3))}{(i.Filters.Count > 3 ? " and more" : "")}…", "\uE71C", can, () => FilterPicker.Open(at, i)));
        var move = new MenuFlyoutSubItem { Text = "Move to", Icon = new FontIcon { Glyph = "\uE8DE" }, IsEnabled = can };
        foreach (var f in Library.FoldersOf(i.IsAudio ? FolderKind.Audio : FolderKind.Media).Prepend(null))
        {
            var choice = new RadioMenuFlyoutItem { Text = f?.Name ?? "No folder", GroupName = "BinFolder", IsChecked = i.FolderId == f?.Id };
            choice.Click += (_, _) => Ask.Try("Move", () => MediaBin.Move(new[] { i }, f?.Id));
            move.Items.Add(choice);
        }
        items.Add(move);
        items.Add(Command("Duplicate", "\uE8C8", can, () => Ask.Try("Duplicate", () => MediaBin.Duplicate(i))));
        // A camera belongs to one PC.
        if (i.Content is not VideoInput) items.Add(Command("Export…", "\uEDE1", can, () => ExportDialog.ShowAsync(at.XamlRoot, (Commands.Kinds.Of(i.Shader is null ? "media" : "shader"), i.Id.ToString())).Watch()));
        items.Add(new MenuFlyoutSeparator());
        if (i.Input.Length == 0 && i.Content is null)
        {
            items.Add(Command(i.IsMissing ? "Find file…" : "Replace file…", "\uE8E5", can && !i.IsLive, () => Relink(at, i)));
            items.Add(Command("Show in File Explorer", "\uE838", i.File.Length > 0 && !i.IsMissing, () => Ask.ShowInExplorer(i.File)));
        }
        // The text gives the reason, because a disabled menu item shows no tooltip.
        items.Add(Command(i.IsLive ? "Delete (on screen now)" : "Delete", "\uE74D", can && !i.IsLive, () => Delete(at, i)));
    }

    /// <summary>Deletes an item. When content uses it, this first says what, because those slides lose their media.</summary>
    public static void Delete(FrameworkElement at, BinItem i)
    {
        if (!MediaBin.CanChange || i.IsLive) return;
        void Go() => Ask.Try("Delete", () => MediaBin.Delete(new[] { i }));
        var used = MediaBin.UsedBy(i);
        if (used.Count == 0) { Go(); return; }
        var names = string.Join(", ", used.Take(4)) + (used.Count > 4 ? $" and {used.Count - 4} more" : "");
        Ask.Confirm(at, $"{names} {(used.Count == 1 ? "uses" : "use")} “{i.Name}”. If you delete it, they play nothing in its place.", "Delete", Go);
    }

    static async void Relink(FrameworkElement at, BinItem i)
    {
        try
        {
            if (await Ask.MediaFilesAsync(at, many: false, i.IsAudio) is not [var file]) return;
            await MediaBin.RelinkAsync(i, file);
            LiveState.Current.Announce($"{i.Name} now plays {Path.GetFileName(file)}");
        }
        catch (Exception e) when (AppLibrary.IsDiskError(e)) { LiveState.Current.Announce($"{i.Name}: {e.Message}"); }
    }

    // ---- Playback options ----

    /// <summary>What an item can do at its end, in the words of the menus. A song has no last picture, so it only stops.</summary>
    public static (EndAction Action, string Text, string Glyph)[] EndChoices(bool audio) => audio
        ? [(EndAction.Hold, "Stop", "\uE71A"), (EndAction.Loop, "Loop", "\uE8EE"), (EndAction.Next, "Go to the next one", "\uE893")]
        : [(EndAction.Hold, "Hold the last picture", "\uE769"), (EndAction.Loop, "Loop", "\uE8EE"), (EndAction.Stop, "Stop and clear", "\uE71A"), (EndAction.Next, "Go to the next one", "\uE893")];

    internal static readonly string[] Behaviors = ["Background: under the words", "Foreground: takes the words off"];
    internal static readonly (string Name, string Text)[] Scales = [("Fill", "Fill the screen"), ("Fit", "Fit inside the screen"), ("Stretch", "Stretch to the screen")];

    static void Playback(FrameworkElement at, BinItem i)
    {
        bool timed = i.FileSeconds > 0;
        var panel = new StackPanel { Spacing = 12 };
        T Add<T>(T control, string id) where T : FrameworkElement { AutomationProperties.SetAutomationId(control, id); panel.Children.Add(control); return control; }

        var problem = new TextBlock { TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed, Style = (Style)Application.Current.Resources["CriticalCaptionTextStyle"] };
        // An image has no end, so it has no choice here.
        var ends = EndChoices(i.IsAudio);
        var end0 = timed ? Add(new ComboBox { Header = "At the end", ItemsSource = ends.Select(e => e.Text).ToArray(), SelectedIndex = Math.Max(0, Array.FindIndex(ends, e => e.Action == i.AtEnd)), HorizontalAlignment = HorizontalAlignment.Stretch }, "PlaybackAtEnd") : null;
        var behaviors = i.IsAudio ? null : Add(new ComboBox { Header = "Behavior", ItemsSource = Behaviors, SelectedIndex = i.Foreground ? 1 : 0, HorizontalAlignment = HorizontalAlignment.Stretch }, "PlaybackBehavior");
        string startText = BinItem.Time(i.Start), endText = BinItem.Time(i.End > 0 ? i.End : i.FileSeconds);
        var start = timed ? new TextBox { Header = "Start", Text = startText } : null;
        var end = timed ? new TextBox { Header = "End", Text = endText } : null;
        if (start is not null && end is not null)
        {
            AutomationProperties.SetAutomationId(start, "PlaybackStart");
            AutomationProperties.SetAutomationId(end, "PlaybackEnd");
            Grid.SetColumn(end, 1);
            panel.Children.Add(new Grid { ColumnSpacing = 8, ColumnDefinitions = { new(), new() }, Children = { start, end } });
            panel.Children.Add(problem);
        }
        bool video = timed && i.Kind == MediaKind.Video;
        var speed = video ? Add(new NumberBox { Header = "Speed (%)", Minimum = BinItem.Slowest * 100, Maximum = BinItem.Fastest * 100, SmallChange = 5, LargeChange = 25, SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Inline, Value = Math.Round(i.Speed * 100) }, "PlaybackSpeed") : null;
        if (speed is not null) ToolTipService.SetToolTip(speed, "100 is the speed of the file. The sound of a slow video is lower too. A video on the screens gets the new speed when it starts again.");
        var volume = i.Kind != MediaKind.Image ? Add(new Slider { Header = "Volume", Minimum = 0, Maximum = 100, Value = Math.Round(i.Volume * 100) }, "PlaybackVolume") : null;
        var fit = i.IsAudio ? null : Add(new ComboBox { Header = "Size on the screen", ItemsSource = Scales.Select(s => s.Text).ToArray(), SelectedIndex = Math.Max(0, Array.FindIndex(Scales, s => s.Name == i.Scale)), HorizontalAlignment = HorizontalAlignment.Stretch }, "PlaybackFit");
        CheckBox? across = null, down = null;
        if (!i.IsAudio)
        {
            across = new() { Content = "Flip left to right", IsChecked = (i.Flip & Flip.Horizontal) != 0, MinWidth = 0 };
            down = new() { Content = "Flip top to bottom", IsChecked = (i.Flip & Flip.Vertical) != 0, MinWidth = 0 };
            AutomationProperties.SetAutomationId(across, "PlaybackFlipX");
            AutomationProperties.SetAutomationId(down, "PlaybackFlipY");
            panel.Children.Add(new StackPanel { Children = { across, down } });
        }

        (double From, double To)? Part()
        {
            if (start is null || end is null) return (0, 0);
            // The boxes show whole seconds. One that nobody typed in keeps the exact time.
            if (start.Text == startText && end.Text == endText) return (i.Start, i.End);
            if ((start.Text == startText ? i.Start : Seconds(start.Text)) is not { } from || (end.Text == endText ? i.End > 0 ? i.End : i.FileSeconds : Seconds(end.Text)) is not { } to || from >= to || to > Math.Ceiling(i.FileSeconds)) return null;
            // The whole file is stored as "to the end", so a new file with another length plays whole too.
            return (from, to >= Math.Floor(i.FileSeconds) ? 0 : to);
        }
        Ask.Show(at, panel, "Save", () => Part() is not null, () =>
        {
            var (from, to) = Part()!.Value;
            Ask.Try("Playback options", () => MediaBin.Change(i, c =>
            {
                if (end0 is not null) (c.StartSeconds, c.EndSeconds) = (from, to);
                // A song that clears its layer shows as "Stop" too. It changes only when the user chose another line.
                if (end0 is not null && ends[end0.SelectedIndex].Action is var action && !(i.IsAudio && action == EndAction.Hold && i.AtEnd == EndAction.Stop)) c.AtEnd = action;
                if (behaviors is not null) c.Foreground = behaviors.SelectedIndex == 1;
                if (volume is not null) c.Volume = volume.Value / 100;
                if (fit is not null) c.Scale = Scales[fit.SelectedIndex].Name;
                // An empty box is no number.
                if (speed is { Value: > 0 }) c.Speed = speed.Value / 100;
                if (across is not null && down is not null) c.Flip = (across.IsChecked == true ? Flip.Horizontal : Flip.None) | (down.IsChecked == true ? Flip.Vertical : Flip.None);
            }));
        }, open =>
        {
            void Check(object s, TextChangedEventArgs e)
            {
                bool ok = Part() is not null;
                open.Enable(ok);
                problem.Text = $"Type times as minutes:seconds, with the start before the end. The file is {BinItem.Time(i.FileSeconds)} long.";
                problem.Visibility = Ui.Hide(ok);
            }
            if (start is not null) start.TextChanged += Check;
            if (end is not null) end.TextChanged += Check;
        });
    }

    /// <summary>"1:05", "0:05.5" or "65" in seconds; null when it is no time.</summary>
    internal static double? Seconds(string text)
    {
        double total = 0;
        var parts = text.Trim().Split(':');
        if (parts.Length > 3) return null;
        for (int n = 0; n < parts.Length; n++)
        {
            if (!double.TryParse(parts[n], System.Globalization.NumberStyles.AllowDecimalPoint, System.Globalization.CultureInfo.InvariantCulture, out var v) || n > 0 && v >= 60) return null;
            total = total * 60 + v;
        }
        return total;
    }
}
