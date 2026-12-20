using ChurchPresenter.Data;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace ChurchPresenter.Pages;

/// <summary>Settings › Stage layouts. The layouts are drawn in the Edit page; this page lists them and opens one there.</summary>
public sealed partial class StageLayoutsSettingsPage : Page
{
    public StageLayoutsSettingsPage()
    {
        InitializeComponent();
        LayoutGallery.ItemsSource = StageLayout.All;
    }

    protected override void OnNavigatedTo(NavigationEventArgs e) => SettingsNav.Show(Crumbs, Frame, SettingsNav.Root, SettingsNav.StageLayouts);

    void OnLayoutInvoked(ItemsView sender, ItemsViewItemInvokedEventArgs args)
    {
        if (args.InvokedItem is StageLayout l) EditPage.Open(l);
    }

    /// <summary>Adds the layout as one undo step, as the Edit page's New menu does, so Undo in the editor removes it again.</summary>
    void OnNewLayout(object sender, RoutedEventArgs e)
    {
        var layout = StageLayout.Blank();
        UndoStack.Edit.Do("New stage layout", () => StageLayout.All.Add(layout), () => StageLayout.All.Remove(layout));
        EditPage.Open(layout);
    }
}
