using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace ChurchPresenter.Views;

/// <summary>
/// A square quick-access tile on the Settings home page, modeled on the device tiles of Windows Settings › Bluetooth &amp; devices:
/// a large centered icon, a name, and a one-line status. A click opens <see cref="Destination"/> from the hub.
/// </summary>
public sealed partial class SettingsQuickTile : Button
{
    public static readonly DependencyProperty GlyphProperty = DependencyProperty.Register(
        nameof(Glyph), typeof(string), typeof(SettingsQuickTile), new PropertyMetadata(string.Empty, OnPartsChanged));

    public static readonly DependencyProperty TitleProperty = DependencyProperty.Register(
        nameof(Title), typeof(string), typeof(SettingsQuickTile), new PropertyMetadata(string.Empty, OnPartsChanged));

    public static readonly DependencyProperty StatusProperty = DependencyProperty.Register(
        nameof(Status), typeof(string), typeof(SettingsQuickTile), new PropertyMetadata(string.Empty, OnPartsChanged));

    private const double TileSize = 152;

    private readonly FontIcon _icon = new() { FontSize = 32, HorizontalAlignment = HorizontalAlignment.Center };
    private readonly TextBlock _title = new()
    {
        HorizontalAlignment = HorizontalAlignment.Center,
        TextAlignment = TextAlignment.Center,
        TextTrimming = TextTrimming.CharacterEllipsis,
        Margin = new Thickness(0, 14, 0, 0),
    };
    private readonly TextBlock _status = new()
    {
        HorizontalAlignment = HorizontalAlignment.Center,
        TextAlignment = TextAlignment.Center,
        TextTrimming = TextTrimming.CharacterEllipsis,
    };

    public SettingsQuickTile()
    {
        // The standard button template keeps native hover and press states; the card colors match the Windows tiles.
        if (Application.Current.Resources.TryGetValue("DefaultButtonStyle", out object style))
            Style = (Style)style;

        _title.Style = (Style)Application.Current.Resources["BodyStrongTextBlockStyle"];
        _status.Style = (Style)Application.Current.Resources["CaptionTextBlockStyle"];
        _status.Foreground = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"];

        var content = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        content.Children.Add(_icon);
        content.Children.Add(_title);
        content.Children.Add(_status);

        Content = content;
        Width = TileSize;
        Height = TileSize;
        Padding = new Thickness(12);
        HorizontalContentAlignment = HorizontalAlignment.Stretch;
        VerticalContentAlignment = VerticalAlignment.Center;
        Background = (Brush)Application.Current.Resources["CardBackgroundFillColorDefaultBrush"];
        BorderBrush = (Brush)Application.Current.Resources["CardStrokeColorDefaultBrush"];
        CornerRadius = (CornerRadius)Application.Current.Resources["OverlayCornerRadius"];
        Click += OnClick;
    }

    public string Glyph
    {
        get => (string)GetValue(GlyphProperty);
        set => SetValue(GlyphProperty, value);
    }

    public string Title
    {
        get => (string)GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    /// <summary>Current state under the name ("Display 1", "Not signed in").</summary>
    public string Status
    {
        get => (string)GetValue(StatusProperty);
        set => SetValue(StatusProperty, value);
    }

    /// <summary>The settings page the tile opens; third-level pages open through their parent so the breadcrumb works.</summary>
    public Type? Destination { get; set; }

    private static void OnPartsChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var tile = (SettingsQuickTile)d;
        tile._icon.Glyph = tile.Glyph;
        tile._title.Text = tile.Title;
        tile._status.Text = tile.Status;
        AutomationProperties.SetName(tile, string.IsNullOrEmpty(tile.Status) ? tile.Title : $"{tile.Title}, {tile.Status}");
    }

    private void OnClick(object sender, RoutedEventArgs e)
    {
        if (Destination is null)
            return;

        // Tiles sit on the hub page inside the settings frame; the page's Frame owns the back stack.
        DependencyObject? node = this;
        while (node is not null and not Page)
            node = VisualTreeHelper.GetParent(node);

        if (node is Page page)
            SettingsNavigation.NavigateFromHub(page.Frame, Destination);
    }
}
