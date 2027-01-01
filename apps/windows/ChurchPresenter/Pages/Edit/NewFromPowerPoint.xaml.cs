using ChurchPresenter.Commands;
using ChurchPresenter.Controls;
using ChurchPresenter.Data;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Pages.Edit;

/// <summary>A line about what is not the same as in PowerPoint. A click shows the first slide that has it.</summary>
public sealed record PowerPointRow(string Glyph, string Text, string Where, int Slide)
{
    public string Name => Where.Length > 0 ? $"{Text} {Where}" : Text;
}

/// <summary>
/// Makes a presentation from a PowerPoint file. It shows the slides as they will be and lists what is lost, and nothing is in the library until the user
/// accepts. Someone who wants their own look can take only the words.
/// </summary>
public sealed partial class NewFromPowerPoint : UserControl
{
    readonly CancellationTokenSource _cancel = new();
    PowerPointImport? _import;
    /// <summary>The library gets the pictures now, so the dialog stays open until that has ended.</summary>
    bool _copies;

    public NewFromPowerPoint() => InitializeComponent();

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

    async Task<bool> Read(string path)
    {
        Show($"Reading {Path.GetFileName(path)}");
        try { _import = await PowerPointImport.OpenAsync(path, new Progress<double>(p => { if (_import is null) BusyBar.IsIndeterminate = !((BusyBar.Value = p) > 0); }), _cancel.Token); }
        catch (OperationCanceledException) { return false; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Fail($"The app cannot use {Path.GetFileName(path)}", e.Message); return false; }
        if (_cancel.IsCancellationRequested) { _import.Dispose(); return false; }
        Busy.Visibility = Visibility.Collapsed;

        var file = _import.File;
        (TitleBox.Text, TitleBox.IsEnabled) = (file.Item.Title, true);
        static string Count(int n, string one) => n == 1 ? $"1 {one}" : $"{n} {one}s";
        int Has(MediaKind kind) => file.Media.Count(m => m.Kind == kind);
        Facts.Text = string.Join(" · ", new[] { Count(file.Item.Slides.Count, "slide"), file.Item.Size.Name }
            .Concat(new[] { (N: Has(MediaKind.Image), One: "picture"), (N: Has(MediaKind.Video), One: "video"), (N: Has(MediaKind.Audio), One: "sound") }.Where(m => m.N > 0).Select(m => Count(m.N, m.One))));
        var rows = file.Notes.Select(n => new PowerPointRow(n.IsLost ? "\uE7BA" : "\uE946", n.Text, n.Where, n.Slides.FirstOrDefault())).ToList();
        if (_import.Missing is { Count: > 0 } fonts)
        {
            rows.Insert(0, new("\uE7BA", fonts.Count == 1 ? $"The font {fonts[0]} is not on this PC. The slides show another one until you install it." : $"These fonts are not on this PC: {string.Join(", ", fonts)}. The slides show other ones until you install them.", "", 0));
            if (fonts.Any(f => LibraryFonts.Find(f)?.Place == FontPlace.Stored)) { (Fonts.Title, Fonts.IsOpen) = ("The library has a copy of a missing font", true); FontDialog.OfferIn(Fonts, fonts); }
        }
        NotesHead.Text = rows.Count == 0 ? "Everything in the file comes in" : "What is not the same as in PowerPoint";
        Notes.ItemsSource = rows;
        SourceCatalog.Lend(file.Media.Select(m => m.ToEntry()));
        Preview.ItemsSource = file.Item.Slides.Select(s => new SlideItem { Slide = s }).ToList();
        return true;
    }

    void OnNote(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is PowerPointRow { Slide: > 0 and var slide }) Preview.ScrollIntoView(Preview.Items[slide - 1], ScrollIntoViewAlignment.Leading);
    }

    async Task<ServiceItem?> Bring(Func<ServiceItem, List<Change>, ServiceItem> add)
    {
        var import = _import!;
        import.File.Item.Title = TitleBox.Text.Trim() is { Length: > 0 } title ? title : "PowerPoint";
        _copies = true;
        TitleBox.IsEnabled = false;
        Show("Copying the pictures into the library");
        try
        {
            return await import.BringAsync((changes, batch) => { foreach (var check in batch.Later) check(); return add(import.File.Item, changes); },
                new Progress<double>(p => { if (_copies) Show("Copying the pictures into the library", p); }), _cancel.Token);
        }
        catch (OperationCanceledException) { return null; }
        catch (CommandException e) { Fail("The import did not work", e.Message); return null; }
        finally { (_copies, TitleBox.IsEnabled) = (false, true); }
    }

    /// <summary>Asks about a file, and puts the presentation in the library and in the service. Returns it, or null when the user cancels.</summary>
    /// <param name="onlyLibrary">The service does not get it, and it goes to this folder.</param>
    public static async Task<ServiceItem?> ShowAsync(XamlRoot root, string path, ServiceSection? under = null, int? index = null, bool onlyLibrary = false, Guid? folder = null)
    {
        ServiceItem Add(ServiceItem item, string step, List<Change>? with) => onlyLibrary ? DocumentChooser.AddToLibrary(item, step, folder, with) : DocumentChooser.AddToService(item, step, under, index, with);

        // The window can be as short as 700; leave room for the title of the dialog and its buttons.
        var content = new NewFromPowerPoint { Width = Math.Clamp(root.Size.Width - 160, 700, 940), Height = Math.Clamp(root.Size.Height - 240, 360, 600) };
        var dialog = new ContentDialog
        {
            XamlRoot = root, Title = "Import from PowerPoint", Content = content, PrimaryButtonText = "Import", SecondaryButtonText = "Use only the words…", CloseButtonText = "Cancel", DefaultButton = ContentDialogButton.Primary,
            IsPrimaryButtonEnabled = false, IsSecondaryButtonEnabled = false, RequestedTheme = App.Theme, Style = (Style)Application.Current.Resources["DefaultContentDialogStyle"],
        };
        dialog.Resources["ContentDialogMaxWidth"] = 1040.0;
        dialog.Resources["ContentDialogMaxHeight"] = 860.0;
        ServiceItem? made = null;
        bool Ready(bool on) => dialog.IsPrimaryButtonEnabled = dialog.IsSecondaryButtonEnabled = on;
        // With the focus in the title, Enter imports.
        dialog.Opened += async (_, _) => { if (Ready(await content.Read(path))) { content.TitleBox.Focus(FocusState.Programmatic); content.TitleBox.SelectAll(); } };
        dialog.PrimaryButtonClick += async (_, e) =>
        {
            e.Cancel = true; // It closes when the pictures are in the library.
            if (content._copies) return;
            Ready(false);
            made = await content.Bring((item, changes) => Add(item, $"Import {item.Title}", changes));
            if (made is not null || content._cancel.IsCancellationRequested) dialog.Hide(); else Ready(true);
        };
        // Cancel during the copy takes back what is there, and then the dialog closes.
        dialog.Closing += (_, e) => { content._cancel.Cancel(); e.Cancel = content._copies; };
        try
        {
            var answer = await dialog.AskAsync(now: true);
            if (answer != ContentDialogResult.Secondary || content._import is not { } import) return made;
            return await NewFromText.ShowAsync(root, import.File.Words, content.TitleBox.Text) is { } words ? onlyLibrary ? DocumentChooser.AddToLibrary(words.Item, "New from text", words.Folder ?? folder) : DocumentChooser.AddToService(words.Item, "New from text", under, index, folder: words.Folder) : null;
        }
        finally
        {
            SourceCatalog.Lend([]);
            content._import?.Dispose();
        }
    }
}
