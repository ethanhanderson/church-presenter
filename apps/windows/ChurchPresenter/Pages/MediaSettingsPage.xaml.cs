using ChurchPresenter.Controls;
using ChurchPresenter.Data;
using ChurchPresenter.Storage;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace ChurchPresenter.Pages;

/// <summary>Settings › Media.</summary>
public sealed partial class MediaSettingsPage : Page
{
    static readonly (EndAction Action, string Text, string Glyph)[] Ends = BinMenu.EndChoices(audio: false);
    bool _filling;
    int _search;

    public MediaSettingsPage()
    {
        InitializeComponent();
        _filling = true;
        foreach (var box in new[] { ImageBehavior, VideoBehavior }) box.ItemsSource = BinMenu.Behaviors;
        foreach (var box in new[] { ImageScale, VideoScale }) box.ItemsSource = BinMenu.Scales.Select(s => s.Text).ToArray();
        VideoEnd.ItemsSource = Ends.Select(e => e.Text).ToArray();
        _filling = false;
    }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        SettingsNav.Show(Crumbs, Frame, SettingsNav.Root, SettingsNav.Media);
        MediaBin.Changed += Fill;
        MediaSettings.Changed += Fill;
        AppLibrary.StatusChanged += OnStatusChanged;
        Fill();
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e)
    {
        MediaBin.Changed -= Fill;
        MediaSettings.Changed -= Fill;
        AppLibrary.StatusChanged -= OnStatusChanged;
        _search++;
    }

    void OnStatusChanged() => DispatcherQueue.TryEnqueue(Fill);

    static int ScaleAt(string name) => Math.Max(0, Array.FindIndex(BinMenu.Scales, s => s.Name == name));

    void Fill()
    {
        var s = MediaSettings.Current;
        _filling = true;
        (ImageBehavior.SelectedIndex, ImageScale.SelectedIndex) = (s.Images.Foreground ? 1 : 0, ScaleAt(s.Images.Scale));
        (VideoBehavior.SelectedIndex, VideoScale.SelectedIndex, VideoEnd.SelectedIndex) = (s.Videos.Foreground ? 1 : 0, ScaleAt(s.Videos.Scale), Array.FindIndex(Ends, e => e.Action == s.Videos.AtEnd));
        AudioBehavior.SelectedIndex = s.ForegroundStopsAudio ? 1 : 0;
        _filling = false;
        _ = ListUnusedAsync();
    }

    void OnChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_filling) return;
        MediaSettings.Current = new(new(ImageBehavior.SelectedIndex == 1, BinMenu.Scales[ImageScale.SelectedIndex].Name),
            new(VideoBehavior.SelectedIndex == 1, BinMenu.Scales[VideoScale.SelectedIndex].Name, Ends[VideoEnd.SelectedIndex].Action), AudioBehavior.SelectedIndex == 1);
    }

    // ---- Unused media ----

    static LibraryLine Line(BinItem i) => new(i.Name, string.Join(" · ", new[] { i.IsAudio ? "Audio" : i.Kind == MediaKind.Image ? "Image" : "Video", i.Folder, i.Length, LibrarySettingsPage.Size(i.Bytes) }.Where(x => x.Length > 0)), i);
    static string Count(int n) => n == 1 ? "1 file" : $"{n} files";

    async Task ListUnusedAsync()
    {
        int search = ++_search;
        var found = await UnusedMedia.FindAsync();
        if (search != _search) return; // A newer search runs, or the page is gone.
        var items = found.Items;
        UnusedCard.ItemsSource = items.Select(Line).ToList();
        UnusedCard.Description = found.Problem.Length > 0 ? found.Problem
            : items.Count == 0 ? "Something uses every file, or has its name in a text."
            : $"{Count(items.Count)}, {LibrarySettingsPage.Size(UnusedMedia.Bytes(items))}. No slide, theme, prop, shader, macro, playlist, service or setting uses {(items.Count == 1 ? "it" : "them")}.";
        if (items.Count == 0) UnusedCard.IsExpanded = false;
        CleanUpButton.IsEnabled = items.Count > 0;
    }

    async void OnCleanUp(object sender, RoutedEventArgs e)
    {
        CleanUpButton.IsEnabled = false; // A double click asks once.
        try
        {
            if ((await UnusedMedia.FindAsync()).Items is { Count: > 0 } items && await AskAsync(items) is { Count: > 0 } chosen) Delete(chosen);
        }
        finally { Fill(); }
    }

    /// <summary>Shows the files with their sizes. Returns the ones that keep their check mark, or null after Cancel.</summary>
    async Task<IReadOnlyList<BinItem>?> AskAsync(IReadOnlyList<BinItem> items)
    {
        var list = new ListView { SelectionMode = ListViewSelectionMode.Multiple, ItemsSource = items.Select(Line).ToList(), ItemTemplate = (DataTemplate)Resources["UnusedRow"], MaxHeight = 360 };
        AutomationProperties.SetName(list, "Unused files");
        AutomationProperties.SetAutomationId(list, "UnusedFiles");
        var total = new TextBlock { TextWrapping = TextWrapping.Wrap };
        AutomationProperties.SetAutomationId(total, "UnusedTotal");
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot, Title = "Clean up unused media", PrimaryButtonText = "Delete", CloseButtonText = "Cancel", DefaultButton = ContentDialogButton.Close,
            Style = (Style)Application.Current.Resources["DefaultContentDialogStyle"], RequestedTheme = App.Theme,
            Content = new StackPanel
            {
                Spacing = 12, MinWidth = 420,
                Children = { new TextBlock { Text = $"Nothing in the library uses these files. They go to Recently deleted for {AppLibrary.KeepDeleted.Days} days, and Undo brings them back.", TextWrapping = TextWrapping.Wrap }, list, total },
            },
        };
        List<BinItem> Chosen() => list.SelectedItems.OfType<LibraryLine>().Select(l => (BinItem)l.Item).ToList();
        void Sum()
        {
            var chosen = Chosen();
            total.Text = $"{chosen.Count} of {Count(items.Count)}, {LibrarySettingsPage.Size(chosen.Count == 0 ? 0 : UnusedMedia.Bytes(chosen))}";
            dialog.IsPrimaryButtonEnabled = chosen.Count > 0;
        }
        list.SelectionChanged += (_, _) => Sum();
        list.SelectAll();
        Sum();
        CommandKeys.IsPaused = true;
        try { return await dialog.AskAsync() == ContentDialogResult.Primary ? Chosen() : null; }
        finally { CommandKeys.IsPaused = false; }
    }

    /// <summary>Another program can change the library while the dialog is open, so only what is still unused goes.</summary>
    void Delete(IReadOnlyList<BinItem> chosen)
    {
        try
        {
            var now = UnusedMedia.Find();
            var items = now.Items.Intersect(chosen).ToList();
            var size = LibrarySettingsPage.Size(UnusedMedia.Bytes(items));
            if (items.Count > 0) MediaBin.Delete(items);
            int kept = chosen.Count - items.Count;
            var note = kept == 0 ? "" : now.Problem.Length > 0 ? now.Problem : $"{Count(kept)} stayed, because something uses {(kept == 1 ? "it" : "them")} now.";
            Say(items.Count == 0 ? InfoBarSeverity.Warning : InfoBarSeverity.Success, items.Count == 0 ? "Nothing was deleted" : $"{Count(items.Count)} went to Recently deleted, {size}", note, undo: items.Count > 0);
        }
        catch (Exception x) when (AppLibrary.IsDiskError(x)) { Say(InfoBarSeverity.Error, "The files were not deleted", (x.InnerException ?? x).Message); }
    }

    void OnUndo(object sender, RoutedEventArgs e)
    {
        if (_deleted is null || Trash.LatestIn("media") != _deleted) { Say(InfoBarSeverity.Informational, "Something else was deleted since then", "Bring the files back in Settings › Library, under Recently deleted."); return; }
        if (Trash.Undo("media") is { } back) Say(InfoBarSeverity.Success, $"{back.Name} came back");
        else Say(InfoBarSeverity.Error, "The files did not come back", "Try again, or use Recently deleted in Settings › Library.", undo: true);
    }

    Deleted? _deleted;
    void Say(InfoBarSeverity severity, string title, string message = "", bool undo = false)
    {
        _deleted = undo ? Trash.LatestIn("media") : null;
        UndoButton.Visibility = Ui.Vis(undo);
        (Result.Severity, Result.Title, Result.Message, Result.IsOpen) = (severity, title, message, true);
    }
}
