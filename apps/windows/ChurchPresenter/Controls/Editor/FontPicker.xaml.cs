using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.System;

namespace ChurchPresenter.Controls.Editor;

/// <summary>One font of the list. The same font can be in two groups, so a row is not a record.</summary>
public sealed partial class FontRow(string name)
{
    public string Name => name;
    public FontFamily Face => new(name);
    public override string ToString() => name;
}

public sealed partial class FontGroup(string name, IEnumerable<FontRow> rows) : List<FontRow>(rows)
{
    public string Name => name;
    public override string ToString() => name;
}

/// <summary>Picks a font. Ensures: Changed comes only from the user, with false while the list is still open.</summary>
public sealed partial class FontPicker : UserControl
{
    string _name = "", _last = "";
    bool _filling;

    public FontPicker()
    {
        InitializeComponent();
        Loaded += (_, _) => { AutomationProperties.SetAutomationId(Button, AutomationProperties.GetAutomationId(this)); AutomationProperties.SetName(Button, $"Font: {NameText.Text}"); };
    }

    public event Action<string, bool>? Changed;

    /// <summary>The fonts that the content uses now. They come first.</summary>
    internal Func<IEnumerable<string>>? Used { get; set; }

    /// <param name="name">Null when the objects have different fonts.</param>
    public void Show(string? name)
    {
        _name = name ?? "";
        NameText.Text = name ?? "Mixed";
        AutomationProperties.SetName(Button, $"Font: {NameText.Text}");
    }

    void OnOpening(object? sender, object e)
    {
        _last = _name;
        Search.Text = "";
        Fill();
    }

    void OnOpened(object? sender, object e)
    {
        Search.Focus(FocusState.Programmatic);
        if (Rows.SelectedItem is { } row) Rows.ScrollIntoView(row, ScrollIntoViewAlignment.Leading);
    }

    void OnClosed(object? sender, object e)
    {
        if (_name != _last && _name.Length > 0) Changed?.Invoke(_name, true);
        // The samples need not stay in memory.
        _filling = true;
        Rows.ItemsSource = null;
        _filling = false;
    }

    void Fill()
    {
        _filling = true;
        var words = Search.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        bool Fits(string name) => words.All(w => name.Contains(w, StringComparison.CurrentCultureIgnoreCase));
        var used = (Used?.Invoke() ?? []).Distinct(StringComparer.OrdinalIgnoreCase).Where(n => FontFacts.Has(n) && Fits(n)).Order(StringComparer.CurrentCultureIgnoreCase).ToList();
        var groups = new List<FontGroup> { new("In use here", used.Select(n => new FontRow(n))), new("All fonts", FontFacts.All.Where(Fits).Select(n => new FontRow(n))) };
        Groups.Source = groups;
        Rows.ItemsSource = Groups.View;
        Rows.SelectedItem = groups[1].Find(r => string.Equals(r.Name, _name, StringComparison.OrdinalIgnoreCase));
        Nothing.Visibility = Ui.Vis(groups.TrueForAll(g => g.Count == 0));
        _filling = false;
    }

    void OnSearch(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs e) { if (Pop.IsOpen) Fill(); }

    // The arrow keys try the fonts while the user can still type.
    void OnSearchKey(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Enter) { if (Rows.SelectedIndex < 0 && Rows.Items.Count > 0) Rows.SelectedIndex = 0; Pop.Hide(); }
        else if (e.Key is VirtualKey.Down or VirtualKey.Up && Rows.Items.Count > 0)
        {
            Rows.SelectedIndex = Math.Clamp(Rows.SelectedIndex + (e.Key == VirtualKey.Down ? 1 : -1), 0, Rows.Items.Count - 1);
            Rows.ScrollIntoView(Rows.SelectedItem);
        }
        else return;
        e.Handled = true;
    }

    void OnPicked(object sender, SelectionChangedEventArgs e)
    {
        if (_filling || Rows.SelectedItem is not FontRow row || row.Name == _name) return;
        Show(row.Name);
        Changed?.Invoke(row.Name, false);
    }

    void OnClicked(object sender, ItemClickEventArgs e) => DispatcherQueue.TryEnqueue(Pop.Hide);
}
