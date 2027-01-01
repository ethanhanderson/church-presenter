using ChurchPresenter.Commands;
using ChurchPresenter.Data;
using ChurchPresenter.Pages;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Controls;

/// <summary>The items of one kind, on one line of a list.</summary>
public sealed record PackageLine(string Kind, string Names)
{
    public string Spoken => $"{Kind}: {Names}";
}

/// <summary>
/// Writes items of the library to a package for another PC. Without items it first asks which ones. It then says what goes along, what stays here
/// and how large it is, before it asks for the file.
/// </summary>
public sealed partial class ExportDialog : ContentDialog
{
    enum Step { Choose, Check, Write, Done }

    readonly Dictionary<TreeViewNode, (Kind Kind, string Id)> _nodes = [];
    readonly bool _asks;
    Step _step;
    PackageExport? _export;
    /// <summary>The look for the fonts. The package waits for it.</summary>
    Task _fonts = Task.CompletedTask;
    CancellationTokenSource? _stop;
    string _file = "";

    ExportDialog(XamlRoot root, IReadOnlyList<(Kind Kind, string Id)>? items)
    {
        InitializeComponent();
        (XamlRoot, RequestedTheme, _asks) = (root, App.Theme, items is null);
        if (items is null) { FillChoices(); Go(Step.Choose); } else Check(items);
    }

    /// <summary>Opens the dialog. An open Library dialog closes, because WinUI shows one dialog at a time.</summary>
    internal static async Task ShowAsync(XamlRoot root, params (Kind Kind, string Id)[] items)
    {
        if (!AppLibrary.IsOpen) { LiveState.Current.Announce("Open your own library before you export from it"); return; }
        ExportDialog dialog;
        try { dialog = new(root, items.Length > 0 ? items : null); }
        catch (CommandException e) { LiveState.Current.Announce(e.Message); return; }
        if (await dialog.AskAsync(now: true) == ContentDialogResult.Primary && dialog._step == Step.Done) Ask.ShowInExplorer(dialog._file);
    }

    // ---- Choose ----

    void FillChoices()
    {
        foreach (var kind in PackageText.Kinds)
        {
            var items = kind.List().ToList();
            if (items.Count == 0) continue;
            var node = new TreeViewNode { Content = PackageText.Many(kind) };
            foreach (var i in items)
            {
                var child = new TreeViewNode { Content = PackageText.NameOf(kind, i.Id, i.Name) };
                _nodes[child] = (kind, i.Id);
                node.Children.Add(child);
            }
            Choices.RootNodes.Add(node);
        }
        if (Choices.RootNodes.Count > 0) Choices.RootNodes[0].IsExpanded = true;
    }

    /// <summary>A selected node of a kind has its items in the selection too, so only the items count.</summary>
    List<(Kind, string)> Chosen() => Choices.SelectedNodes.Where(_nodes.ContainsKey).Select(n => _nodes[n]).ToList();

    void OnChoice(TreeView sender, TreeViewSelectionChangedEventArgs e) { if (_step == Step.Choose) IsPrimaryButtonEnabled = Chosen().Count > 0; }

    // ---- Check ----

    void Check(IReadOnlyList<(Kind Kind, string Id)> items)
    {
        _export = new PackageExport(items);
        ChosenList.ItemsSource = Lines(_export.Items.Where(i => i.IsRoot));
        var along = Lines(_export.Items.Where(i => !i.IsRoot));
        AlongList.ItemsSource = along;
        AlongBlock.Visibility = Ui.Vis(along.Count > 0);
        WithMedia.Content = $"Include the media files ({LibrarySettingsPage.Size(_export.MediaBytes)})";
        WarnList.Children.Clear();
        NoteList.Children.Clear();
        if (_export.Missing.Select(i => i.Name).ToList() is { Count: > 0 } missing) Note(InfoBarSeverity.Warning, missing.Count == 1 ? "A media file is missing here" : "Media files are missing here", $"The package gets only the {(missing.Count == 1 ? "name" : "names")}: {string.Join(", ", missing)}.");
        if (_export.Problems.Count > 0) Note(InfoBarSeverity.Warning, "Not in the package", string.Join(" ", _export.Problems));
        if (_export.Stays.Count > 0) Note(InfoBarSeverity.Informational, "Stays on this PC", $"{string.Join(", ", _export.Stays.Select(s => $"{s.Name} ({s.Kind.ToLowerInvariant()})"))}. On the other PC, set up something with the same name.");
        _fonts = ShowFontsAsync(_export);
        Go(Step.Check);
    }

    async Task ShowFontsAsync(PackageExport export)
    {
        FontBlock.Visibility = Visibility.Collapsed;
        FontList.Children.Clear();
        await export.FindFontsAsync();
        if (_export != export) return;
        foreach (var f in export.FontFiles.Where(f => f.Files.Count > 0))
        {
            var box = new CheckBox { Content = $"{f.Family} ({LibrarySettingsPage.Size(f.Bytes)})", IsChecked = !LibraryFonts.LeftOut.Contains(f.Family), IsEnabled = _step == Step.Check, Tag = f.Family };
            // The library remembers it, so a font that stays here does not go along the next time by mistake.
            box.Click += (_, _) => { if (box.IsChecked == true) LibraryFonts.LeftOut.Remove(f.Family); else LibraryFonts.LeftOut.Add(f.Family); };
            FontList.Children.Add(box);
        }
        FontBlock.Visibility = Ui.Vis(FontList.Children.Count > 0);
        // The other PC has the fonts of Windows too.
        if (export.FontFiles.Where(f => f.Files.Count == 0 && f.Limit != FontLimit.OfWindows).ToList() is { Count: > 0 } not)
            Note(InfoBarSeverity.Informational, not.Count == 1 ? "A font is not in the package" : "Some fonts are not in the package", $"{string.Join(", ", not.Select(f => $"{f.Family} ({LibraryFonts.WhyNoCopy(f)})"))}. Install {(not.Count == 1 ? "it" : "them")} on the other PC yourself.");
    }

    static List<PackageLine> Lines(IEnumerable<PackageExport.Item> items) => items.GroupBy(i => i.Kind).OrderBy(g => PackageText.Place(g.Key))
        .Select(g => new PackageLine(g.Count() == 1 ? PackageText.One(g.Key) : $"{PackageText.Many(g.Key)} ({g.Count()})", string.Join(g.Key.Key == "playlist" ? ", " : " · ", g.Select(i => PackageText.NameOf(i.Kind, i.Id, i.Name))))).ToList();

    void Note(InfoBarSeverity severity, string title, string text) => (severity == InfoBarSeverity.Warning ? WarnList : NoteList).Children.Add(new InfoBar { Severity = severity, Title = title, Message = text, IsOpen = true, IsClosable = false });

    // ---- Steps ----

    void Go(Step step)
    {
        _step = step;
        AboutText.Text = step switch
        {
            Step.Choose => "Choose what the other PC should get. Everything that it uses comes along: themes, media, macros, and more.",
            Step.Done => "Copy the package to the other PC. Import it there in Settings › Library.",
            _ => "One file will have all of this. Nothing changes in this library.",
        };
        Choices.Visibility = Ui.Vis(step == Step.Choose);
        Summary.Visibility = Ui.Vis(step != Step.Choose);
        WithMedia.Visibility = Ui.Vis(step is Step.Check or Step.Write && _export?.MediaBytes > 0);
        WithMedia.IsEnabled = step == Step.Check;
        foreach (var box in FontList.Children.OfType<CheckBox>()) box.IsEnabled = step == Step.Check;
        Busy.Visibility = Ui.Vis(step == Step.Write);
        if (step != Step.Done) ResultBar.IsOpen = false;
        PrimaryButtonText = step switch { Step.Choose => "Next", Step.Done => "Show in folder", _ => "Export…" };
        SecondaryButtonText = _asks && step is Step.Check or Step.Write ? "Back" : "";
        CloseButtonText = step == Step.Done ? "Close" : "Cancel";
        IsPrimaryButtonEnabled = step != Step.Write && (step != Step.Choose || Chosen().Count > 0);
        IsSecondaryButtonEnabled = step == Step.Check;
    }

    void OnBack(ContentDialog sender, ContentDialogButtonClickEventArgs e) { e.Cancel = true; Go(Step.Choose); }

    void OnNext(ContentDialog sender, ContentDialogButtonClickEventArgs e)
    {
        if (_step == Step.Done) return;
        e.Cancel = true;
        if (_step == Step.Check) { WriteAsync().Watch(); return; }
        try { Check(Chosen()); }
        catch (CommandException x) { Fail(x.Message); }
    }

    // Cancel stops the copy first. A second Cancel closes the dialog.
    void OnClosing(ContentDialog sender, ContentDialogClosingEventArgs e)
    {
        if (_step != Step.Write) return;
        e.Cancel = true;
        _stop?.Cancel();
    }

    void Fail(string why) => (ResultBar.Severity, ResultBar.Title, ResultBar.Message, ResultBar.IsOpen) = (InfoBarSeverity.Error, "There is no package", why, true);

    async Task WriteAsync()
    {
        if (_export is not { } export || await Ask.SavePackageAsync(this, export.Title) is not { } file || _step != Step.Check) return;
        Busy.Value = 0;
        Go(Step.Write);
        using var stop = _stop = new CancellationTokenSource();
        try
        {
            await _fonts;
            await export.WriteAsync(file, WithMedia.IsChecked == true, new Progress<double>(p => Busy.Value = p), stop.Token);
            _file = file;
            Go(Step.Done);
            (ResultBar.Severity, ResultBar.Title, ResultBar.Message, ResultBar.IsOpen) = (InfoBarSeverity.Success, "The package is ready", $"{Path.GetFileName(file)}, {LibrarySettingsPage.Size(new FileInfo(file).Length)}", true);
        }
        catch (OperationCanceledException) { Go(Step.Check); }
        catch (Exception e) when (AppLibrary.IsDiskError(e)) { Go(Step.Check); Fail((e.InnerException ?? e).Message); }
        finally { _stop = null; }
    }
}
