using System.Collections.ObjectModel;
using ChurchPresenter.Data;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Controls.Editor;

/// <summary>
/// The fills of a box, of words or of a border: a line for each one, the highest first. Ensures: Changed comes only from the user, with
/// the name of the step, the new list with the lowest first, and false for a value that still moves.
/// </summary>
public sealed partial class FillList : UserControl
{
    readonly ObservableCollection<FillRow> _rows = [];
    readonly Flyout _flyout;
    readonly FillEditor _editor = new();
    FillRow? _open;
    bool _opens;

    public FillList()
    {
        InitializeComponent();
        Lines.ItemsSource = _rows;
        _flyout = (Flyout)Resources["Editing"];
        _flyout.Content = _editor;
        _flyout.Closed += (_, _) => { _open = null; Closed?.Invoke(); };
        _editor.Changed += (use, done) => { if (_open is { } row) Set(row, "Change fill", _ => use, done); };
        _editor.Leaves += _flyout.Hide;
    }

    /// <summary>The start of the AutomationIds of the lines.</summary>
    public string Id { get; set; } = "";
    /// <summary>What a screen reader calls one of them.</summary>
    public string Thing { get; set; } = "Fill";
    /// <summary>A fill can be glass or another material. It bends what is behind it, so only boxes and shapes can have it.</summary>
    public bool TakesGlass { get; set; }
    public Shader? Within { get => _editor.Within; set => _editor.Within = value; }
    public int Count => _rows.Count;
    /// <summary>The values of a fill are open, so the last fill can be clear for a moment.</summary>
    public bool IsOpen => _open is not null;

    public event Action<string, IReadOnlyList<FillUse>, bool>? Changed;
    public event Action? Closed;

    /// <param name="fills">The lowest one first.</param>
    /// <param name="mixed">The objects do not have the same ones.</param>
    public void Show(IReadOnlyList<FillUse> fills, bool mixed)
    {
        Mixed.Visibility = Ui.Vis(mixed);
        while (_rows.Count > fills.Count) _rows.RemoveAt(_rows.Count - 1);
        for (int i = 0; i < fills.Count; i++)
        {
            var use = fills[^(i + 1)];
            if (i < _rows.Count) _rows[i].Use = use; else _rows.Add(new(this, use));
            _rows[i].Place = i + 1;
        }
        if (_open is { } open) { if (_rows.Contains(open)) _editor.Show(open.Use); else _flyout.Hide(); }
        // The line of a new fill is there only now.
        if (!_opens || _rows.Count == 0) return;
        _opens = false;
        DispatcherQueue.TryEnqueue(() =>
        {
            UpdateLayout();
            if (_rows.Count > 0 && Lines.ContainerFromIndex(0) is ListViewItem { ContentTemplateRoot: FillLine line }) Edit(_rows[0], line);
        });
    }

    /// <summary>The next list to show has a new fill on top, and its values open.</summary>
    public void OpenNext() => _opens = true;

    /// <summary>The fills that show, with another one on top.</summary>
    public IReadOnlyList<FillUse> With(FillUse use) => Now().Append(use).ToArray();

    FillUse[] Now() => _rows.Reverse().Select(r => r.Use).ToArray();
    void Tell(string step, bool done) => Changed?.Invoke(step, Now(), done);

    internal void Edit(FillRow row, FrameworkElement at)
    {
        _open = row;
        _editor.Begin(row.Use, TakesGlass);
        _flyout.ShowAt(at);
    }

    internal void Set(FillRow row, string step, Func<FillUse, FillUse> change, bool done)
    {
        row.Use = change(row.Use);
        Tell(step, done);
    }

    internal void Remove(FillRow row) { _rows.Remove(row); Tell("Remove fill", true); }
    internal void Duplicate(FillRow row) { _rows.Insert(_rows.IndexOf(row), new(this, row.Use)); Tell("Duplicate fill", true); }

    internal void Move(FillRow row, int by)
    {
        int from = _rows.IndexOf(row), to = from + by;
        if (to < 0 || to >= _rows.Count) return;
        _rows.Move(from, to);
        Tell("Move fill", true);
    }

    void OnClicked(object sender, ItemClickEventArgs e) { if (e.ClickedItem is FillRow row && Lines.ContainerFromItem(row) is ListViewItem line) Edit(row, line); }
    void OnDragged(ListViewBase sender, DragItemsCompletedEventArgs args) => Tell("Move fill", true);
}
