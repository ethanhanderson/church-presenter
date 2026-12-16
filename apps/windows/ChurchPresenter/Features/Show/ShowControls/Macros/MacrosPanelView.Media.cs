using ChurchPresenter.Controls.Editor;
using ChurchPresenter.Services.Automation;
using ChurchPresenter.Services.Automation.Macros;
using ChurchPresenter.ViewModels;

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Microsoft.Windows.Storage.Pickers;

namespace ChurchPresenter.Features.Show.ShowControls.Macros;

// The file commands of the macro menu (Add Media Action, Import Icon) and the custom icon images of the rows and tiles (C825).
// The view only picks the file and makes the bitmap; the view model and IMacroPanelService do the import and the save (I173).
public sealed partial class MacrosPanelView
{
    // The tiles are 64 px; 128 decoded pixels stay sharp at 200% scale and keep memory small.
    private const int IconDecodePixels = 128;

    // Icon files are named by a new GUID on import and never rewritten, so a path always means the same picture and the bitmap can be cached.
    private static readonly Dictionary<string, BitmapImage> IconImages = new(StringComparer.OrdinalIgnoreCase);

    // A file that did not decode shows the default glyph from then on.
    private static readonly HashSet<string> FailedIconImages = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The custom icon bitmap of a row, or null (the row shows its glyph).</summary>
    public static ImageSource? IconImage(string? path)
    {
        if (!HasIconImage(path))
            return null;

        if (!IconImages.TryGetValue(path!, out BitmapImage? image))
        {
            image = new BitmapImage { DecodePixelWidth = IconDecodePixels, UriSource = new Uri(path!) };
            IconImages[path!] = image;
        }

        return image;
    }

    /// <summary>Visible when the row has a custom icon image that has not failed to load.</summary>
    public static Visibility IconImageVisibility(string? path) => HasIconImage(path) ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>Visible when the row shows its glyph: no custom image (or the image failed) and no Nucleo icon.</summary>
    public static Visibility IconGlyphVisibility(string? path, string? nucleo) =>
        HasIconImage(path) || NucleoKindOrNull(nucleo) is not null ? Visibility.Collapsed : Visibility.Visible;

    /// <summary>Visible when the resolved icon is a Nucleo icon that the app can draw.</summary>
    public static Visibility NucleoVisibility(string? nucleo) => NucleoKindOrNull(nucleo) is null ? Visibility.Collapsed : Visibility.Visible;

    /// <summary>The <see cref="NucleoOutlineIcon.Kind"/> of a Nucleo file stem; a placeholder kind when there is none (the icon is then collapsed).</summary>
    public static string NucleoKind(string? nucleo) => NucleoKindOrNull(nucleo) ?? nameof(NucleoUiOutlineKind.Star);

    // A macro stem draws from the Macro folder; an interface stem (stored by older builds) draws through its inspector kind.
    internal static string? NucleoKindOrNull(string? nucleo) =>
        MacroPanelChoices.IsMacroNucleoStem(nucleo) ? NucleoOutlineIcon.MacroKind(nucleo!.ToLowerInvariant()) : NucleoOutlineIcon.KindOf(nucleo);

    private static bool HasIconImage(string? path) => !string.IsNullOrEmpty(path) && !FailedIconImages.Contains(path);

    // A corrupt or unreadable file: hide the image and show the glyph beside it in the same grid.
    private void IconImage_ImageFailed(object sender, ExceptionRoutedEventArgs e)
    {
        if (sender is not Image image)
            return;

        if (image.Tag is string path)
        {
            FailedIconImages.Add(path);
            IconImages.Remove(path);
        }

        image.Visibility = Visibility.Collapsed;
        if (VisualTreeHelper.GetParent(image) is Panel parent)
        {
            foreach (TextBlock glyph in parent.Children.OfType<TextBlock>())
                glyph.Visibility = Visibility.Visible;
        }
    }

    // Add Media Action (ProPresenter's menu item). Audio Stream is not offered: audioInput is unsupported by contract (I164, C825).
    private void AddMediaItems(MenuFlyout menu, MacroPanelRowViewModel row)
    {
        var media = new MenuFlyoutSubItem { Text = "Add Media Action", Icon = new FontIcon { Glyph = "" } };
        AutomationProperties.SetAutomationId(media, "MacrosPanelMenuAddMediaAction");
        media.Items.Add(Item("From Explorer…", "MacrosPanelMenuAddMediaFromExplorer", "", () => _ = AddMediaFromExplorerAsync(row)));
        media.Items.Add(Item("Video Stream", "MacrosPanelMenuAddMediaVideoStream", "", () => _ = _panel!.AddActionAsync(row, MacroActionKinds.VideoInput)));
        menu.Items.Add(media);
    }

    private async Task AddMediaFromExplorerAsync(MacroPanelRowViewModel row)
    {
        if (await PickFileAsync(MacroPanelChoices.MediaFileTypes, PickerLocationId.VideosLibrary, "pick a media file") is { } path)
            await _panel!.AddMediaActionAsync(row, path);
    }

    private async Task ImportIconAsync(MacroPanelRowViewModel row)
    {
        if (await PickFileAsync(MacroPanelChoices.ImageIconExtensions, PickerLocationId.PicturesLibrary, "pick an icon image") is { } path)
            await _panel!.ImportIconAsync(row, path);
    }

    // Ensures: the picked path, or null when the operator cancels or the picker fails (the failure shows in the status line).
    private async Task<string?> PickFileAsync(IEnumerable<string> types, PickerLocationId start, string verb)
    {
        if (App.MainWindow is not { } window)
            return null;

        try
        {
            var picker = new FileOpenPicker(window.AppWindow.Id) { SuggestedStartLocation = start };
            foreach (string type in types)
                picker.FileTypeFilter.Add(type);

            return await picker.PickSingleFileAsync() is { Path: { Length: > 0 } path } ? path : null;
        }
        catch (Exception ex)
        {
            _panel?.ShowStatus($"Could not {verb}: {ex.Message}");
            return null;
        }
    }
}
