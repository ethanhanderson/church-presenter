using ChurchPresenter.Controls;
using ChurchPresenter.Data;
using ChurchPresenter.Storage;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Pages.Edit;

/// <summary>Makes a song or a presentation from pasted words or a text file, and shows its slides while the user types. Nothing is in the library until the user accepts.</summary>
public sealed partial class NewFromText : UserControl
{
    readonly DispatcherTimer _wait = new() { Interval = TimeSpan.FromMilliseconds(200) };
    ServiceItem? _item;
    /// <summary>The name of the file that the words came from, without its extension. Words that name no title take it.</summary>
    string _file = "";

    /// <summary>The item changed; null when there are no words yet, or too many.</summary>
    event Action<ServiceItem?>? Made;

    /// <summary>The choices of the two boxes, by their place.</summary>
    readonly List<Guid?> _folders = [null];
    readonly List<Theme?> _themes = [null];

    public NewFromText()
    {
        InitializeComponent();
        var last = SongStart.Last;
        FolderBox.Items.Add("No folder");
        foreach (var f in Library.FoldersOf(FolderKind.Presentations)) { _folders.Add(f.Id); FolderBox.Items.Add(f.Name); }
        FolderBox.SelectedIndex = Math.Max(0, _folders.IndexOf(last.Folder));
        ThemeBox.Items.Add("No theme");
        foreach (var t in ThemeCatalog.All.Where(t => t.Slides.Count > 0)) { _themes.Add(t); ThemeBox.Items.Add(t.Name); }
        ThemeBox.SelectedIndex = last.IsPlain ? 0 : Math.Max(0, _themes.IndexOf(last.Theme is { } used && _themes.Contains(used) ? used : ThemeCatalog.ForNew));
        foreach (var n in Enumerable.Range(0, SongStart.MostLines + 1)) LinesBox.Items.Add(n switch { 0 => "As in the text", 1 => "1 line", _ => $"Up to {n} lines" });
        LinesBox.SelectedIndex = last.Lines;
        TitleSlide.IsChecked = last.TitleSlide;
        _wait.Tick += (_, _) => Make();
        Unloaded += (_, _) => _wait.Stop();
        Make();
    }

    // The preview follows a pause in the typing, because it makes each slide again.
    void OnChanged(object sender, object e) { _wait.Stop(); _wait.Start(); }

    SongStart Start => new(Math.Max(0, LinesBox.SelectedIndex), TitleSlide.IsChecked == true, _themes[Math.Max(0, ThemeBox.SelectedIndex)], ThemeBox.SelectedIndex <= 0, _folders[Math.Max(0, FolderBox.SelectedIndex)]);

    void Make()
    {
        _wait.Stop();
        bool song = Kind.SelectedIndex != 1;
        Help.Text = song ? "A blank line starts a slide. A line such as Verse 1, Chorus: or [Bridge] starts a group." : "A blank line starts a slide. A line such as [Welcome] starts a group.";
        if (Words.Text.Length == 0) _file = "";
        _item = SongEdit.FromText(TitleBox.Text, song ? ItemKind.Song : ItemKind.Presentation, Words.Text, headings: song, _file, Start);
        TitleBox.PlaceholderText = _item is not null && TitleBox.Text.Trim().Length == 0 ? _item.Title : "";
        var slides = _item?.Slides ?? [];
        Count.Text = slides.Count switch { 0 => "Preview", 1 => "1 slide", var n => $"{n} slides" };
        Order.Text = _item is null ? "The slides show here." : song ? $"Plays {string.Join(", ", SongEdit.PlayingArrangement(_item).Order)}" : "";
        TooLong.IsOpen = slides.Count > SongEdit.MostSlides;
        if (TooLong.IsOpen) (_item, TooLong.Message) = (null, $"One item can have at most {SongEdit.MostSlides} slides. Take out some of the text, and make another item from it.");
        Order.Visibility = Order.Text.Length > 0 && !TooLong.IsOpen ? Visibility.Visible : Visibility.Collapsed;
        Preview.ItemsSource = slides.Take(SongEdit.MostSlides).Select(s => new SlideItem { Slide = s }).ToList();
        Made?.Invoke(_item);
    }

    async void OnOpenFile(object sender, RoutedEventArgs e)
    {
        OpenFile.IsEnabled = false; // The file picker is a window of its own, and a file on a network can be slow.
        try { if (await Ask.TextFileAsync(this) is { } path) await Open(path); }
        finally { OpenFile.IsEnabled = true; }
    }

    /// <summary>Puts the words of the file in the box, in place of what is there. Ctrl+Z in the box takes them back. A file that cannot be read changes nothing.</summary>
    async Task Open(string path)
    {
        var name = System.IO.Path.GetFileName(path);
        try
        {
            if (PowerPointFile.IsOne(path))
            {
                using var import = await Commands.PowerPointImport.OpenAsync(path);
                Fill(import.File.Words, System.IO.Path.GetFileNameWithoutExtension(path));
                Tell(InfoBarSeverity.Informational, "These are only the words", "To get the slides as they look in PowerPoint, close this and choose PowerPoint.");
                return;
            }
            var file = await Task.Run(() => TextFile.Read(path));
            Fill(file.Text, System.IO.Path.GetFileNameWithoutExtension(path));
            Tell(InfoBarSeverity.Informational, file.OldEncoding.Length > 0 ? "Check the accents" : "", $"{name} does not say its encoding. The app read it as {file.OldEncoding}.");
        }
        catch (Exception e) when (e is System.IO.IOException or System.IO.InvalidDataException or UnauthorizedAccessException) { Tell(InfoBarSeverity.Error, $"The app cannot use {name}", e.Message); }
    }

    void Fill(string words, string file)
    {
        _file = file;
        Words.SelectAll();
        Words.SelectedText = words;
        Words.Select(0, 0);
        Make();
    }

    void Tell(InfoBarSeverity severity, string title, string message) => (FileNote.Severity, FileNote.Title, FileNote.Message, FileNote.IsOpen) = (severity, title, message, title.Length > 0);

    static bool _open;

    /// <summary>Asks for the words. Returns an item that is in no list yet with the folder for it, or null when the user cancels.</summary>
    /// <param name="words">The words that are there at the start, from a file with this title.</param>
    public static async Task<(ServiceItem Item, Guid? Folder)?> ShowAsync(XamlRoot root, string words = "", string title = "")
    {
        if (_open) return null; // WinUI allows one open dialog in a window.
        // The window can be as short as 700; leave room for the title of the dialog and its buttons.
        var content = new NewFromText { Width = Math.Clamp(root.Size.Width - 160, 700, 940), Height = Math.Clamp(root.Size.Height - 240, 360, 600) };
        var dialog = new ContentDialog
        {
            XamlRoot = root, Title = "New from text", Content = content, PrimaryButtonText = "Create", CloseButtonText = "Cancel", DefaultButton = ContentDialogButton.Primary, IsPrimaryButtonEnabled = false,
            RequestedTheme = App.Theme, Style = (Style)Application.Current.Resources["DefaultContentDialogStyle"],
        };
        dialog.Resources["ContentDialogMaxWidth"] = 1040.0;
        dialog.Resources["ContentDialogMaxHeight"] = 860.0;
        content.Made += item => dialog.IsPrimaryButtonEnabled = item is not null;
        if (words.Length > 0)
        {
            // Slides with sections such as Verse 1 and Chorus are a song. Other slides are a talk.
            content.Kind.SelectedIndex = SongEdit.HasSongGroups(words) ? 0 : 1;
            content.Fill(words, title);
        }
        dialog.Opened += (_, _) => content.Words.Focus(FocusState.Programmatic);
        _open = true;
        try
        {
            if (await dialog.AskAsync() != ContentDialogResult.Primary) return null;
            content.Make(); // The last letters can be newer than the preview.
            if (content._item is not { } item) return null;
            SongStart.Last = content.Start;
            return (item, SongStart.Last.Folder);
        }
        finally { _open = false; }
    }
}
