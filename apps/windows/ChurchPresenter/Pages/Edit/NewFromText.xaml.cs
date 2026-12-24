using ChurchPresenter.Data;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Pages.Edit;

/// <summary>Makes a song or a presentation from pasted words, and shows its slides while the user types. Nothing is in the library until the user accepts.</summary>
public sealed partial class NewFromText : UserControl
{
    readonly DispatcherTimer _wait = new() { Interval = TimeSpan.FromMilliseconds(200) };
    ServiceItem? _item;

    /// <summary>The item changed; null when there are no words yet.</summary>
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
        _item = SongEdit.FromText(TitleBox.Text, song ? ItemKind.Song : ItemKind.Presentation, Words.Text, headings: song);
        TitleBox.PlaceholderText = _item is not null && TitleBox.Text.Trim().Length == 0 ? _item.Title : "";
        var slides = _item?.Slides ?? [];
        Count.Text = slides.Count switch { 0 => "Preview", 1 => "1 slide", var n => $"{n} slides" };
        Order.Text = _item is null ? "The slides show here." : song ? $"Plays {string.Join(", ", SongEdit.PlayingArrangement(_item).Order)}" : "";
        Order.Visibility = Order.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        Preview.ItemsSource = slides.Select(s => new SlideItem { Slide = s }).ToList();
        Made?.Invoke(_item);
    }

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
