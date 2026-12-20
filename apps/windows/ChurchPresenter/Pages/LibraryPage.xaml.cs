using ChurchPresenter.Data;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace ChurchPresenter.Pages;

/// <summary>A folder in the library tree: a filter over <see cref="Library.All"/>, or a service.</summary>
public sealed record LibNode(string Label, Func<LibraryEntry, bool> Match, string[] Path, string? Service = null, int? Count = null)
{
    // The label only: the list beside the tree already shows what is in the folder.
    public override string ToString() => Label;
}

public sealed partial class LibraryPage : Page
{
    LibNode _node = null!;
    string _target = Library.Services[0];

    public LibraryPage()
    {
        InitializeComponent();
        BuildTree();
        foreach (var s in Library.Services)
        {
            var item = new MenuFlyoutItem { Text = $"Add to {Short(s)}" };
            item.Click += (_, _) => { _target = s; AddText.Text = $"Add to {Short(s)}"; Add(); };
            AddMenu.Items.Add(item);
        }
        Show(_node);
    }

    static string Short(string service) => service.Split(" · ")[0];

    void BuildTree()
    {
        TreeViewNode N(LibNode n) => new() { Content = n };
        var all = N(new("All presentations", _ => true, ["Library"]));
        var songs = N(new("Songs", e => e.Kind == ItemKind.Song, ["Library", "Songs"]));
        songs.IsExpanded = true;
        foreach (var f in new[] { "Hymns", "Christmas", "Kids" })
            songs.Children.Add(N(new(f, e => e.Kind == ItemKind.Song && e.Folder == f, ["Library", "Songs", f])));
        var services = N(new("Services", e => e.UsedIn.Length > 0, ["Library", "Services"], Count: Library.Services.Length));
        services.IsExpanded = true;
        foreach (var s in Library.Services)
            services.Children.Add(N(new(s, e => e.UsedIn.Contains(Short(s)), ["Library", "Services", s], s)));
        Folders.RootNodes.Add(all);
        Folders.RootNodes.Add(songs);
        foreach (var f in new[] { "Sermons", "Announcements", "Scripture" })
            Folders.RootNodes.Add(N(new(f, e => e.Folder == f, ["Library", f])));
        Folders.RootNodes.Add(services);
        Folders.SelectedNode = all;
        _node = (LibNode)all.Content;
    }

    void OnFolderInvoked(TreeView sender, TreeViewItemInvokedEventArgs args)
    {
        if (args.InvokedItem is TreeViewNode { Content: LibNode n }) Show(n);
    }

    void OnFilterChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args) => Show(_node);

    void Show(LibNode n)
    {
        _node = n;
        Crumbs.ItemsSource = n.Path;
        OpenServiceButton.Visibility = n.Service is null ? Visibility.Collapsed : Visibility.Visible;
        var q = Filter.Text.Trim();
        var rows = Library.All.Where(n.Match).Where(e => q.Length == 0 || e.Title.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();
        Rows.ItemsSource = rows;
        EmptyState.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (rows.Count > 0) Rows.SelectedIndex = 0;
    }

    void OnRowChanged(object sender, SelectionChangedEventArgs e)
    {
        if (Rows.SelectedItem is not LibraryEntry r) return;
        AddedBar.IsOpen = false;
        PreviewText.Text = r.Title.Replace("Sermon: ", "");
        PreviewCard.Background = r.Kind is ItemKind.Song or ItemKind.Scripture ? ThumbView.TransparentBackdrop()
            : new LinearGradientBrush { StartPoint = new(0, 0), EndPoint = new(1, 1), GradientStops = { new() { Color = Color.FromArgb(255, 0x1d, 0x2b, 0x53) }, new() { Color = Color.FromArgb(255, 0x3b, 0x1f, 0x4f), Offset = 1 } } };
        DetailTitle.Text = r.Title;
        DetailKind.Text = r.Kind == ItemKind.Song ? $"Song · {r.Folder}" : r.KindName;
        DetailContent.Text = r.Kind == ItemKind.Song ? $"{r.SlidesText} · groups {r.Groups} · {r.Arrangements} arrangement{(r.Arrangements == 1 ? "" : "s")}" : r.SlidesText;
        DetailTheme.Text = r.ThemeText;
        DetailUsedIn.Text = r.UsedInText;
    }

    void OnAddToService(SplitButton sender, SplitButtonClickEventArgs args) => Add();

    /// <summary>Adds to the running service through the same intent the Show page "+" uses.</summary>
    void Add()
    {
        if (Rows.SelectedItem is not LibraryEntry r) return;
        if (_target == Library.Services[0]) LiveState.Current.AddToService(r);
        AddedBar.Title = $"Added to {Short(_target)}";
        AddedBar.Message = _target == Library.Services[0] ? "It is the last item of the service." : "";
        AddedBar.IsOpen = true;
    }

    async void OnNewScripture(object sender, RoutedEventArgs e)
    {
        if (await Controls.ScriptureDialog.AddAsync(XamlRoot, Short(Library.Services[0])) is { } item)
        {
            AddedBar.Title = $"Added {item.Title} to {Short(Library.Services[0])}";
            AddedBar.Message = "It is the last item of the service.";
            AddedBar.IsOpen = true;
        }
    }

    /// <summary>Edits the entry where it is: the service copy if the service has one, otherwise the library item on its own.</summary>
    void OnEdit(object sender, RoutedEventArgs e)
    {
        if (Rows.SelectedItem is not LibraryEntry r) { Go(1); return; }
        var inService = Edit.EditSession.TextItems.FirstOrDefault(i => i.Title == r.Title);
        EditPage.Open(inService ?? Library.Open(r));
    }
    void OnOpenInShow(object sender, RoutedEventArgs e) => Go(0);

    static void Go(int page)
    {
        if (App.Window?.Content is FrameworkElement root && root.FindName("Nav") is NavigationView nav) nav.SelectedItem = nav.MenuItems[page];
    }
}
