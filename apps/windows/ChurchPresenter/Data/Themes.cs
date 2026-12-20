using System.Collections.ObjectModel;
using Windows.UI;

namespace ChurchPresenter.Data;

/// <summary>
/// One layout inside a theme, such as "Lyrics lower third". Its first text object is the style that slides take when the
/// theme is applied; other objects are the theme's own shapes. A theme slide has no words of its own: Sample is preview text.
/// </summary>
public sealed class ThemeSlide : Observable
{
    string _name = "", _sample = "", _media = "";
    Color _background = Color.FromArgb(0, 0, 0, 0);
    public string Name { get => _name; set => Set(ref _name, value); }
    /// <summary>Words that fill the text box in the editor when no real slide is previewed.</summary>
    public string Sample { get => _sample; set => Set(ref _sample, value); }
    /// <summary>The background color; transparent lets the layers behind show through.</summary>
    public Color Background { get => _background; set => Set(ref _background, value); }
    /// <summary>A media action that fires with every slide that uses this theme slide; empty for none.</summary>
    public string MediaAction { get => _media; set => Set(ref _media, value); }
    public ObservableCollection<CanvasObject> Objects { get; } = [];
    /// <summary>The text object whose style slides take. Requires: Objects has a text object.</summary>
    public CanvasObject TextBox => Objects.First(o => o.Kind == CanvasKind.Text);
}

public sealed class Theme : Observable
{
    string _name = "";
    public string Name { get => _name; set => Set(ref _name, value); }
    public ObservableCollection<ThemeSlide> Slides { get; } = [];
}

/// <summary>The themes, in memory, with dummy data.</summary>
public static class ThemeCatalog
{
    /// <summary>Two themes: "Worship" (the default for songs) and "Clean".</summary>
    public static ObservableCollection<Theme> All { get; } = Seed();

    /// <summary>The theme slide an item uses: its <see cref="ServiceItem.Theme"/> path "Theme/Slide", or null.</summary>
    public static ThemeSlide? Find(string path) => throw new NotImplementedException();
    public static string PathOf(Theme theme, ThemeSlide slide) => $"{theme.Name}/{slide.Name}";

    /// <summary>Service items whose Theme is this theme slide.</summary>
    public static IReadOnlyList<ServiceItem> UsedBy(Theme theme, ThemeSlide slide) => throw new NotImplementedException();

    /// <summary>
    /// Applies a theme slide to slides: each slide's words object takes the theme text box's style and geometry, and the item's
    /// Theme is set when every slide of it is given. The words stay.
    /// </summary>
    public static void Apply(Theme theme, ThemeSlide slide, IEnumerable<Slide> slides) => throw new NotImplementedException();

    static ObservableCollection<Theme> Seed() => [];
}
