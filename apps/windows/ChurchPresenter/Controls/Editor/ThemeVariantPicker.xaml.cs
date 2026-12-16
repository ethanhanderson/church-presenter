using System.Collections.ObjectModel;

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;

namespace ChurchPresenter.Controls.Editor;

/// <summary>
/// Slide theme picker for a flyout, taller than wide. The header has the location (a breadcrumb) with Search and New theme
/// buttons; the grid lists the picker's recent choices, then the theme library: collections (from <c>ThemeTemplate.Folder</c>,
/// each showing up to four of its themes), themes (pointing across one shows each of its slides in turn), and theme slides.
/// Requires: created on the UI thread. Ensures: <see cref="Picked"/> fires once per picked tile with its id
/// (a slide id, a stored key, or empty for the presentation's own theme); opening a collection or theme never picks;
/// <see cref="AddRequested"/> fires when the operator asks for a new theme.
/// </summary>
public sealed partial class ThemeVariantPicker : UserControl
{
    private const string RootTitle = "Themes";
    private const int MinisPerCollection = 4;

    private readonly IReadOnlyList<ThemeTemplate> _themes;
    private readonly IReadOnlyDictionary<string, string> _labels;
    private readonly string _currentId;
    private readonly List<Crumb> _path = [new(RootTitle, null, null)];
    private readonly ThemeSlidePreviewRenderer _renderer = new();
    private readonly CancellationTokenSource _renderCts = new();
    private readonly bool _hasRecent;

    /// <param name="themes">Theme library.</param>
    /// <param name="recentIds">Recent choices of this picker, newest first.</param>
    /// <param name="currentId">Current choice; its tile is the selected item.</param>
    /// <param name="labels">Names of stored keys, such as roles, by id.</param>
    public ThemeVariantPicker(
        IReadOnlyList<ThemeTemplate> themes,
        IReadOnlyList<string> recentIds,
        string currentId,
        IReadOnlyDictionary<string, string> labels)
    {
        _themes = themes ?? [];
        _labels = labels;
        _currentId = currentId ?? string.Empty;
        InitializeComponent();

        List<ThemePickerTile> recent = recentIds.Select(ResolveTile).OfType<ThemePickerTile>().ToList();
        RecentGrid.ItemsSource = recent;
        RecentGrid.SelectedItem = recent.FirstOrDefault(tile => tile.IsCurrent);
        _hasRecent = recent.Count > 0;
        ShowLevel();
        _ = RenderAsync(recent);
        Unloaded += (_, _) => _renderCts.Cancel();
    }

    /// <summary>Raised with the picked id.</summary>
    public event EventHandler<string>? Picked;

    /// <summary>Raised when the operator asks for a new theme; the host opens the Theme Editor.</summary>
    public event EventHandler? AddRequested;

    private sealed record Crumb(string Title, string? Folder, ThemeTemplate? Theme)
    {
        public override string ToString() => Title;
    }

    // ── Navigation ───────────────────────────────────────────────────────────

    private void Tile_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is not ThemePickerTile tile)
            return;

        if (!tile.Opens)
        {
            Picked?.Invoke(this, tile.ChoiceId);
            return;
        }

        SearchToggle.IsChecked = false;
        _path.Add(tile.Kind == ThemePickerTileKind.Folder ? new Crumb(tile.Title, tile.Folder, null) : new Crumb(tile.Title, null, tile.Theme));
        ShowLevel();
    }

    private void Crumbs_ItemClicked(BreadcrumbBar sender, BreadcrumbBarItemClickedEventArgs args)
    {
        if (args.Index < _path.Count - 1)
            _path.RemoveRange(args.Index + 1, _path.Count - args.Index - 1);

        SearchToggle.IsChecked = false;
        ShowLevel();
    }

    private void Add_Click(object sender, RoutedEventArgs e) => AddRequested?.Invoke(this, EventArgs.Empty);

    // Recent picks show only at the top level, where they are a shortcut; inside a collection or theme the grid is that level alone.
    private void ShowLevel()
    {
        Crumbs.ItemsSource = new ObservableCollection<Crumb>(_path);
        Crumb here = _path[^1];
        List<ThemePickerTile> tiles = here.Theme is { } theme ? SlideTiles(theme)
            : here.Folder is { } folder ? ThemeTiles(_themes.Where(item => SameFolder(item, folder)))
            : RootTiles();
        RecentSection.Visibility = _hasRecent && _path.Count == 1 ? Visibility.Visible : Visibility.Collapsed;
        ShowTiles(tiles);
    }

    private void ShowTiles(List<ThemePickerTile> tiles)
    {
        BrowseGrid.ItemsSource = tiles;
        BrowseGrid.SelectedItem = tiles.FirstOrDefault(tile => tile.IsCurrent);
        _ = RenderAsync(tiles);
    }

    // ── Search ───────────────────────────────────────────────────────────────

    private void SearchToggle_Checked(object sender, RoutedEventArgs e)
    {
        SearchBox.Visibility = Visibility.Visible;
        SearchBox.Focus(FocusState.Programmatic);
    }

    private void SearchToggle_Unchecked(object sender, RoutedEventArgs e)
    {
        SearchBox.Text = string.Empty;
        SearchBox.Visibility = Visibility.Collapsed;
        ShowLevel();
    }

    // A search lists the themes whose name or collection matches, then the slides whose name or role matches, across the library.
    private void SearchBox_TextChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
    {
        string query = sender.Text.Trim();
        if (query.Length == 0)
        {
            ShowLevel();
            return;
        }

        RecentSection.Visibility = Visibility.Collapsed;
        List<ThemePickerTile> tiles = ThemeTiles(_themes.Where(theme => Matches(NameOf(theme), query) || Matches(FolderOf(theme), query)));
        tiles.AddRange(_themes.SelectMany(theme => theme.Slides
            .Where(slide => !string.IsNullOrWhiteSpace(slide.Id) && (Matches(slide.Name, query) || slide.Roles.Any(role => Matches(role, query))))
            .Select(slide => SlideTile(theme, slide, SlideName(theme, slide)))));
        ShowTiles(tiles);
    }

    private static bool Matches(string? text, string query) =>
        text?.Contains(query, StringComparison.CurrentCultureIgnoreCase) == true;

    // ── Hover: a theme tile shows the slide under the pointer ─────────────────

    private void Preview_PointerMoved(object sender, PointerRoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: ThemePickerTile { Kind: ThemePickerTileKind.Theme, SlideCount: > 1 } tile } preview)
            return;

        double fraction = Math.Clamp(e.GetCurrentPoint(preview).Position.X / Math.Max(1, preview.ActualWidth), 0, 0.999);
        int index = (int)(fraction * tile.SlideCount);
        if (index != tile.ScrubIndex)
        {
            tile.ScrubIndex = index;
            _ = ShowSlideAsync(tile, index);
        }

        if (tile.IsScrubbing)
            return;

        if (tile.Pips.Count == 0)
        {
            for (int pip = 0; pip < tile.SlideCount; pip++)
                tile.Pips.Add(new ThemePickerPip { IsActive = pip == tile.ScrubIndex });
        }

        tile.IsScrubbing = true;
        _ = RenderSlidesAsync(tile);
    }

    private void Preview_PointerExited(object sender, PointerRoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: ThemePickerTile { Kind: ThemePickerTileKind.Theme } tile })
            return;

        tile.IsScrubbing = false;
        if (tile.ScrubIndex == 0)
            return;

        tile.ScrubIndex = 0;
        _ = ShowSlideAsync(tile, 0);
    }

    // ── Tiles ────────────────────────────────────────────────────────────────

    // The top level shows "Presentation default", then one tile per collection, then the themes outside any collection.
    private List<ThemePickerTile> RootTiles()
    {
        var tiles = new List<ThemePickerTile> { DefaultTile() };
        foreach (IGrouping<string, ThemeTemplate> group in _themes
                     .Where(theme => FolderOf(theme).Length > 0)
                     .GroupBy(FolderOf, StringComparer.OrdinalIgnoreCase)
                     .OrderBy(group => group.Key, StringComparer.OrdinalIgnoreCase))
        {
            tiles.Add(CollectionTile(group.Key, group.ToList()));
        }

        tiles.AddRange(ThemeTiles(_themes.Where(theme => FolderOf(theme).Length == 0)));
        return tiles;
    }

    private static ThemePickerTile CollectionTile(string folder, List<ThemeTemplate> themes)
    {
        var tile = new ThemePickerTile { Kind = ThemePickerTileKind.Folder, Title = folder, Folder = folder, Detail = Count(themes.Count, "theme") };
        foreach (ThemeTemplate theme in themes.OrderBy(theme => theme.Name, StringComparer.OrdinalIgnoreCase).Take(MinisPerCollection))
            tile.Minis.Add(new ThemePickerMini { Theme = theme });

        return tile;
    }

    private static List<ThemePickerTile> ThemeTiles(IEnumerable<ThemeTemplate> themes) =>
        themes
            .OrderBy(theme => theme.Name, StringComparer.OrdinalIgnoreCase)
            .Select(theme => new ThemePickerTile { Kind = ThemePickerTileKind.Theme, Title = NameOf(theme), Theme = theme, Detail = Count(theme.Slides.Count, "slide") })
            .ToList();

    private List<ThemePickerTile> SlideTiles(ThemeTemplate theme) =>
        theme.Slides
            .Where(slide => !string.IsNullOrWhiteSpace(slide.Id))
            .Select(slide => SlideTile(theme, slide, SlideName(theme, slide), detail: string.Empty))
            .ToList();

    // A recent role key keeps its key as the choice; the slide only gives the preview. Inside a theme the breadcrumb names the theme, so the detail is empty there.
    private ThemePickerTile SlideTile(ThemeTemplate theme, ThemeTemplateSlide slide, string title, string? choiceId = null, string? detail = null) =>
        new()
        {
            Kind = ThemePickerTileKind.Slide,
            Title = title,
            Detail = detail ?? NameOf(theme),
            ChoiceId = choiceId ?? slide.Id,
            Theme = theme,
            Slide = slide,
            IsCurrent = string.Equals(choiceId ?? slide.Id, _currentId, StringComparison.OrdinalIgnoreCase),
        };

    private ThemePickerTile DefaultTile() =>
        new() { Kind = ThemePickerTileKind.Default, Title = "Presentation default", Detail = "No theme", IsCurrent = _currentId.Length == 0 };

    // A recent id is a slide id, or a role key that a slide answers to; a key no theme knows any more is dropped.
    private ThemePickerTile? ResolveTile(string id)
    {
        if (id.Length == 0)
            return DefaultTile();

        foreach (ThemeTemplate theme in _themes)
        {
            ThemeTemplateSlide? slide = theme.Slides.FirstOrDefault(item => string.Equals(item.Id, id, StringComparison.OrdinalIgnoreCase))
                ?? theme.Slides.FirstOrDefault(item => AnswersTo(item, id));
            if (slide is null)
                continue;

            // A slide id shows the slide name (the theme name is the detail line); a role key shows its label, such as "Pre-chorus".
            bool exact = string.Equals(slide.Id, id, StringComparison.OrdinalIgnoreCase);
            string title = !exact && _labels.TryGetValue(id, out string? label) ? label : SlideName(theme, slide);
            return SlideTile(theme, slide, title, id);
        }

        return null;
    }

    private static bool AnswersTo(ThemeTemplateSlide slide, string key) =>
        slide.Roles.Concat(slide.RoleAliases).Any(role => string.Equals(role, key, StringComparison.OrdinalIgnoreCase));

    private static bool SameFolder(ThemeTemplate theme, string folder) => string.Equals(FolderOf(theme), folder, StringComparison.OrdinalIgnoreCase);

    private static string FolderOf(ThemeTemplate theme) => theme.Folder?.Trim() ?? string.Empty;

    private static string NameOf(ThemeTemplate theme) => string.IsNullOrWhiteSpace(theme.Name) ? "Untitled theme" : theme.Name;

    private static string SlideName(ThemeTemplate theme, ThemeTemplateSlide slide) => string.IsNullOrWhiteSpace(slide.Name) ? NameOf(theme) : slide.Name!;

    private static string Count(int count, string noun) => count == 1 ? $"1 {noun}" : $"{count} {noun}s";

    // ── Rendering ────────────────────────────────────────────────────────────

    // Renders the first preview of each shown tile, one by one, in the order the tiles appear.
    private async Task RenderAsync(IReadOnlyList<ThemePickerTile> tiles)
    {
        CancellationToken token = _renderCts.Token;
        foreach (ThemePickerTile tile in tiles)
        {
            if (token.IsCancellationRequested)
                return;

            if (tile.Kind == ThemePickerTileKind.Folder)
                await RenderMinisAsync(tile, token);
            else if (tile.Theme is { } theme && tile.PreviewSlide is { } slide)
                tile.Thumbnail = await _renderer.RenderAsync(theme, slide, token) ?? tile.Thumbnail;
        }
    }

    private async Task RenderMinisAsync(ThemePickerTile tile, CancellationToken token)
    {
        foreach (ThemePickerMini mini in tile.Minis)
        {
            if (mini.Theme.Slides.FirstOrDefault() is { } slide)
                mini.Thumbnail = await _renderer.RenderAsync(mini.Theme, slide, token);
        }
    }

    // On the first hover, renders the pixels of every slide of the theme, so moving across the tile shows each one quickly.
    private async Task RenderSlidesAsync(ThemePickerTile tile)
    {
        if (tile.Theme is not { } theme)
            return;

        foreach (ThemeTemplateSlide slide in theme.Slides)
        {
            if (_renderCts.IsCancellationRequested)
                return;

            await _renderer.WarmAsync(theme, slide, _renderCts.Token);
        }
    }

    // Each shown slide gets a new display source; a result that arrives after the pointer moved on is dropped.
    private async Task ShowSlideAsync(ThemePickerTile tile, int index)
    {
        if (tile.Theme is not { } theme || index >= theme.Slides.Count)
            return;

        Microsoft.UI.Xaml.Media.ImageSource? image = await _renderer.RenderAsync(theme, theme.Slides[index], _renderCts.Token);
        if (image is not null && tile.ScrubIndex == index)
            tile.Thumbnail = image;
    }
}
