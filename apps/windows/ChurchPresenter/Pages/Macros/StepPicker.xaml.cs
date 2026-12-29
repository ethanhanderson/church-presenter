using ChurchPresenter.Controls;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;

namespace ChurchPresenter.Pages.Macros;

/// <summary>The list of all kinds of steps with a search. Enter takes the first one, and the Down key goes from the search into the list.</summary>
public sealed partial class StepPicker : UserControl
{
    public StepPicker() => InitializeComponent();

    /// <summary>Raised when the operator chose a kind.</summary>
    public event Action<StepKind>? Picked;

    /// <summary>Call when the flyout opens: the search is empty and has the focus.</summary>
    public void Reset()
    {
        Search.Text = "";
        Fill();
        Search.Focus(FocusState.Programmatic);
    }

    List<StepKind> Found => StepKind.All.Where(k => k.Matches(Search.Text)).ToList();

    void Fill()
    {
        var found = Found;
        Groups.Source = found.GroupBy(k => k.Group).Select(g => new StepKindGroup(g.Key, g)).ToList();
        Kinds.ItemsSource = Groups.View;
        Nothing.Visibility = Ui.Vis(found.Count == 0);
    }

    void OnSearch(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args) { if (args.Reason == AutoSuggestionBoxTextChangeReason.UserInput) Fill(); }

    void OnSubmit(AutoSuggestBox sender, AutoSuggestBoxQuerySubmittedEventArgs args) { if (Search.Text.Trim().Length > 0 && Found is [var first, ..]) Picked?.Invoke(first); }

    void OnSearchKey(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key != Windows.System.VirtualKey.Down || Found is not [var first, ..]) return;
        e.Handled = true;
        (Kinds.ContainerFromItem(first) as Control)?.Focus(FocusState.Keyboard);
    }

    void OnPicked(object sender, ItemClickEventArgs e) { if (e.ClickedItem is StepKind kind) Picked?.Invoke(kind); }
}
