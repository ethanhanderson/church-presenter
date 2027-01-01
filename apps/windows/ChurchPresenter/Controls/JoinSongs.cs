using ChurchPresenter.Data;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Controls;

/// <summary>
/// Asks which songs are other versions of a song, in a flyout beside it. It proposes the songs with the same title or nearly the same words, and a search
/// finds any other one. Each line says how much of the words is the same, because the title alone does not prove it.
/// </summary>
static class JoinSongs
{
    public static void Ask(FrameworkElement at, LibraryEntry song, Action<IReadOnlyList<LibraryEntry>> done)
    {
        var mine = SongVersions.Runs(song);
        var others = Library.All.Where(e => e.Kind == ItemKind.Song && !SongVersions.Of(song).Contains(e)).Select(e => (Entry: e, Part: SongVersions.Agreement(mine, SongVersions.Runs(e)))).ToList();
        var parts = others.ToDictionary(o => o.Entry, o => o.Part);
        var likely = others.Where(o => o.Part >= 0.4 || o.Entry.Searched.Title == song.Searched.Title).OrderByDescending(o => o.Part).Take(8).Select(o => o.Entry).ToList();

        var search = new AutoSuggestBox { PlaceholderText = "Find another song", QueryIcon = new SymbolIcon(Symbol.Find) };
        var list = new ListView { SelectionMode = ListViewSelectionMode.Multiple, MaxHeight = 264, Margin = new(-12, 0, -12, 0) };
        var none = new TextBlock { Text = "No other song has these words.", TextWrapping = TextWrapping.Wrap, Style = (Style)Application.Current.Resources["SecondaryBodyTextStyle"] };
        AutomationProperties.SetAutomationId(search, "JoinSearch");
        AutomationProperties.SetAutomationId(list, "JoinSongs");
        AutomationProperties.SetName(list, "Songs to join");
        var chosen = new List<LibraryEntry>();
        var panel = new StackPanel
        {
            Spacing = 8,
            Children =
            {
                new TextBlock { Text = $"The songs that you choose become versions of “{song.Title}” and get this title. Their slides do not change.", TextWrapping = TextWrapping.Wrap },
                search, list, none,
            },
        };
        bool filling = false;
        Controls.Ask.Open? flyout = null;
        void Fill()
        {
            var q = search.Text.Trim();
            // What is chosen stays in the list, so a search for the next one does not hide it.
            var found = q.Length == 0 ? likely : LibrarySearch.Find(q).Select(h => h.Entry).Where(parts.ContainsKey).Take(20).ToList();
            filling = true;
            list.Items.Clear();
            foreach (var e in chosen.Concat(found).Distinct())
            {
                var row = new ListViewItem { Tag = e, Content = Line(e, parts[e]), Padding = new(12, 4, 12, 4) };
                AutomationProperties.SetName(row, $"{SongVersions.NameOf(e)}, {Same(parts[e])}");
                list.Items.Add(row);
                if (chosen.Contains(e)) list.SelectedItems.Add(row);
            }
            filling = false;
            (list.Visibility, none.Visibility) = (Ui.Vis(list.Items.Count > 0), Ui.Vis(list.Items.Count == 0));
        }
        search.TextChanged += (_, _) => Fill();
        list.SelectionChanged += (_, _) =>
        {
            if (filling) return;
            chosen = list.SelectedItems.Cast<ListViewItem>().Select(i => (LibraryEntry)i.Tag).ToList();
            flyout?.Enable(chosen.Count > 0);
        };
        Fill();
        Controls.Ask.Show(at, panel, "Join", () => chosen.Count > 0, () => done(chosen), open => { flyout = open; open.Enable(false); });
    }

    static string Same(double part) => $"{part:P0} of the words are the same";

    static StackPanel Line(LibraryEntry e, double part) => new()
    {
        Children =
        {
            new TextBlock { Text = e.Title, TextTrimming = TextTrimming.CharacterEllipsis },
            new TextBlock { Text = string.Join(" · ", new[] { SongVersions.Of(e).Count > 1 ? $"{SongVersions.Of(e).Count} versions" : e.Folder, $"{part:P0} the same words" }.Where(t => t.Length > 0)), Style = (Style)Application.Current.Resources["SecondaryCaptionTextStyle"] },
        },
    };
}
