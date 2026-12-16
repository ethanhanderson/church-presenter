using ChurchPresenter.Controls.Editor;
using ChurchPresenter.Services.Automation;

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;

namespace ChurchPresenter.Features.Show.ShowControls.Macros;

/// <summary>
/// The icon and color picker tiles of the Macros panel's Change Icon and Change Color flyouts and the editor's Macro tab, so both pickers
/// draw an icon, a Nucleo icon, and the Automatic button the same way (C825). A tile's Tag holds the key a pick stores.
/// </summary>
internal static class MacroIconTiles
{
    /// <summary>The icon of a key at a size: a Nucleo outline icon for a <c>nucleo:</c> key, else the glyph or digit text.</summary>
    public static FrameworkElement Icon(string iconKey, double size, Brush? foreground = null)
    {
        if (MacrosPanelView.NucleoKindOrNull(MacroPanelChoices.NucleoStem(iconKey)) is { } kind)
        {
            var nucleo = new NucleoOutlineIcon { Kind = kind, IconSize = size, StrokeWidth = 1.5, HorizontalAlignment = HorizontalAlignment.Center };
            if (foreground is not null)
            {
                nucleo.PreserveStyleForeground = true;
                nucleo.Foreground = foreground;
            }

            return nucleo;
        }

        string glyph = MacroPanelChoices.GlyphOf(iconKey);
        var text = new TextBlock { Text = glyph, FontFamily = MacrosPanelView.IconFont(glyph), FontSize = size, HorizontalAlignment = HorizontalAlignment.Center };
        if (foreground is not null)
            text.Foreground = foreground;

        return text;
    }

    /// <summary>One tile per icon choice of <paramref name="sets"/>, in grid order.</summary>
    public static IEnumerable<FrameworkElement> IconTiles(IEnumerable<MacroIconChoice> icons, double tileSize, double iconSize, params MacroIconSet[] sets) =>
        icons.Where(icon => sets.Contains(icon.Set)).Select(icon => Tile(icon.Key, icon.Name, Icon(icon.Key, iconSize), tileSize));

    /// <summary>One tile per swatch.</summary>
    public static IEnumerable<FrameworkElement> ColorTiles(IEnumerable<string> swatches, double tileSize, double swatchSize) =>
        swatches.Select(swatch => Tile(swatch, swatch, Swatch(swatch, swatchSize), tileSize));

    /// <summary>
    /// The full-width Automatic button of a picker. It sits on its own row above the grids, so the automatic choice reads as a mode and not as
    /// one more tile. Fill it with <see cref="ShowAutoIcon"/> or <see cref="ShowAutoColor"/>; the caller handles Click.
    /// </summary>
    public static ToggleButton AutoButton(string automationId)
    {
        var button = new ToggleButton { HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch, Padding = new Thickness(8, 6, 8, 6) };
        AutomationProperties.SetAutomationId(button, automationId);
        return button;
    }

    /// <summary>
    /// Lets the mouse wheel scroll the picker that holds <paramref name="grid"/>. A GridView template has its own scroll area, which takes the
    /// wheel even when it has nothing to scroll, so the picker's one scroll area did not move under the wheel. The grid gets a template with
    /// only the items, so the wheel reaches the picker's scroll area.
    /// </summary>
    public static void ScrollWithParent(GridView grid) => grid.Template = ItemsOnlyTemplate.Value;

    private static readonly Lazy<ControlTemplate> ItemsOnlyTemplate = new(() => (ControlTemplate)Microsoft.UI.Xaml.Markup.XamlReader.Load(
        "<ControlTemplate xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" TargetType=\"GridView\">" +
        "<ItemsPresenter Padding=\"{TemplateBinding Padding}\" /></ControlTemplate>"));

    /// <summary>The thin line between the Automatic button and the grids, and between the two icon grids (the grids have no titles).</summary>
    public static FrameworkElement Divider() => new Microsoft.UI.Xaml.Shapes.Rectangle
    {
        Height = 1,
        HorizontalAlignment = HorizontalAlignment.Stretch,
        Fill = (Brush)Application.Current.Resources["DividerStrokeColorDefaultBrush"],
    };

    /// <summary>Shows the icon the generator picks now; checked while the macro uses the automatic icon.</summary>
    public static void ShowAutoIcon(ToggleButton button, string autoIcon, double iconSize, bool isChecked) =>
        Fill(button, Icon(autoIcon, iconSize), "Automatic icon", $"Matches the actions: {NameOf(autoIcon)}", isChecked);

    /// <summary>Shows the generated color; checked while the macro uses that color.</summary>
    public static void ShowAutoColor(ToggleButton button, string autoColor, double swatchSize, bool isChecked) =>
        Fill(button, Swatch(autoColor, swatchSize), "Automatic color", $"Picked for contrast: {autoColor}", isChecked);

    // The detail line uses opacity, not a secondary brush, so it stays readable on the accent fill of the checked state.
    private static void Fill(ToggleButton button, FrameworkElement preview, string title, string detail, bool isChecked)
    {
        preview.VerticalAlignment = VerticalAlignment.Center;
        preview.HorizontalAlignment = HorizontalAlignment.Center;
        var previewBox = new Grid { Width = 28, Height = 28, Children = { preview } };
        var text = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                new TextBlock { Text = title, Style = (Style)Application.Current.Resources["BodyStrongTextBlockStyle"] },
                new TextBlock { Text = detail, Style = (Style)Application.Current.Resources["CaptionTextBlockStyle"], Opacity = 0.8, TextWrapping = TextWrapping.NoWrap, TextTrimming = TextTrimming.CharacterEllipsis },
            },
        };
        var check = new FontIcon { Glyph = "", FontSize = 14, VerticalAlignment = VerticalAlignment.Center, Visibility = isChecked ? Visibility.Visible : Visibility.Collapsed };
        Grid.SetColumn(text, 1);
        Grid.SetColumn(check, 2);
        button.Content = new Grid
        {
            ColumnSpacing = 10,
            ColumnDefinitions = { new ColumnDefinition { Width = GridLength.Auto }, new ColumnDefinition(), new ColumnDefinition { Width = GridLength.Auto } },
            Children = { previewBox, text, check },
        };
        button.IsChecked = isChecked;
        AutomationProperties.SetName(button, $"{title}: {detail}");
    }

    // The thin stroke keeps the white and light swatches visible on the light flyout and panel.
    private static Border Swatch(string color, double size) => new()
    {
        Width = size,
        Height = size,
        CornerRadius = new CornerRadius(4),
        Background = MacroEditorView.Swatch(color),
        BorderBrush = (Brush)Application.Current.Resources["ControlStrokeColorDefaultBrush"],
        BorderThickness = new Thickness(1),
    };

    private static Grid Tile(string key, string name, FrameworkElement content, double size)
    {
        content.VerticalAlignment = VerticalAlignment.Center;
        var tile = new Grid { Width = size, Height = size, Tag = key, Children = { content } };
        AutomationProperties.SetName(tile, name);
        ToolTipService.SetToolTip(tile, name);
        return tile;
    }

    private static string NameOf(string iconKey) =>
        MacroPanelChoices.Icons.FirstOrDefault(icon => string.Equals(icon.Key, iconKey, StringComparison.OrdinalIgnoreCase))?.Name ?? iconKey;
}
