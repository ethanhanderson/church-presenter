using ChurchPresenter.Commands;
using ChurchPresenter.Controls;
using ChurchPresenter.Data;
using ChurchPresenter.Storage;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.System;

namespace ChurchPresenter.Pages.Edit;

/// <summary>A song of ProPresenter with the choice of the user.</summary>
public sealed partial class SongRow : Observable
{
    readonly Action _changed;
    ProPresenterImport.Song _song;
    bool _on;

    internal SongRow(ProPresenterImport.Song song, Action changed) => (_song, _changed, _on) = (song, changed, song.Comes);

    /// <summary>The song for the folder that the user chose.</summary>
    internal ProPresenterImport.Song Song
    {
        get => _song;
        set { _song = value; _on = value.Comes; Raise(nameof(Can)); Raise(nameof(IsOn)); Raise(nameof(Line)); }
    }

    /// <summary>It becomes a version of the song that the library has. False when the user wants each song on its own.</summary>
    internal bool Joins { get; set { field = value; Raise(nameof(Line)); } } = true;
    string VersionText => Joins && Can && _song.VersionOf is { } other ? $"a new version of the song of {SongVersions.Label(other)}" : "";

    public string Title => _song.Title;
    public bool Can => _song.Comes;
    public bool? IsOn { get => _on; set { if (Set(ref _on, value == true && Can)) _changed(); } }

    public string Line => _song.File is not { } file ? "The app cannot read it"
        : string.Join(" · ", new[] { _song.Folder, _song.IsHere ? "already in the library" : VersionText, file.Item.Slides.Count == 1 ? "1 slide" : $"{file.Item.Slides.Count} slides" }.Where(t => t.Length > 0));

    // List rows and UI Automation read the name from ToString.
    public override string ToString() => $"{Title}, {Line}{(_on ? ", comes in" : "")}";
}

/// <summary>
/// Brings songs of ProPresenter into the library. It shows their slides as they will be and lists what is not the same, and nothing is in the library until
/// the user accepts. A song that its folder has already stays as it is.
/// </summary>
public sealed partial class NewFromProPresenter : UserControl
{
    readonly CancellationTokenSource _cancel = new();
    ProPresenterImport? _import;
    List<SongRow> _rows = [];
    /// <summary>The choices of the folder box: the folders of the files, no folder, and the folders of the library.</summary>
    readonly List<string?> _folders = [];
    Action<int> _ready = _ => { };

    public NewFromProPresenter() => InitializeComponent();

    void Show(string text, double? part = null)
    {
        (BusyText.Text, BusyBar.IsIndeterminate, BusyBar.Value) = (text, part is null, part ?? 0);
        (Busy.Visibility, Problem.IsOpen) = (Visibility.Visible, false);
    }

    void Fail(string title, string message)
    {
        Busy.Visibility = Visibility.Collapsed;
        (Problem.Title, Problem.Message, Problem.IsOpen) = (title, message, true);
    }

    /// <param name="folder">The library folder that the user has open; empty for none.</param>
    async Task Read(IReadOnlyList<string> paths, string folder)
    {
        Show("Reading the songs");
        try { _import = await ProPresenterImport.OpenAsync(paths, progress: new Progress<double>(p => { if (_import is null) (BusyBar.IsIndeterminate, BusyBar.Value) = (false, p); }), cancel: _cancel.Token); }
        catch (OperationCanceledException) { return; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Fail("There is nothing to import", e.Message); return; }
        if (_cancel.IsCancellationRequested) return;
        Busy.Visibility = Visibility.Collapsed;

        _rows = _import.Songs.Select(s => new SongRow(s, Count)).ToList();
        Songs.ItemsSource = _rows;
        var theirs = _import.Songs.Select(s => s.Folder).Where(f => f.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (theirs.Count > 0) { _folders.Add(null); FolderBox.Items.Add(theirs.Count == 1 ? $"{theirs[0]} (as in ProPresenter)" : "The same folders as in ProPresenter"); }
        _folders.Add(""); FolderBox.Items.Add("No folder");
        foreach (var f in Library.FoldersOf(FolderKind.Presentations)) { _folders.Add(f.Name); FolderBox.Items.Add(f.Name); }
        FolderBox.SelectedIndex = theirs.Count > 0 ? 0 : Math.Max(0, _folders.FindIndex(f => f == folder));
        FolderBox.IsEnabled = AllBox.IsEnabled = true;
        if (_import.Missing is { Count: > 0 } fonts)
        {
            (Fonts.Title, Fonts.Message, Fonts.IsOpen) = (fonts.Count == 1 ? $"The font {fonts[0]} is not on this PC" : "Some fonts are not on this PC",
                fonts.Count == 1 ? "The slides show another one until you install it." : $"{string.Join(", ", fonts)}. The slides show other ones until you install them.", true);
            FontDialog.OfferIn(Fonts, fonts);
        }
        // The choice shows only when there is something to join: a song of the library, or one of two groups in the files.
        JoinBox.Visibility = Ui.Vis(_rows.Any(r => r.Can && r.Song.VersionOf is not null) || _rows.Where(r => r.Can).GroupBy(r => LibrarySearch.Fold(r.Title)).Any(g => g.Skip(1).Any()));
        Songs.SelectedItem = _rows.Find(r => r.Song.File is not null) ?? _rows.FirstOrDefault();
        Count();
        Songs.Focus(FocusState.Programmatic);
    }

    void Count()
    {
        int on = _rows.Count(r => r.IsOn == true), can = _rows.Count(r => r.Can);
        AllBox.IsChecked = on == 0 ? false : on == can ? true : null;
        AllBox.IsEnabled = can > 0;
        AllBox.Content = can == _rows.Count ? $"{on} of {can} songs" : $"{on} of {can} new songs";
        _ready(on);
    }

    void OnAll(object sender, RoutedEventArgs e)
    {
        // A click on the check mark for "some" takes all of them.
        bool on = _rows.Any(r => r.Can && r.IsOn != true);
        foreach (var r in _rows) r.IsOn = on;
        Count();
    }

    void OnJoin(object sender, RoutedEventArgs e) { foreach (var r in _rows) r.Joins = JoinBox.IsChecked == true; }

    void OnFolder(object sender, SelectionChangedEventArgs e)
    {
        if (_import is null || FolderBox.SelectedIndex < 0) return;
        var to = _folders[FolderBox.SelectedIndex];
        foreach (var (row, song) in _rows.Zip(_import.Songs)) row.Song = to is null ? song : song with { Folder = to };
        Count();
    }

    void OnSongKey(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key != VirtualKey.Space || Songs.SelectedItem is not SongRow { Can: true } row) return;
        row.IsOn = row.IsOn != true;
        e.Handled = true;
    }

    void OnSong(object sender, SelectionChangedEventArgs e)
    {
        var song = (Songs.SelectedItem as SongRow)?.Song;
        Differences.Text = song?.File is not { } file ? song?.Problem ?? "" : file.Notes.Count == 0 ? "All of this song comes in." : string.Join("\n", file.Notes.Select(n => n.Slides.Count > 0 ? $"{n.Text} {n.Where}." : n.Text));
        Preview.ItemsSource = song?.File?.Item.Slides.Select(s => new SlideItem { Slide = s }).ToList();
    }

    /// <summary>Asks about files or a folder of ProPresenter, and puts the songs into the library. Returns them; none when the user cancels.</summary>
    /// <param name="folder">The library folder for files that come without one.</param>
    public static async Task<IReadOnlyList<LibraryEntry>> ShowAsync(XamlRoot root, IReadOnlyList<string> paths, string folder = "")
    {
        // The window can be as short as 700; leave room for the title of the dialog and its buttons.
        var content = new NewFromProPresenter { Width = Math.Clamp(root.Size.Width - 160, 700, 940), Height = Math.Clamp(root.Size.Height - 240, 360, 600) };
        var dialog = new ContentDialog
        {
            XamlRoot = root, Title = "Import songs from ProPresenter", Content = content, PrimaryButtonText = "Import", CloseButtonText = "Cancel", DefaultButton = ContentDialogButton.Primary,
            IsPrimaryButtonEnabled = false, RequestedTheme = App.Theme, Style = (Style)Application.Current.Resources["DefaultContentDialogStyle"],
        };
        dialog.Resources["ContentDialogMaxWidth"] = 1040.0;
        dialog.Resources["ContentDialogMaxHeight"] = 860.0;
        content._ready = n => (dialog.IsPrimaryButtonEnabled, dialog.PrimaryButtonText) = (n > 0, n switch { 0 => "Import", 1 => "Import 1 song", _ => $"Import {n} songs" });
        dialog.Opened += async (_, _) => await content.Read(paths, folder);
        dialog.Closing += (_, _) => content._cancel.Cancel();
        IReadOnlyList<LibraryEntry> made = [];
        dialog.PrimaryButtonClick += async (_, e) =>
        {
            e.Cancel = true; // It closes when the songs are in the library.
            dialog.IsPrimaryButtonEnabled = content.IsEnabled = false;
            var songs = content._rows.Where(r => r.IsOn == true).Select(r => r.Song).ToList();
            content.Show(songs.Count == 1 ? $"Importing {songs[0].Title}" : $"Importing {songs.Count} songs");
            await Task.Delay(50); // The line shows before the work, which is on this thread.
            try
            {
                Caller.As(Caller.User, () => content._import!.Run(which: songs, apart: content.JoinBox.IsChecked != true));
                made = songs.Select(s => Library.All.FirstOrDefault(l => l.Id == s.File!.Item.Id)).OfType<LibraryEntry>().ToList();
                dialog.Hide();
            }
            catch (CommandException x) { content.Fail("The import did not work", x.Message); dialog.IsPrimaryButtonEnabled = content.IsEnabled = true; }
        };
        await dialog.AskAsync(now: true);
        return made;
    }
}
