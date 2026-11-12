using System.Diagnostics;
using System.Runtime.InteropServices.WindowsRuntime;

using ChurchPresenter.Backend.Rendering;
using ChurchPresenter.Controls.Editor;
using ChurchPresenter.Controls.Rendering.Engine;
using ChurchPresenter.Features.Editor.Dialogs;
using ChurchPresenter.Features.Show.Sidebar;

using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Features.Show.Dialogs;

/// <inheritdoc />
/// <remarks>
/// Ports the presentation create, import, export, info, and resize flows of the old sidebar. It lives here, not under the
/// sidebar folders, because it writes the catalog through <see cref="ILocalCollectionService"/> and
/// <see cref="ICollectionPackageService"/> (invariant I4 covers the sidebar view models).
/// </remarks>
internal sealed class SidebarPresentationHost(
    ISidebarDialogService dialogs,
    ILocalCollectionService localCollection,
    ICollectionPackageService packages,
    IPresentationProjectService projects,
    IContentDirectoryService content,
    IThemeLibraryService themeLibrary,
    IThemeApplicationService themeApplier,
    IOutputTopologyService topology,
    ICatalogService catalog,
    ThumbnailEngine thumbnails,
    ILogger<SidebarPresentationHost> logger) : ISidebarPresentationHost
{
    public async Task<SidebarHostResult?> CreatePresentationAsync(string? libraryId, string? playlistId, CancellationToken cancellationToken)
    {
        var libraries = catalog.Catalog.Libraries.ToList();
        if (libraries.Count == 0)
            throw new InvalidOperationException("Create a library first, then create presentations in it.");

        var request = await PromptCreationAsync(libraries, libraryId, playlistId).ConfigureAwait(true);
        if (request == null)
            return null;

        var created = await localCollection.CreatePresentationAsync(
            request.Name, request.LibraryId, request.PlaylistId, null, null, request.AspectRatio, request.SlideSize, cancellationToken).ConfigureAwait(true);
        if (request.Theme != null)
            ApplyTheme(created.LocalPath, request.Theme);

        return new SidebarHostResult($"Created \"{created.Title}\".", created.LibraryId, created.PlaylistId, created.LocalPath);
    }

    public async Task<SidebarHostResult?> ImportPresentationsAsync(
        IReadOnlyList<string> paths,
        string? libraryId,
        string? playlistId,
        CancellationToken cancellationToken)
    {
        if (paths.Count == 0)
            return null;

        ImportedPresentationResult? last = null;
        foreach (var path in paths)
            last = await localCollection.ImportPresentationAsync(path, libraryId, playlistId, null, null, cancellationToken).ConfigureAwait(true);

        var message = paths.Count == 1 ? $"Imported \"{last!.Title}\"." : $"Imported {paths.Count} presentations.";
        return new SidebarHostResult(message, last!.LibraryId, last.PlaylistId, last.LocalPath);
    }

    public async Task<SidebarHostResult?> ImportLibraryFolderAsync(CancellationToken cancellationToken)
    {
        var folder = await dialogs.PickFolderAsync(cancellationToken).ConfigureAwait(true);
        if (folder == null)
            return null;

        var result = await localCollection.ImportLibraryAsync(folder, null, cancellationToken).ConfigureAwait(true);
        return new SidebarHostResult($"Imported {result.ImportedPresentationPaths.Count} presentation(s) into the library.", result.LibraryId);
    }

    public async Task<SidebarHostResult?> ImportLibraryPackageAsync(CancellationToken cancellationToken)
    {
        var files = await dialogs.PickFilesAsync(new[] { ".cplibrary" }, false, cancellationToken).ConfigureAwait(true);
        if (files.Count == 0)
            return null;

        var imported = await packages.ImportLibraryAsync(files[0], cancellationToken).ConfigureAwait(true);
        return new SidebarHostResult($"Imported library package with {imported.ImportedPresentationPaths.Count} presentation(s).", imported.LibraryId);
    }

    public async Task<SidebarHostResult?> ImportPlaylistPackageAsync(CancellationToken cancellationToken)
    {
        var files = await dialogs.PickFilesAsync(new[] { ".cpplaylist" }, false, cancellationToken).ConfigureAwait(true);
        if (files.Count == 0)
            return null;

        var imported = await packages.ImportPlaylistAsync(files[0], cancellationToken).ConfigureAwait(true);
        return new SidebarHostResult($"Imported playlist package with {imported.ImportedPresentationPaths.Count} presentation(s).", null, imported.PlaylistId);
    }

    public async Task<SidebarHostResult?> ExportLibraryAsync(string libraryId, string name, CancellationToken cancellationToken)
    {
        var path = await dialogs.PickSaveFileAsync(name, ".cplibrary", "Church Presenter Library", cancellationToken).ConfigureAwait(true);
        if (path == null)
            return null;

        await packages.ExportLibraryAsync(libraryId, path, cancellationToken).ConfigureAwait(true);
        return new SidebarHostResult($"Exported library \"{name}\".");
    }

    public async Task<SidebarHostResult?> ExportPlaylistAsync(string playlistId, string name, CancellationToken cancellationToken)
    {
        var (confirmed, includeMedia) = await dialogs.ConfirmWithOptionAsync(
            "Export Playlist Package",
            $"Export \"{name}\" with its presentations.",
            "Include media and fonts in embedded presentations",
            true,
            "Export",
            cancellationToken).ConfigureAwait(true);
        if (!confirmed)
            return null;

        var path = await dialogs.PickSaveFileAsync(name, ".cpplaylist", "Church Presenter Playlist", cancellationToken).ConfigureAwait(true);
        if (path == null)
            return null;

        var options = new CollectionPackageExportOptions { IncludeMedia = includeMedia, IncludeFonts = includeMedia };
        await packages.ExportPlaylistAsync(playlistId, path, options, cancellationToken).ConfigureAwait(true);
        return new SidebarHostResult($"Exported playlist \"{name}\".");
    }

    public async Task<bool> ShowPresentationInfoAsync(string presentationPath, CancellationToken cancellationToken)
    {
        if (OwnerElement() is not { } owner)
            return false;

        var project = projects.Open(presentationPath);
        var dialog = PresentationInfoDialog.Create(project, owner);
        if (await dialogs.ShowDialogAsync(dialog).ConfigureAwait(true) != ContentDialogResult.Primary || dialog.Result == null)
            return false;

        PresentationInfoDialog.Commit(project, dialog.Result, dialog.PendingArtworkPath);
        projects.Save(project, presentationPath);
        return true;
    }

    public IReadOnlyList<SidebarSizeChoice> GetSizeChoices() =>
        PresentationSizeChoices.FromConfiguredScreens(topology)
            .Concat(PresentationSizeChoices.Common)
            .Select(choice => new SidebarSizeChoice(choice.Name, choice.Size.Width, choice.Size.Height))
            .DistinctBy(choice => (choice.Width, choice.Height))
            .ToList();

    public async Task<SidebarSizeChoice?> PromptCustomSizeAsync(string presentationPath, CancellationToken cancellationToken)
    {
        if (OwnerElement() is not { } owner)
            return null;

        var current = PresentationSizeChoices.Common[0];
        try
        {
            var project = projects.Open(presentationPath);
            var size = PresentationModelUtilities.GetBaseSlideSize(project.Manifest.AspectRatio, project.Manifest.SlideSize);
            current = PresentationSizeChoices.Create("Current", size.Width, size.Height);
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException)
        {
            logger.LogDebug(ex, "Could not read the current size of {Path}; using a default.", presentationPath);
        }

        var custom = await PresentationSizeChoices.PromptCustomAsync(owner, current).ConfigureAwait(true);
        return custom == null ? null : new SidebarSizeChoice(custom.Name, custom.Size.Width, custom.Size.Height);
    }

    public async Task<SidebarHostResult?> ExportImagesAsync(string presentationPath, string title, CancellationToken cancellationToken)
    {
        var folder = await dialogs.PickFolderAsync(cancellationToken).ConfigureAwait(true);
        if (folder == null)
            return null;

        var project = projects.Open(presentationPath);
        Directory.CreateDirectory(folder);
        int exported = 0, failed = 0;
        foreach (var slide in project.Slides)
        {
            if (await TryExportSlideAsync(project, slide, folder, exported + failed + 1).ConfigureAwait(true))
                exported++;
            else
                failed++;
        }

        if (exported == 0 && failed > 0)
            throw new InvalidOperationException($"All {failed} slide(s) failed to render. No images were exported.");

        return new SidebarHostResult(failed == 0
            ? $"Exported {exported} slide image(s) for \"{title}\"."
            : $"Exported {exported} slide(s), {failed} failed for \"{title}\".");
    }

    public void OpenFileLocation(string path)
    {
        var resolved = content.ResolvePresentationPath(path);
        Process.Start(new ProcessStartInfo { FileName = "explorer.exe", Arguments = $"/select,\"{resolved}\"", UseShellExecute = true });
    }

    public void OpenInEditor()
    {
        if (App.MainWindow is MainWindow window)
            window.NavigateToEditorPage();
    }

    public void OpenInReflow()
    {
        if (App.MainWindow is MainWindow window)
            window.NavigateToReflowPage();
    }

    private async Task<bool> TryExportSlideAsync(PresentationProject project, PresentationSlide slide, string folder, int number)
    {
        try
        {
            var fileName = $"{SanitizeFileName(project.Manifest.Title)}_{number:D3}.png";
            await using var stream = File.Open(Path.Combine(folder, fileName), FileMode.Create, FileAccess.ReadWrite, FileShare.None);
            using var random = stream.AsRandomAccessStream();
            await thumbnails.SaveSlidePngAsync(project, slide, RenderIntent.Export, random).ConfigureAwait(true);
            return true;
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or UnauthorizedAccessException)
        {
            logger.LogWarning(ex, "Slide image export failed for slide {SlideId}.", slide.Id);
            return false;
        }
    }

    private async Task<CreatePresentationDialogResult?> PromptCreationAsync(List<LibraryDto> libraries, string? libraryId, string? playlistId)
    {
        if (OwnerElement() is not { } owner)
            return null;

        var themes = await themeLibrary.LoadAsync().ConfigureAwait(true);
        var themeChoices = new List<ThemePreviewChoice> { new(null, "No theme") };
        themeChoices.AddRange(themes.Select(theme => new ThemePreviewChoice(theme, theme.Name)));

        var screenSizes = PresentationSizeChoices.FromConfiguredScreens(topology);
        var common = PresentationSizeChoices.Common;
        var playlistChoices = new List<CreatePresentationPlaylistChoice> { new(null, "No playlist") };
        playlistChoices.AddRange(catalog.Catalog.Playlists.Where(p => !p.IsTemplate).Select(p => new CreatePresentationPlaylistChoice(p, p.Name)));

        var selected = libraries.FirstOrDefault(l => string.Equals(l.Id, libraryId, StringComparison.OrdinalIgnoreCase)) ?? libraries[0];
        var dialog = new NewPresentationDialog(
            themeChoices,
            screenSizes,
            common,
            libraries,
            playlistChoices,
            selected,
            screenSizes.FirstOrDefault() ?? common[0],
            current => PresentationSizeChoices.PromptCustomAsync(owner, current)).ConfigureForPage(owner);

        return await dialogs.ShowDialogAsync(dialog).ConfigureAwait(true) == ContentDialogResult.Primary ? dialog.Result : null;
    }

    private void ApplyTheme(string presentationPath, ThemeTemplate theme)
    {
        var project = projects.Open(presentationPath);
        themeApplier.ApplyLinkedThemeToPresentation(project, theme);
        project.Manifest.UpdatedAt = DateTime.UtcNow.ToString("O");
        projects.Save(project, presentationPath);
    }

    private FrameworkElement? OwnerElement() => dialogs.XamlRoot?.Content as FrameworkElement;

    private static string SanitizeFileName(string? value)
    {
        var source = string.IsNullOrWhiteSpace(value) ? "Presentation" : value.Trim();
        foreach (var invalid in Path.GetInvalidFileNameChars())
            source = source.Replace(invalid, '_');

        return source;
    }
}
