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

    /// <param name="at">The card or row that the questions open beside.</param>
    /// <param name="play">Plays the item; null where the page plays nothing.</param>
    public static void Fill(IList<MenuFlyoutItemBase> items, BinItem i, FrameworkElement at, Action? play)
    {
        bool can = MediaBin.CanChange;
        if (play is not null) { items.Add(Command("Play", "\uE768", !i.IsMissing, play)); items.Add(new MenuFlyoutSeparator()); }
        items.Add(Command("Rename…", "\uE8AC", can, () => Ask.Name(at, "Name", i.Name, "Rename", name => Ask.Try("Rename", () => MediaBin.Rename(i, name)))));
        if (i.Shader is { } shader) items.Add(Command("Edit", "\uE70F", can, () => Pages.EditPage.Open(shader)));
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
        items.Add(new MenuFlyoutSeparator());
        if (i.Input.Length == 0 && i.Shader is null)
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

    static void Playback(FrameworkElement at, BinItem i)
    {
        bool timed = i.FileSeconds > 0;
        var panel = new StackPanel { Spacing = 12 };
        T Add<T>(T control, string id) where T : FrameworkElement { AutomationProperties.SetAutomationId(control, id); panel.Children.Add(control); return control; }

        var problem = new TextBlock { TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed, Style = (Style)Application.Current.Resources["CriticalCaptionTextStyle"] };
        var loop = timed ? Add(new ToggleSwitch { Header = "Loop", IsOn = i.Loop }, "PlaybackLoop") : null;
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
        var volume = i.Kind != MediaKind.Image ? Add(new Slider { Header = "Volume", Minimum = 0, Maximum = 100, Value = Math.Round(i.Volume * 100) }, "PlaybackVolume") : null;
        var scales = new[] { "Fill", "Fit", "Stretch" };
        var fit = i.IsAudio ? null : Add(new ComboBox { Header = "Size on the screen", ItemsSource = new[] { "Fill the screen", "Fit inside the screen", "Stretch to the screen" }, SelectedIndex = Math.Max(0, Array.IndexOf(scales, i.Scale)), HorizontalAlignment = HorizontalAlignment.Stretch }, "PlaybackFit");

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
                if (loop is not null) (c.Loop, c.StartSeconds, c.EndSeconds) = (loop.IsOn, from, to);
                if (volume is not null) c.Volume = volume.Value / 100;
                if (fit is not null) c.Scale = scales[fit.SelectedIndex];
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
