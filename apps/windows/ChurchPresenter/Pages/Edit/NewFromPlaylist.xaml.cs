using ChurchPresenter.Commands;
using ChurchPresenter.Controls;
using ChurchPresenter.Data;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.System;

namespace ChurchPresenter.Pages.Edit;

/// <summary>A service of a playlist file, or one line of it, with the choice of the user.</summary>
public sealed partial class PlaylistRow : Observable
{
    readonly Action _changed;
    readonly PlaylistImport.Service? _service;
    readonly PlaylistImport.Line? _line;

    internal PlaylistRow(PlaylistImport.Service service, Action changed) => (_service, _changed) = (service, changed);
    internal PlaylistRow(PlaylistImport.Line line, Action changed) => (_line, _changed) = (line, changed);

    internal PlaylistImport.Service? Service => _service;
    bool IsHeader => _line?.Kind == PlaylistItemKind.Header;
    /// <summary>The user can choose it. A service that the library has stays as it is.</summary>
    public bool Can => _service is { } s ? s.Here is null : !IsHeader && _line!.Problem.Length == 0;
    public bool? IsOn
    {
        get => Can && (_service?.IsOn ?? _line!.IsOn);
        set
        {
            if (!Can || value == IsOn) return;
            if (_service is not null) _service.IsOn = value == true; else _line!.IsOn = value == true;
            Raise(nameof(IsOn));
            _changed();
        }
    }

    public string Title => _service is { } s ? $"{s.Date:ddd, MMM d, yyyy}" : _line!.Name;
    public string Text => _service is not { } s ? _line!.Text : string.Join(" · ", new[]
    {
        s.Name, s.Here is not null ? "already here" : "", Count(s, PlaylistItemKind.Presentation, "presentation"), Count(s, PlaylistItemKind.Cue, "cue"),
    }.Where(t => t.Length > 0));

    static string Count(PlaylistImport.Service s, PlaylistItemKind kind, string word) => s.Lines.Count(l => l.Kind == kind && l.Comes) switch { 0 => "", 1 => $"1 {word}", var n => $"{n} {word}s" };

    public string Differences => _line is null ? "" : string.Join(" ", _line.Notes.Select(n => n.Slides.Count > 0 ? $"{n.Text} {n.Where}." : n.Text));
    public Visibility DifferencesVisibility => Ui.Vis(Differences.Length > 0);
    public Visibility HeaderVisibility => Ui.Vis(IsHeader);
    public Visibility ItemVisibility => Ui.Vis(!IsHeader);
    public Brush? Color => _line?.Item.Color is { } c ? Ui.Brush(c) : null;

    public void Refresh() { Raise(nameof(Title)); Raise(nameof(Text)); Raise(nameof(IsOn)); }

    // List rows and UI Automation read the name from ToString.
    public override string ToString() => IsHeader ? $"{Title}, header" : $"{Title}, {Text}{(Differences.Length > 0 ? $", {Differences}" : "")}{(IsOn == true ? ", comes in" : "")}";
}

/// <summary>
/// Makes services from a playlist file of ProPresenter. It shows what each line will be, and nothing is in the library until the user accepts. What the
/// library has already stays as it is.
/// </summary>
public sealed partial class NewFromPlaylist : UserControl
{
    readonly CancellationTokenSource _cancel = new();
    PlaylistImport? _import;
    List<PlaylistRow> _rows = [];
    Action<int> _ready = _ => { };

    public NewFromPlaylist() => InitializeComponent();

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

    async Task Read(string path)
    {
        Show("Reading the playlist");
        try { _import = await PlaylistImport.OpenAsync(path, new Progress<double>(p => { if (_import is null && !_cancel.IsCancellationRequested) Show("Reading the playlist and its media", p); }), _cancel.Token); }
        catch (OperationCanceledException) { return; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Fail("There is nothing to import", e.Message); return; }
        if (_cancel.IsCancellationRequested) return;
        Busy.Visibility = Visibility.Collapsed;
        NameBox.Visibility = Ui.Vis(_import.Services.Any(s => s.HasOnlyDate));
        TimeBox.Time = _import.Time;
        TimeBox.IsEnabled = true;
        _rows = _import.Services.Select(s => new PlaylistRow(s, Count)).ToList();
        Services.ItemsSource = _rows;
        Services.SelectedItem = _rows.Find(r => r.Can) ?? _rows[0];
        Count();
        Services.Focus(FocusState.Programmatic);
    }

    void Count()
    {
        int on = _rows.Count(r => r.IsOn == true), can = _rows.Count(r => r.Can);
        AllBox.IsChecked = on == 0 ? false : on == can ? true : null;
        AllBox.IsEnabled = can > 0;
        AllBox.Content = can == _rows.Count ? $"{on} of {can} services" : $"{on} of {can} new services";
        foreach (var r in _rows) r.Refresh();
        var outside = _import!.Outside;
        (Outside.Title, Outside.Message, Outside.IsOpen) = (outside.Count == 1 ? "One cue works outside of the app" : $"{outside.Count} cues work outside of the app", string.Join("\n", outside.Take(4).Append(outside.Count > 4 ? "…" : "").Where(t => t.Length > 0)), outside.Count > 0);
        var not = _import.NotHere;
        (NotHere.Message, NotHere.IsOpen) = ($"They do nothing until you add: {string.Join(", ", not.Take(8))}{(not.Count > 8 ? $" and {not.Count - 8} more" : "")}.", not.Count > 0);
        _ready(on);
    }

    void OnAll(object sender, RoutedEventArgs e)
    {
        // A click on the check mark for "some" takes all of them.
        bool on = _rows.Any(r => r.Can && r.IsOn != true);
        foreach (var r in _rows) r.IsOn = on;
        Count();
    }

    void OnName(object sender, RoutedEventArgs e)
    {
        if (_import is null || NameBox.Text.Trim() == _import.Name) return;
        _import.Name = NameBox.Text;
        Again();
    }

    void OnNameKey(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key != VirtualKey.Enter) return;
        OnName(sender, e);
        e.Handled = true; // Enter in the box does not import yet.
    }

    void OnTime(object sender, TimePickerValueChangedEventArgs e)
    {
        if (_import is null || e.NewTime == _import.Time) return;
        _import.Time = e.NewTime;
        Again();
    }

    /// <summary>Another name can be the one of a service that the library has.</summary>
    void Again()
    {
        int at = Services.SelectedIndex;
        _rows = _import!.Services.Select(s => new PlaylistRow(s, Count)).ToList();
        Services.ItemsSource = _rows;
        Services.SelectedIndex = at;
        Count();
    }

    void OnRowKey(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key != VirtualKey.Space || (sender as ListView)?.SelectedItem is not PlaylistRow { Can: true } row) return;
        row.IsOn = row.IsOn != true;
        e.Handled = true;
    }

    void OnService(object sender, SelectionChangedEventArgs e) => Lines.ItemsSource = (Services.SelectedItem as PlaylistRow)?.Service?.Lines.Select(l => new PlaylistRow(l, Count)).ToList();

    /// <summary>Asks about a playlist file, and puts the services into the library. Returns them; none when the user cancels.</summary>
    public static async Task<IReadOnlyList<ServicePlan>> ShowAsync(XamlRoot root, string path)
    {
        // The window can be as short as 700; leave room for the title of the dialog and its buttons.
        var content = new NewFromPlaylist { Width = Math.Clamp(root.Size.Width - 160, 700, 940), Height = Math.Clamp(root.Size.Height - 240, 360, 600) };
        var dialog = new ContentDialog
        {
            XamlRoot = root, Title = "Import services from ProPresenter", Content = content, PrimaryButtonText = "Import", CloseButtonText = "Cancel", DefaultButton = ContentDialogButton.Primary,
            IsPrimaryButtonEnabled = false, RequestedTheme = App.Theme, Style = (Style)Application.Current.Resources["DefaultContentDialogStyle"],
        };
        dialog.Resources["ContentDialogMaxWidth"] = 1040.0;
        dialog.Resources["ContentDialogMaxHeight"] = 860.0;
        content._ready = n => (dialog.IsPrimaryButtonEnabled, dialog.PrimaryButtonText) = (n > 0, n switch { 0 => "Import", 1 => "Import 1 service", _ => $"Import {n} services" });
        dialog.Opened += async (_, _) => await content.Read(path);
        dialog.Closing += (_, _) => content._cancel.Cancel();
        IReadOnlyList<ServicePlan> made = [];
        bool runs = false;
        dialog.PrimaryButtonClick += async (_, e) =>
        {
            e.Cancel = true; // It closes when the services are in the library.
            dialog.IsPrimaryButtonEnabled = content.IsEnabled = false;
            content.Show("Importing the services");
            runs = true;
            try
            {
                var progress = new Progress<(string File, double Part)>(p => { if (runs) content.Show($"Copying {p.File}", p.Part); });
                made = content._import!.MadeBy(await content._import.RunAsync(progress: progress, cancel: content._cancel.Token, by: Caller.User));
                runs = false;
                dialog.Hide();
            }
            catch (OperationCanceledException) { runs = false; }
            catch (CommandException x) { runs = false; content.Fail("The import did not work", x.Message); dialog.IsPrimaryButtonEnabled = content.IsEnabled = true; }
        };
        try { await dialog.AskAsync(now: true); }
        finally
        {
            // A canceled copy still reads the file for a moment.
            while (runs) await Task.Delay(50);
            content._import?.Dispose();
        }
        return made;
    }
}
