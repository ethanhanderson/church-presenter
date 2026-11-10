using ChurchPresenter.Features.Editor.Dialogs;
using ChurchPresenter.Models.Editor;
using ChurchPresenter.Services.Editor;

using CommunityToolkit.Mvvm.Input;

using Windows.Storage.Pickers;

namespace ChurchPresenter.ViewModels;

public partial class EditorWorkspaceViewModel
{
    [RelayCommand]
    private void AddShape(string? shapeType)
    {
        if (Project == null || SelectedSlide == null)
            return;

        string type = string.IsNullOrWhiteSpace(shapeType) ? "rectangle" : shapeType;
        SyncSessionForMutation();
        EditorMutationResult? result = _editorMutation.AddShapeLayer(type);
        if (ApplyMutationResult(result, $"Added {type} layer"))
            return;

        CommitSlideMutation(slide =>
        {
            slide.Layers.Add(PresentationModelUtilities.CreateShapeLayer(type, Project.Manifest.SlideSize));
        });
    }

    [RelayCommand]
    private void AddPenLayer()
    {
        SyncSessionForMutation();
        EditorMutationResult? result = _editorMutation.AddPenLayer();
        ApplyMutationResult(result, "Added pen layer");
    }

    [RelayCommand]
    private async Task AddWebLayer()
    {
        if (Project == null || SelectedSlide == null || App.MainWindow?.Content?.XamlRoot == null)
            return;

        string? url = await WebUrlInputDialog.ShowAsync(App.MainWindow.Content.XamlRoot).ConfigureAwait(true);
        if (string.IsNullOrWhiteSpace(url))
            return;

        SyncSessionForMutation();
        EditorMutationResult? result = _editorMutation.AddWebLayer(url.Trim());
        ApplyMutationResult(result, "Added web layer");
    }

    [RelayCommand]
    private async Task AddVideoLayer()
    {
        string? mediaPath = await PickMediaFileAsync(includeVideo: true, includeImage: false).ConfigureAwait(true);
        if (string.IsNullOrWhiteSpace(mediaPath))
            return;

        SyncSessionForMutation();
        EditorMutationResult? result = _editorMutation.AddVideoLayer(mediaPath, System.IO.Path.GetFileNameWithoutExtension(mediaPath));
        ApplyMutationResult(result, "Added video layer");
    }

    [RelayCommand]
    private async Task AddMediaLayer()
    {
        string? mediaPath = await PickMediaFileAsync(includeVideo: true, includeImage: true).ConfigureAwait(true);
        if (string.IsNullOrWhiteSpace(mediaPath))
            return;

        string mediaType = IsVideoPath(mediaPath) ? "video" : "image";
        SyncSessionForMutation();
        EditorMutationResult? result = _editorMutation.AddMediaLayer(
            mediaPath,
            mediaType,
            System.IO.Path.GetFileNameWithoutExtension(mediaPath));
        ApplyMutationResult(result, "Added media layer");
    }

    [RelayCommand]
    private async Task OpenMediaCueInspectorAsync()
    {
        if (SelectedSlide == null || SelectedSlide.MediaCues.Count == 0 || App.MainWindow?.Content?.XamlRoot == null)
        {
            StatusMessage = SelectedSlide?.MediaCues.Count == 0
                ? "No media cues on this slide"
                : "Select a slide with media cues";
            return;
        }

        await MediaCueInspectorDialog.ShowAsync(SelectedSlide, App.MainWindow.Content.XamlRoot).ConfigureAwait(true);
        MarkDirty("Updated media cue");
        OnPropertyChanged(nameof(SelectedSlidePreview));
    }

    private static async Task<string?> PickMediaFileAsync(bool includeVideo, bool includeImage)
    {
        if (App.MainWindow == null)
            return null;

        var picker = new FileOpenPicker();
        var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(App.MainWindow);
        WinRT.Interop.InitializeWithWindow.Initialize(picker, hwnd);
        picker.ViewMode = PickerViewMode.Thumbnail;
        picker.SuggestedStartLocation = PickerLocationId.PicturesLibrary;

        if (includeImage)
        {
            foreach (string ext in new[] { ".jpg", ".jpeg", ".png", ".gif", ".bmp", ".webp" })
                picker.FileTypeFilter.Add(ext);
        }

        if (includeVideo)
        {
            foreach (string ext in new[] { ".mp4", ".mov", ".avi", ".mkv", ".webm", ".wmv" })
                picker.FileTypeFilter.Add(ext);
        }

        var file = await picker.PickSingleFileAsync();
        return file?.Path;
    }

    private static bool IsVideoPath(string path)
    {
        string extension = System.IO.Path.GetExtension(path);
        return extension.Equals(".mp4", StringComparison.OrdinalIgnoreCase)
               || extension.Equals(".mov", StringComparison.OrdinalIgnoreCase)
               || extension.Equals(".avi", StringComparison.OrdinalIgnoreCase)
               || extension.Equals(".mkv", StringComparison.OrdinalIgnoreCase)
               || extension.Equals(".webm", StringComparison.OrdinalIgnoreCase)
               || extension.Equals(".wmv", StringComparison.OrdinalIgnoreCase);
    }
}
