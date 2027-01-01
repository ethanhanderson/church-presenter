using ChurchPresenter.Data;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Controls;

/// <summary>Asks for the author, the publisher and the CCLI number of a song, in a flyout beside it. One undo step.</summary>
public static class SongDetails
{
    public static void Ask(Microsoft.UI.Xaml.FrameworkElement at, ServiceItem song, Action? changed = null)
    {
        var was = song.Info;
        var old = was ?? new SongInfo();
        var panel = new StackPanel { Spacing = 8 };
        TextBox Box(string header, string text, string id)
        {
            var box = new TextBox { Header = header, Text = text };
            AutomationProperties.SetAutomationId(box, id);
            panel.Children.Add(box);
            return box;
        }
        var (author, artist) = (Box("Author", old.Author, "SongAuthor"), Box("Artist", old.Artist, "SongArtist"));
        var (publisher, year) = (Box("Publisher", old.Publisher, "SongPublisher"), Box("Copyright year", old.Year, "SongYear"));
        var (album, number) = (Box("Album", old.Album, "SongAlbum"), Box("CCLI song number", old.Number, "SongNumber"));
        Controls.Ask.Show(at, panel, "Save", () => true, () =>
        {
            var now = old with { Author = author.Text.Trim(), Artist = artist.Text.Trim(), Publisher = publisher.Text.Trim(), Year = year.Text.Trim(), Album = album.Text.Trim(), Number = number.Text.Trim() };
            if (now == old) return;
            void Set(SongInfo? info) { foreach (var i in LiveState.Current.Items.Concat(Library.Loaded).Where(i => i.Id == song.Id).Distinct().ToList()) i.Info = info; AppLibrary.SaveNow(); changed?.Invoke(); }
            UndoStack.Edit.Do($"Details of {song.Title}", () => Set(now == new SongInfo() ? null : now), () => Set(was));
        }, open => open.Flyout.Opened += (_, _) => author.Focus(Microsoft.UI.Xaml.FocusState.Programmatic));
    }
}
