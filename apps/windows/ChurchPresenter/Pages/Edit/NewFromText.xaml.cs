using ChurchPresenter.Controls;
using ChurchPresenter.Data;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Pages.Edit;

/// <summary>Makes a song or a presentation from pasted words or a text file, and shows its slides while the user types. Nothing is in the library until the user accepts.</summary>
public sealed partial class NewFromText : UserControl
{
    /// <summary>The most slides in one new item, far more than a service uses. Reflow has a text box for each slide, and with 1000 of them the app did not answer for many seconds.</summary>
    const int MostSlides = 300;

    readonly DispatcherTimer _wait = new() { Interval = TimeSpan.FromMilliseconds(200) };
    ServiceItem? _item;
    /// <summary>The name of the file that the words came from, without its extension. Words that name no title take it.</summary>
    string _file = "";

    /// <summary>The item changed; null when there are no words yet, or too many.</summary>
    event Action<ServiceItem?>? Made;

    public NewFromText()
    {
        InitializeComponent();
        _wait.Tick += (_, _) => Make();
        Unloaded += (_, _) => _wait.Stop();
        Make();
    }

    // The preview follows a pause in the typing, because it makes each slide again.
    void OnChanged(object sender, object e) { _wait.Stop(); _wait.Start(); }

    void Make()
    {
        _wait.Stop();
        bool song = Kind.SelectedIndex != 1;
        Help.Text = song ? "A blank line starts a slide. A line such as Verse 1, Chorus: or [Bridge] starts a group." : "A blank line starts a slide. A line such as [Welcome] starts a group.";
        if (Words.Text.Length == 0) _file = "";
        _item = SongEdit.FromText(TitleBox.Text, song ? ItemKind.Song : ItemKind.Presentation, Words.Text, headings: song, _file);
        TitleBox.PlaceholderText = _item is not null && TitleBox.Text.Trim().Length == 0 ? _item.Title : "";
        var slides = _item?.Slides ?? [];
        Count.Text = slides.Count switch { 0 => "Preview", 1 => "1 slide", var n => $"{n} slides" };
        Order.Text = _item is null ? "The slides show here." : song ? $"Plays {string.Join(", ", SongEdit.PlayingArrangement(_item).Order)}" : "";
        TooLong.IsOpen = slides.Count > MostSlides;
        if (TooLong.IsOpen) (_item, TooLong.Message) = (null, $"One item can have at most {MostSlides} slides. Take out some of the text, and make another item from it.");
        Order.Visibility = Order.Text.Length > 0 && !TooLong.IsOpen ? Visibility.Visible : Visibility.Collapsed;
        Preview.ItemsSource = slides.Take(MostSlides).Select(s => new SlideItem { Slide = s }).ToList();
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
            var file = await Task.Run(() => TextFile.Read(path));
            _file = System.IO.Path.GetFileNameWithoutExtension(path);
            Words.SelectAll();
            Words.SelectedText = file.Text;
            Words.Select(0, 0);
            Make();
            Tell(InfoBarSeverity.Informational, file.OldEncoding.Length > 0 ? "Check the accents" : "", $"{name} does not say its encoding. The app read it as {file.OldEncoding}.");
        }
        catch (Exception e) when (e is System.IO.IOException or System.IO.InvalidDataException or UnauthorizedAccessException) { Tell(InfoBarSeverity.Error, $"The app cannot use {name}", e.Message); }
    }

    void Tell(InfoBarSeverity severity, string title, string message) => (FileNote.Severity, FileNote.Title, FileNote.Message, FileNote.IsOpen) = (severity, title, message, title.Length > 0);

    static bool _open;

    /// <summary>Asks for the words. Returns an item that is in no list yet, or null when the user cancels.</summary>
    public static async Task<ServiceItem?> ShowAsync(XamlRoot root)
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
        dialog.Opened += (_, _) => content.Words.Focus(FocusState.Programmatic);
        _open = true;
        try
        {
            if (await dialog.ShowAsync() != ContentDialogResult.Primary) return null;
            content.Make(); // The last letters can be newer than the preview.
            return content._item;
        }
        finally { _open = false; }
    }
}
