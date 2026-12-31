using ChurchPresenter.Data;
using ChurchPresenter.Pages.Macros;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace ChurchPresenter.Controls;

/// <summary>
/// Edits one macro's name, color and icon in place. Requires: <see cref="Edit"/> before the control shows.
/// Ensures: each pick changes the macro at once, so its card and list row follow; an empty name is not stored.
/// </summary>
public sealed partial class MacroSetup : UserControl
{
    Macro? _macro;
    bool _sync;

    public MacroSetup()
    {
        InitializeComponent();
        ColorGrid.ItemsSource = MacroSwatch.All;
        IconGrid.ItemsSource = GlyphOption.All;
    }

    public Macro? Macro => _macro;

    /// <summary>Shows this macro's values. A color or icon from outside the lists shows with nothing selected.</summary>
    public void Edit(Macro m)
    {
        if (_macro != m) MacroCommands.EndName(_macro is null ? null : NameBox.Text);
        _macro = m;
        _sync = true;
        NameBox.Text = m.Name;
        ColorGrid.SelectedItem = MacroSwatch.All.FirstOrDefault(s => s.Color == m.Color);
        IconGrid.SelectedItem = GlyphOption.All.FirstOrDefault(g => g.Glyph == m.Glyph);
        _sync = false;
        Paint();
    }

    /// <summary>Puts the caret in the name with the text selected, since the name is the first thing to change.</summary>
    public void FocusName()
    {
        NameBox.Focus(FocusState.Programmatic);
        NameBox.SelectAll();
    }

    void Paint()
    {
        if (_macro is not { } m) return;
        Tile.Background = new SolidColorBrush(m.Color);
        TileGlyph.Glyph = m.Glyph;
    }

    void OnNameChanged(object sender, TextChangedEventArgs e)
    {
        if (_sync || _macro is not { } m) return;
        var name = NameBox.Text.Trim();
        if (name.Length > 0) m.Name = name;
    }

    void OnNameEntered(object sender, RoutedEventArgs e) { if (_macro is { } m) MacroCommands.BeginName(m); }

    void OnNameLeft(object sender, RoutedEventArgs e)
    {
        if (_macro is not { } m) return;
        MacroCommands.EndName(NameBox.Text);
        NameBox.Text = m.Name;
    }

    void OnColorChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_sync || _macro is not { } m || ColorGrid.SelectedItem is not MacroSwatch s) return;
        MacroCommands.Dress(m, s.Color, m.Glyph);
        Paint();
    }

    void OnIconChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_sync || _macro is not { } m || IconGrid.SelectedItem is not GlyphOption g) return;
        MacroCommands.Dress(m, m.Color, g.Glyph);
        Paint();
    }
}
