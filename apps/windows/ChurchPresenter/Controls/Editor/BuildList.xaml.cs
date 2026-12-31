using System.Collections.ObjectModel;
using ChurchPresenter.Data;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Controls.Editor;

/// <summary>One build in the list. It does not change; the list makes other rows.</summary>
/// <param name="Clicks">The click that runs it, as "1" or "2–4". Empty for one that needs no click.</param>
public sealed partial record BuildRow(CanvasObject Object, bool Goes, ObjectBuild Build, string Clicks, bool IsFirst)
{
    public string Glyph => Goes ? "\uEDE1" : "\uE8B5";
    public string ClicksTip => Clicks.Length == 0 ? "It needs no click" : Clicks.Contains('–') ? $"Clicks {Clicks}" : $"Click {Clicks}";
    string Starts => Build.Start switch
    {
        BuildStart.With => IsFirst ? "With the slide" : "With the one before",
        BuildStart.After => IsFirst ? "After the slide" : "After the one before",
        _ => "On a click",
    };
    public string How => string.Join(" · ", new[] { Starts, Build.Delay > 0 ? $"waits {Build.Delay:0.##} s" : "", Build.ByLine ? "line by line" : "", Build.Move?.Text ?? "" }.Where(s => s.Length > 0));
    public string Name => $"{Object.Name} {(Goes ? "goes out" : "comes in")}, {How}";
    public string MoreName => $"More for the build of {Object.Name}";
    public override string ToString() => Name;
}

/// <summary>The builds of a slide or a theme slide. Each change is one undo step.</summary>
public sealed partial class BuildList : UserControl
{
    readonly ObservableCollection<BuildRow> _rows = [];

    public BuildList()
    {
        InitializeComponent();
        Rows.ItemsSource = _rows;
    }

    /// <summary>The user clicked a build: the editor shows its object.</summary>
    internal event Action<CanvasObject>? Picked;

    internal void Show(IEnumerable<CanvasObject>? objects)
    {
        var all = objects?.ToList() ?? [];
        var builds = SlideBuilds.Of(all);
        var rows = SlideBuilds.Rows(all).Select((r, i) => new BuildRow(r.Object, r.Goes, r.Build, builds.ClicksOf(r.Object) is var (comes, goes) && (r.Goes ? goes : comes) is var on && on != "0" ? on : "", i == 0)).ToList();
        if (!rows.SequenceEqual(_rows))
        {
            _rows.Clear();
            foreach (var r in rows) _rows.Add(r);
        }
        Rows.Visibility = Ui.Vis(rows.Count > 0);
        Hint.Visibility = Ui.Hide(rows.Count > 0);
    }

    void Arrange(IEnumerable<BuildRow> rows)
    {
        var order = rows.Select(r => (r.Object, r.Goes, r.Build)).ToList();
        // A build out over the build in of its object goes back under it, so that is no change.
        if (!order.Select(r => r.Build.Order).SequenceEqual(order.Select(r => r.Build.Order).Order()) || order.Select(r => r.Build.Order).Distinct().Count() < order.Count) SlideBuilds.Arrange(order);
    }

    void OnRow(object sender, ItemClickEventArgs e) { if (e.ClickedItem is BuildRow row) Picked?.Invoke(row.Object); }

    void OnDragged(ListViewBase sender, DragItemsCompletedEventArgs args)
    {
        if (args.DropResult == Windows.ApplicationModel.DataTransfer.DataPackageOperation.Move) Arrange(_rows.ToList());
    }

    void OnMore(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: BuildRow row } button || _rows.IndexOf(row) is not (>= 0 and var at)) return;
        void Move(int to) { var rows = _rows.ToList(); rows.RemoveAt(at); rows.Insert(to, row); Arrange(rows); }
        var menu = new MenuFlyout();
        menu.Items.Add(BinMenu.Command("Select the object", "\uE8B0", true, () => Picked?.Invoke(row.Object)));
        menu.Items.Add(new MenuFlyoutSeparator());
        menu.Items.Add(BinMenu.Command("Move up", "\uE74A", at > 0, () => Move(at - 1)));
        menu.Items.Add(BinMenu.Command("Move down", "\uE74B", at < _rows.Count - 1, () => Move(at + 1)));
        menu.Items.Add(new MenuFlyoutSeparator());
        menu.Items.Add(BinMenu.Command("Remove", "\uE74D", true, () =>
        {
            void Put(ObjectBuild? b) { if (row.Goes) row.Object.GoesOut = b; else row.Object.ComesIn = b; }
            UndoStack.Edit.Do("Remove build", () => Put(null), () => Put(row.Build));
        }));
        menu.ShowAt(button);
    }
}
