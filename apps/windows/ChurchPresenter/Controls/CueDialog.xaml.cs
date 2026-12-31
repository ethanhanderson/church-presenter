using System.Collections.ObjectModel;
using ChurchPresenter.Data;
using ChurchPresenter.Pages.Macros;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Controls;

/// <summary>
/// Makes or changes a cue. It works on copies of the actions, so Cancel changes nothing and Save is one undo step. ProPresenter
/// builds a cue by drags from a palette and a menu on each action; here each action has its own editor in the row.
/// </summary>
public sealed partial class CueDialog : ContentDialog
{
    public ObservableCollection<StepRow> Rows { get; } = [];

    CueDialog(XamlRoot root, string title, string action, string name, IEnumerable<MacroStep> actions)
    {
        InitializeComponent();
        XamlRoot = root;
        // A dialog sits in the popup layer, so it does not inherit the theme that Settings puts on the window content.
        RequestedTheme = (root.Content as FrameworkElement)?.ActualTheme ?? ElementTheme.Default;
        (Title, PrimaryButtonText, NameBox.Text) = (title, action, name);
        foreach (var step in actions) Rows.Add(RowOf(step));
        Rows.CollectionChanged += (_, _) => Check();
        Check();
    }

    /// <summary>Asks for a new cue and puts it under a header. Returns null when the operator cancels.</summary>
    public static async Task<ServiceItem?> AddAsync(XamlRoot root, ServiceSection? under, int? index = null)
    {
        var dialog = new CueDialog(root, "New cue", "Add cue", Library.FreeName("Cue", LiveState.Current.Items.Select(i => i.Title)), []);
        if (await dialog.AskAsync() != ContentDialogResult.Primary) return null;
        var item = LiveState.CueItem(dialog.NameBox.Text.Trim(), dialog.Rows.Select(r => r.Step).ToArray());
        LiveState.Current.AddItem(item, under, index);
        return item;
    }

    public static async Task EditAsync(XamlRoot root, ServiceItem cue)
    {
        if (cue.Slides.Count == 0) return;
        var dialog = new CueDialog(root, "Edit cue", "Save", cue.Title, ContentLinks.Unpack<ServiceItem>(ContentLinks.Pack(cue).Json).Slides[0].Actions.Steps);
        if (await dialog.AskAsync() == ContentDialogResult.Primary) LiveState.Current.EditCue(cue, dialog.NameBox.Text.Trim(), dialog.Rows.Select(r => r.Step).ToArray());
    }

    StepRow RowOf(MacroStep step) => StepRow.For(step, stale: row => DispatcherQueue.TryEnqueue(() => { if (Rows.IndexOf(row) is >= 0 and var at) Rows[at] = RowOf(step); }));

    void Check()
    {
        for (int i = 0; i < Rows.Count; i++) Rows[i].Number = i + 1;
        NoSteps.Visibility = Ui.Vis(Rows.Count == 0);
        IsPrimaryButtonEnabled = NameBox.Text.Trim().Length > 0;
    }

    void OnNameChanged(object sender, TextChangedEventArgs e) => Check();

    void OnAddOpening(object? sender, object e)
    {
        AddMenu.Items.Clear();
        SlideActionMenu.AddChoices(AddMenu.Items, LiveState.Current, step =>
        {
            var row = RowOf(step);
            Rows.Add(row);
            StepList.ScrollIntoView(row);
        });
    }

    void OnRemove(object sender, RoutedEventArgs e) { if ((sender as FrameworkElement)?.Tag is StepRow row) Rows.Remove(row); }

    /// <summary>A box that still has the focus gives its text to the step only when it loses it, so it loses it first.</summary>
    void OnSave(ContentDialog sender, ContentDialogButtonClickEventArgs args) => NameBox.Focus(FocusState.Programmatic);
}
