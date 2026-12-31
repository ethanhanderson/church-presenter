using ChurchPresenter.Data;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Controls.Editor;

/// <summary>The fields of the builds of some objects, for one way: in or out. They change nothing by themselves; the owner of the objects does.</summary>
public sealed partial class BuildFields : UserControl
{
    bool _loading;

    public BuildFields()
    {
        InitializeComponent();
        Delay.Maximum = ObjectBuild.LongestDelay;
        Delay.Changed += (v, done) => Tell("delay", b => b with { Delay = v }, done);
        Delay.Stepped += by => Tell("delay", b => b with { Delay = by(b.Delay) }, true);
    }

    /// <summary>The start of the AutomationIds.</summary>
    public string Id
    {
        set
        {
            foreach (var (element, name) in new (FrameworkElement, string)[] { (Start, "Start"), (Delay, "Delay"), (Move, "Move"), (Lines, "Lines") }) AutomationProperties.SetAutomationId(element, value + name);
        }
    }

    /// <summary>What a change does to each build, and whether the change is over. The first part is the name of the value.</summary>
    internal event Action<string, Func<ObjectBuild, ObjectBuild>, bool>? Changed;
    /// <summary>The user wants to pick the transition; the picker opens at this element.</summary>
    internal event Action<FrameworkElement>? MoveAsked;

    void Tell(string key, Func<ObjectBuild, ObjectBuild> change, bool done) { if (!_loading) Changed?.Invoke(key, change, done); }

    /// <param name="hasWords">Some of the objects have words, so these can come line by line.</param>
    internal void Show(IReadOnlyList<ObjectBuild> builds, bool hasWords)
    {
        if (builds.Count == 0) return;
        _loading = true;
        var one = builds[0];
        Start.SelectedIndex = builds.All(b => b.Start == one.Start) ? (int)one.Start : -1;
        Delay.Show(builds.All(b => b.Delay == one.Delay) ? one.Delay : double.NaN);
        MoveText.Text = builds.All(b => b.Moves == one.Moves) ? one.Moves.Text : "Mixed";
        AutomationProperties.SetName(Move, $"Transition, {MoveText.Text}");
        ToolTipService.SetToolTip(Move, $"Transition: {MoveText.Text}");
        Lines.Visibility = Ui.Vis(hasWords);
        Lines.IsChecked = builds.All(b => b.ByLine == one.ByLine) ? one.ByLine : null;
        _loading = false;
    }

    void OnStart(object s, SelectionChangedEventArgs e) { if (Start.SelectedIndex is >= 0 and var v) Tell("start", b => b with { Start = (BuildStart)v }, true); }
    void OnMove(object s, RoutedEventArgs e) => MoveAsked?.Invoke(Move);
    void OnLines(object s, RoutedEventArgs e) { bool on = Lines.IsChecked == true; Tell("lines", b => b with { ByLine = on }, true); }
}
