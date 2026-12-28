using ChurchPresenter.Data;
using ChurchPresenter.Pages;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace ChurchPresenter.Controls;

/// <summary>A color of the header palette, or none.</summary>
public sealed record HeaderColor(string Name, Color? Color)
{
    /// <summary>As the header row shows it.</summary>
    public Brush? Brush => Color is { } c ? new SolidColorBrush(SlideItem.Readable(c)) : null;
    public Visibility NoneVisibility => Ui.Vis(Color is null);
    public override string ToString() => Name;
}

/// <summary>Asks for the name and the color of a header of the service.</summary>
public sealed partial class HeaderDialog : ContentDialog
{
    HeaderDialog(XamlRoot root, string title, string action, string name, Color? color)
    {
        InitializeComponent();
        XamlRoot = root;
        RequestedTheme = (root.Content as FrameworkElement)?.ActualTheme ?? ElementTheme.Default;
        List<HeaderColor> choices = [new("No color", null), .. GroupPalette.All.Select(p => new HeaderColor(p.Name, p.Color))];
        // A color that cpres gave can be outside the palette, and a rename must not lose it.
        if (color is { } own && choices.TrueForAll(c => c.Color != own)) choices.Add(new("Its own color", own));
        Colors.ItemsSource = choices;
        Colors.SelectedItem = choices.Find(c => c.Color == color);
        (Title, PrimaryButtonText, NameBox.Text) = (title, action, name);
        NameBox.Loaded += (_, _) => NameBox.SelectAll();
        IsPrimaryButtonEnabled = name.Length > 0;
    }

    void OnNameChanged(object sender, TextChangedEventArgs e) => IsPrimaryButtonEnabled = NameBox.Text.Trim().Length > 0;
    Color? Chosen => (Colors.SelectedItem as HeaderColor)?.Color;

    public static async Task<ServiceSection?> AddAsync(XamlRoot root, ServiceSection? after)
    {
        var dialog = new HeaderDialog(root, "New header", "Add header", "", null);
        return await dialog.ShowAsync() == ContentDialogResult.Primary ? LiveState.Current.AddSection(dialog.NameBox.Text.Trim(), dialog.Chosen, after) : null;
    }

    public static async Task EditAsync(XamlRoot root, ServiceSection section)
    {
        var dialog = new HeaderDialog(root, "Name and color", "Save", section.Name, section.Color);
        if (await dialog.ShowAsync() == ContentDialogResult.Primary) LiveState.Current.EditSection(section, dialog.NameBox.Text.Trim(), dialog.Chosen);
    }
}
