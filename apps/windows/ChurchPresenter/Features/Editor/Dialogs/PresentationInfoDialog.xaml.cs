using ChurchPresenter.Views;

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

using Windows.Storage.Pickers;

namespace ChurchPresenter.Features.Editor.Dialogs;

public sealed partial class PresentationInfoDialog : ContentDialog
{
    private readonly PresentationProject _project;
    private string? _pendingArtworkPath;
    private bool _clearArtwork;

    public PresentationInfoDialog(PresentationProject project)
    {
        ArgumentNullException.ThrowIfNull(project);
        _project = project;
        InitializeComponent();
        LoadFromProject();
    }

    public static PresentationInfoDialog Create(PresentationProject project, FrameworkElement owner) =>
        new PresentationInfoDialog(project).ConfigureForPage(owner);

    internal PresentationInfoState? Result { get; private set; }

    internal string? PendingArtworkPath => _pendingArtworkPath;

    private void LoadFromProject()
    {
        var copyright = _project.Manifest.Copyright;
        CopyrightTitleBox.Text = copyright?.Title ?? string.Empty;
        AuthorsBox.Text = PresentationInfoMutation.FormatAuthors(copyright);
        YearBox.Text = copyright?.Year ?? string.Empty;
        LicenseTextBox.Text = copyright?.LicenseText ?? string.Empty;
        CcliNumberBox.Text = copyright?.CcliNumber ?? string.Empty;
        ShowOnScreenSwitch.IsOn = copyright?.ShowOnScreen == true;
        ArtworkLabel.Text = FormatArtworkLabel(copyright?.ArtworkMediaId);

        switch (_project.Manifest.Background)
        {
            case SolidSlideBackground solid:
                SelectBackgroundKind("solid");
                BackgroundColorBox.Text = string.IsNullOrWhiteSpace(solid.Color) ? "#000000" : solid.Color;
                break;
            case TransparentSlideBackground:
                SelectBackgroundKind("transparent");
                BackgroundColorBox.Text = "#000000";
                break;
            default:
                SelectBackgroundKind("inherit");
                BackgroundColorBox.Text = "#000000";
                break;
        }

        UpdateBackgroundColorVisibility();
    }

    private void SelectBackgroundKind(string tag)
    {
        foreach (var item in BackgroundKindBox.Items.OfType<ComboBoxItem>())
        {
            if (string.Equals(item.Tag as string, tag, StringComparison.OrdinalIgnoreCase))
            {
                BackgroundKindBox.SelectedItem = item;
                return;
            }
        }

        BackgroundKindBox.SelectedIndex = 0;
    }

    private void BackgroundKindBox_SelectionChanged(object sender, SelectionChangedEventArgs e) =>
        UpdateBackgroundColorVisibility();

    private void UpdateBackgroundColorVisibility()
    {
        BackgroundColorBox.Visibility = string.Equals(SelectedBackgroundKind, "solid", StringComparison.OrdinalIgnoreCase)
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    private string SelectedBackgroundKind =>
        (BackgroundKindBox.SelectedItem as ComboBoxItem)?.Tag as string ?? "inherit";

    private async void ChooseArtworkButton_Click(object sender, RoutedEventArgs e)
    {
        if (App.MainWindow == null)
            return;

        var picker = new FileOpenPicker();
        var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(App.MainWindow);
        WinRT.Interop.InitializeWithWindow.Initialize(picker, hwnd);
        picker.ViewMode = PickerViewMode.Thumbnail;
        picker.SuggestedStartLocation = PickerLocationId.PicturesLibrary;
        foreach (string ext in new[] { ".jpg", ".jpeg", ".png", ".gif", ".bmp", ".webp" })
            picker.FileTypeFilter.Add(ext);

        var file = await picker.PickSingleFileAsync();
        if (file == null)
            return;

        _pendingArtworkPath = file.Path;
        _clearArtwork = false;
        ArtworkLabel.Text = file.Name;
    }

    private void Dialog_PrimaryButtonClick(ContentDialog sender, ContentDialogButtonClickEventArgs args)
    {
        var copyright = new PresentationCopyrightInfo
        {
            Title = Normalize(CopyrightTitleBox.Text),
            Authors = PresentationInfoMutation.ParseAuthors(AuthorsBox.Text),
            Year = Normalize(YearBox.Text),
            LicenseText = Normalize(LicenseTextBox.Text),
            CcliNumber = Normalize(CcliNumberBox.Text),
            ShowOnScreen = ShowOnScreenSwitch.IsOn,
            ArtworkMediaId = _clearArtwork ? null : _project.Manifest.Copyright?.ArtworkMediaId,
            Artist = _project.Manifest.Copyright?.Artist,
            Author = _project.Manifest.Copyright?.Author,
            Album = _project.Manifest.Copyright?.Album,
            Publisher = _project.Manifest.Copyright?.Publisher,
        };

        Result = new PresentationInfoState
        {
            Copyright = copyright,
            Background = SelectedBackgroundKind switch
            {
                "solid" => new SolidSlideBackground
                {
                    Color = string.IsNullOrWhiteSpace(BackgroundColorBox.Text) ? "#000000" : BackgroundColorBox.Text.Trim(),
                },
                "transparent" => new TransparentSlideBackground(),
                _ => null,
            },
        };
    }

    internal static void Commit(PresentationProject project, PresentationInfoState state, string? artworkPath)
    {
        PresentationInfoMutation.Apply(project, state);
        if (!string.IsNullOrWhiteSpace(artworkPath))
            PresentationInfoMutation.AttachArtwork(project, artworkPath);
    }

    private static string FormatArtworkLabel(string? artworkMediaId) =>
        string.IsNullOrWhiteSpace(artworkMediaId) ? "No artwork attached" : $"Artwork id: {artworkMediaId}";

    private static string? Normalize(string? value)
    {
        var trimmed = value?.Trim();
        return string.IsNullOrWhiteSpace(trimmed) ? null : trimmed;
    }
}
