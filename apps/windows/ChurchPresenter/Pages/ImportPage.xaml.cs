using System.Globalization;
using ChurchPresenter.Commands;
using ChurchPresenter.Controls;
using ChurchPresenter.Data;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace ChurchPresenter.Pages;

/// <summary>One item of a package, with the choice of the user.</summary>
public sealed class ImportRow : Observable
{
    readonly Action _changed;
    internal PackageImport.Item Item { get; }
    internal ImportRow(PackageImport.Item item, Action changed) => (Item, _changed) = (item, changed);

    public string Name => Item.Kind.Key == "playlist" && DateTime.TryParse(Item.Date, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? $"{Item.Name}, {date.ToString("MMM d, yyyy", CultureInfo.CurrentCulture)}" : Item.Name;
    public IReadOnlyList<string> Options => Item.Choices.Select(c => c switch { PackageChoice.Replace => "Use the one in the package", PackageChoice.Both => "Keep both", _ => "Keep the one here" }).ToArray();
    public int Selected { get => Item.Choices.ToList().IndexOf(Item.Choice); set { if (value >= 0 && Item.Choices[value] != Item.Choice) { Item.Choice = Item.Choices[value]; _changed(); } } }
    public bool? IsOn { get => Item.Choice != PackageChoice.Leave; set { var to = value == true ? PackageChoice.Add : PackageChoice.Leave; if (to != Item.Choice) { Item.Choice = to; _changed(); } } }

    public string Detail
    {
        get
        {
            var facts = new List<string>();
            if (Item.State == PackageState.Different)
            {
                facts.Add(PackageText.One(Item.Kind));
                if (!Item.IsById) facts.Add("another one with this name");
                if (Item.HereModified is { } here) facts.Add($"changed here {LibrarySettingsPage.When(here.ToLocalTime())}");
                if (Item.Entry.Modified is { } there) facts.Add($"in the package {LibrarySettingsPage.When(there.ToLocalTime())}");
            }
            else if (Item.Folder.Length > 0) facts.Add(Item.Folder);
            if (Item.Entry.OnlyInService) facts.Add("only in the service");
            if (Item.Entry.File is { } file) facts.Add(LibrarySettingsPage.Size(file.Bytes));
            var text = string.Join(" · ", facts);
            if (Item.OnAir is not null && Item.Choice == PackageChoice.Replace) text += "\nOn the screens now, and they change with it.";
            if (Item.IsWithoutFile && Item.Comes) text += "\nThe file is not in the package. Find it later in Settings › Library.";
            if (Item.Problem.Length > 0) text += $"\nCannot come in. {Item.Problem}";
            return text.TrimStart('\n');
        }
    }

    internal void Refresh() { Raise(nameof(Detail)); Raise(nameof(IsOn)); }
}

/// <summary>The new items of one kind. Its check mark is for all of them.</summary>
public sealed class ImportGroup : Observable
{
    readonly Action _changed;
    public string Name { get; }
    public string Names { get; }
    public IReadOnlyList<ImportRow> Rows { get; }

    internal ImportGroup(Kind kind, IReadOnlyList<ImportRow> rows, Action changed)
    {
        (Rows, _changed) = (rows, changed);
        Name = rows.Count == 1 ? PackageText.One(kind) : $"{PackageText.Many(kind)} ({rows.Count})";
        var names = string.Join(kind.Key == "playlist" ? "; " : " · ", rows.Take(6).Select(r => r.Name));
        Names = rows.Count > 6 ? $"{names} · and {rows.Count - 6} more" : names;
    }

    public bool IsMixed => Rows.Any(r => r.IsOn == true) && Rows.Any(r => r.IsOn != true);
    public bool? IsOn
    {
        get => IsMixed ? null : Rows[0].IsOn;
        set
        {
            if (value == IsOn) return;
            // A click on the check mark for "some" takes all of them.
            foreach (var r in Rows) r.Item.Choice = value == false ? PackageChoice.Leave : PackageChoice.Add;
            _changed();
        }
    }

    internal void Refresh() { foreach (var r in Rows) r.Refresh(); Raise(nameof(IsMixed)); Raise(nameof(IsOn)); }
}

/// <summary>Settings › Library › Import. The parameter is the path of a package.</summary>
public sealed partial class ImportPage : Page
{
    PackageImport? _import;
    List<ImportRow> _different = [];
    List<ImportGroup> _new = [];
    CancellationTokenSource? _stop;
    /// <summary>The name of the undo step after the import; empty before.</summary>
    string _step = "";
    ServicePlan? _service;
    string _done = "";
    bool _here, _checks;

    public ImportPage() => InitializeComponent();

    /// <summary>Asks for a package and opens this page with it.</summary>
    public static async Task PickAsync(FrameworkElement from)
    {
        if (await Ask.PackageAsync(from) is { } file) MainWindow.Current?.OpenSettings(typeof(ImportPage), file);
    }

    protected override async void OnNavigatedTo(NavigationEventArgs e)
    {
        _here = true;
        SettingsNav.Show(Crumbs, Frame, SettingsNav.Root, SettingsNav.Library, new("Import", typeof(ImportPage)));
        var file = e.Parameter as string ?? "";
        if (!AppLibrary.IsOpen) { Say(InfoBarSeverity.Informational, "Your library is not open", "Choose “My library” under Settings › App › Demo data first."); return; }
        try
        {
            _import = await PackageImport.OpenAsync(file);
            if (_here) Fill(Path.GetFileName(file));
        }
        catch (CommandException x) { Say(InfoBarSeverity.Error, $"{Path.GetFileName(file)} cannot be imported", x.Message); }
        catch (Exception x) when (AppLibrary.IsDiskError(x)) { Say(InfoBarSeverity.Error, $"{Path.GetFileName(file)} cannot be read", (x.InnerException ?? x).Message); }
    }

    // A running import goes on, and says at its end that it is done.
    protected override void OnNavigatedFrom(NavigationEventArgs e) => _here = false;

    void Say(InfoBarSeverity severity, string title, string message = "") => (Result.Severity, Result.Title, Result.Message, Result.IsOpen) = (severity, title, message, true);

    void Fill(string file)
    {
        var import = _import!;
        PackageCard.Header = import.Head.Title;
        PackageCard.Description = $"{file} · made {LibrarySettingsPage.When(import.Head.Created.ToLocalTime())} · {LibrarySettingsPage.Size(import.Bytes)}";
        PackageCard.Visibility = Visibility.Visible;
        List<ImportRow> Rows(PackageState state) => import.Items.Where(i => i.State == state).OrderBy(i => PackageText.Place(i.Kind)).Select(i => new ImportRow(i, OnChoice)).ToList();
        DifferentList.ItemsSource = _different = Rows(PackageState.Different);
        NewList.ItemsSource = _new = Rows(PackageState.New).GroupBy(r => r.Item.Kind).Select(g => new ImportGroup(g.Key, g.ToList(), OnChoice)).ToList();
        DifferentBlock.Visibility = Ui.Vis(_different.Count > 0);
        NewBlock.Visibility = Ui.Vis(_new.Count > 0);
        Body.Visibility = Foot.Visibility = Visibility.Visible;
        Show();
    }

    /// <summary>A choice can change what other items need, so all of them are checked again.</summary>
    void OnChoice()
    {
        if (_checks) return;
        _checks = true;
        try { _import!.Check(); foreach (var r in _different) r.Refresh(); foreach (var g in _new) g.Refresh(); }
        finally { _checks = false; }
        Show();
    }

    void Show()
    {
        var import = _import!;
        Notes.Children.Clear();
        void Note(InfoBarSeverity severity, string title, string text) => Notes.Children.Add(new InfoBar { Severity = severity, Title = title, Message = text, IsOpen = true, IsClosable = false });
        var out_ = import.Items.Where(i => i.Problem.Length > 0).ToList();
        if (out_.Count > 0) Note(InfoBarSeverity.Warning, out_.Count == 1 ? "1 item cannot come in" : $"{out_.Count} items cannot come in", string.Join("\n", out_.Take(5).Select(i => $"{i.Name}: {i.Problem}")) + (out_.Count > 5 ? $"\nAnd {out_.Count - 5} more." : ""));
        if (import.Items.Count(i => i.Comes && i.IsWithoutFile) is > 0 and var files) Note(InfoBarSeverity.Warning, files == 1 ? "1 media file is not in the package" : $"{files} media files are not in the package", "Find them after the import in Settings › Library.");
        var later = import.Installable;
        var never = import.Fonts.Except(later).ToList();
        if (never.Count > 0) Note(InfoBarSeverity.Warning, never.Count == 1 ? "This PC does not have a font" : "This PC does not have some fonts", $"Install {string.Join(", ", never)} yourself, or the words show in another font. {(never.Count == 1 ? "It is" : "They are")} not in the package.");
        if (later.Count > 0) Note(InfoBarSeverity.Informational, later.Count == 1 ? "A font comes along" : "Fonts come along", $"This PC does not have {string.Join(", ", later)}. You can install {(later.Count == 1 ? "it" : "them")} after the import.");
        if (import.Unknown.Count > 0) Note(InfoBarSeverity.Informational, "Not on this PC", $"The content names {string.Join(", ", import.Unknown.Select(u => $"{u.Name} ({u.Kind})"))}. Set up something with the same name, or that part does nothing.");
        if (import.Starts.Count > 0) Note(InfoBarSeverity.Informational, import.Starts.Count == 1 ? "A macro starts by itself" : "Macros start by themselves", $"{string.Join(", ", import.Starts)}. Look at the triggers in Settings › Macros before a service.");
        int coming = import.Items.Count(i => i.Comes), same = import.Items.Count(i => i.State == PackageState.Same);
        FootText.Text = same == 0 ? "" : same == import.Items.Count ? "Your library has all of this already." : same == 1 ? "1 item is here already and is the same." : $"{same} items are here already and are the same.";
        (MainButton.Content, MainButton.IsEnabled) = (coming == 0 ? "Import" : $"Import {PackageText.Items(coming)}", coming > 0);
        OtherButton.Content = "Cancel";
    }

    async void OnMain(object sender, RoutedEventArgs e)
    {
        if (_step.Length > 0) { if (_service is { } plan) { LiveState.Current.OpenPlan(plan); MainWindow.Current?.GoTo("show"); } return; }
        if (_stop is not null) return;
        var import = _import!;
        int count = import.Items.Count(i => i.Comes);
        using var stop = _stop = new CancellationTokenSource();
        Wait(true);
        string? failed = null;
        try
        {
            await import.RunAsync(new Progress<(string File, double Part)>(p => { if (_stop is not null) (Busy.IsIndeterminate, Busy.Value, FootText.Text) = (false, p.Part, $"Copying {p.File}"); }), stop.Token, Caller.User);
        }
        catch (OperationCanceledException) { failed = ""; }
        catch (CommandException x) { failed = x.Message; }
        finally { _stop = null; Wait(false); }
        if (failed is null || import.IsIn) Done(import, count, failed ?? "");
        else
        {
            if (failed.Length == 0) Say(InfoBarSeverity.Informational, "Nothing was imported", "You stopped the import.");
            else if (_here) Say(InfoBarSeverity.Error, "Nothing was imported", failed);
            else LiveState.Current.Announce($"Nothing was imported: {failed}");
            // The library can be another one than before the copy.
            if (AppLibrary.IsOpen && _here) { try { import.Compare(); Fill(Path.GetFileName(import.File)); } catch (CommandException) { } }
            Scroller.ChangeView(null, 0, null);
        }
    }

    void Wait(bool on)
    {
        Body.IsHitTestVisible = MainButton.IsEnabled = !on;
        DifferentList.IsEnabled = NewList.IsEnabled = !on;
        Busy.Visibility = Ui.Vis(on);
        Busy.IsIndeterminate = on;
        if (on) { FootText.Text = ""; OtherButton.Content = "Cancel"; Result.IsOpen = false; }
    }

    /// <param name="notSaved">Why the disk did not take it yet; empty when it did.</param>
    void Done(PackageImport import, int count, string notSaved)
    {
        _done = $"Imported {PackageText.Items(count)}";
        if (!_here) { LiveState.Current.Announce(notSaved.Length > 0 ? $"{_done} from {import.Head.Title}, but they are not saved yet" : $"{_done} from {import.Head.Title}"); return; }
        _step = UndoStack.Edit.UndoName;
        _service = import.Service;
        Body.Visibility = Visibility.Collapsed;
        if (notSaved.Length > 0) Say(InfoBarSeverity.Warning, $"{_done}, but they are not saved yet", notSaved);
        else Say(InfoBarSeverity.Success, _done, _service is null ? "" : $"{_service.ShortName} is in the list of services.");
        ShowFonts(import);
        FootText.Text = "";
        (MainButton.Content, MainButton.Visibility, MainButton.IsEnabled) = ("Open service", Ui.Vis(_service is not null), true);
        OtherButton.Content = "Undo";
        Scroller.ChangeView(null, 0, null);
    }

    /// <summary>The fonts that the new content needs, with the button that installs them.</summary>
    void ShowFonts(PackageImport import)
    {
        Fonts.Children.Clear();
        if (import.FontProblems.Count > 0) Fonts.Children.Add(new InfoBar { Severity = InfoBarSeverity.Warning, IsOpen = true, IsClosable = false, Title = import.FontProblems.Count == 1 ? "1 font file did not come in" : $"{import.FontProblems.Count} font files did not come in", Message = string.Join("\n", import.FontProblems.Take(5)) + (import.FontProblems.Count > 5 ? $"\nAnd {import.FontProblems.Count - 5} more." : "") });
        var stored = import.Fonts.Select(LibraryFonts.Find).OfType<LibraryFont>().Where(f => f.Place == FontPlace.Stored).ToList();
        if (stored.Count == 0) return;
        var install = new Button { Content = "Install…" };
        AutomationProperties.SetAutomationId(install, "ImportInstallFonts");
        install.Click += async (_, _) => { await FontDialog.ShowAsync(XamlRoot, stored); if (_here) ShowFonts(import); };
        Fonts.Children.Add(new InfoBar { Severity = InfoBarSeverity.Warning, IsOpen = true, IsClosable = false, ActionButton = install, Title = stored.Count == 1 ? $"The font {stored[0].Family} is not on this PC" : $"{stored.Count} fonts are not on this PC", Message = $"{(stored.Count == 1 ? "Its words" : $"{Shortcuts.Some(stored.Select(f => f.Family).ToList())}. Their words")} show in another font until you install {(stored.Count == 1 ? "it" : "them")}." });
    }

    void OnOther(object sender, RoutedEventArgs e)
    {
        if (_stop is { } stop) { stop.Cancel(); return; }
        if (_step.Length == 0) { SettingsNav.Open(Frame, SettingsNav.Library); return; }
        if (UndoStack.Edit.UndoName != _step) { Say(InfoBarSeverity.Informational, "Something else changed since then", "Use Undo on the Edit page, one step at a time."); return; }
        UndoStack.Edit.Undo();
        Fonts.Children.Clear();
        Foot.Visibility = Visibility.Collapsed;
        Say(InfoBarSeverity.Success, "The import is undone", "The library is as it was before.");
    }
}
