using ChurchPresenter.Models.Media;
using ChurchPresenter.Services.Automation.Macros;

namespace ChurchPresenter.Services.Automation;

// The two panel commands that bring a file in (C825): Add Media Action › From Explorer and Import Icon.
// Both check everything they can before they touch the disk, then change the macro through EditAsync, so I173 holds for them too.
public sealed partial class MacroPanelService
{
    /// <summary>The folder of custom icon files: <c>{content root}/Configurations/MacroIcons/</c>.</summary>
    private string IconDirectory => Path.Combine(_directories.GetConfigurationsDirectory(), MacroPanelChoices.IconFolderName);

    /// <inheritdoc />
    public async Task<MacroPanelEditResult> AddMediaActionAsync(string macroId, string filePath, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        if (MacroValidationWalk.Find(_library.Current, macroId) is not { } stored)
            return MacroPanelRules.NotFound(macroId);

        (MediaLibraryItem? item, string? problem) = await ImportMediaAsync(filePath, cancellationToken).ConfigureAwait(false);
        if (item is null)
            return new MacroPanelEditResult(MacroPanelEditOutcome.Failed, stored.Id, problem);

        string? actionId = null;
        bool isAudio = MacroPanelChoices.IsAudioMedia(item.Type);
        MacroPanelEditResult result = await EditAsync(
            stored.Id,
            macro =>
            {
                (MacroDefinition next, string added) = MacroPanelEdits.AppendMediaAction(macro, item.Id, isAudio);
                actionId = added;
                return next;
            },
            cancellationToken).ConfigureAwait(false);
        return result.Outcome == MacroPanelEditOutcome.Saved ? result with { ActionId = actionId } : result;
    }

    /// <inheritdoc />
    public async Task<MacroPanelEditResult> ImportIconAsync(string macroId, string sourcePath, CancellationToken cancellationToken = default)
    {
        if (MacroValidationWalk.Find(_library.Current, macroId) is not { } stored)
            return MacroPanelRules.NotFound(macroId);

        if (IconSourceProblem(sourcePath) is { } problem)
            return new MacroPanelEditResult(MacroPanelEditOutcome.Invalid, stored.Id, problem);

        string fileName = Guid.NewGuid().ToString("N") + Path.GetExtension(sourcePath).ToLowerInvariant();
        string target = Path.Combine(IconDirectory, fileName);
        if (await CopyIconAsync(sourcePath, target, cancellationToken).ConfigureAwait(false) is { } copyProblem)
            return new MacroPanelEditResult(MacroPanelEditOutcome.Failed, stored.Id, copyProblem);

        string key = MacroPanelChoices.ImageIconKey(fileName);
        MacroPanelEditResult result = await EditAsync(stored.Id, macro => MacroPanelEdits.SetIcon(macro, key), cancellationToken).ConfigureAwait(false);
        if (result.Outcome != MacroPanelEditOutcome.Saved)
            TryDelete(target);

        return result;
    }

    /// <inheritdoc />
    public string? IconImagePath(string? iconKey)
    {
        if (MacroPanelChoices.ImageFileName(iconKey) is not { } fileName)
            return null;

        try
        {
            string path = Path.Combine(IconDirectory, fileName);
            return File.Exists(path) ? path : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
        {
            // No content root yet, or a path the system refuses: the row shows the default glyph.
            return null;
        }
    }

    private async Task<(MediaLibraryItem? Item, string? Problem)> ImportMediaAsync(string filePath, CancellationToken cancellationToken)
    {
        try
        {
            MediaLibraryItem? item = await _media.AddRootItemAsync(filePath, cancellationToken).ConfigureAwait(false);
            return item is null || string.IsNullOrWhiteSpace(item.Id)
                ? (null, "The media library did not add the file.")
                : (item, null);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return (null, $"Could not import the file: {ex.Message}");
        }
    }

    // The checks run before any copy, so a refused file never leaves a stray icon behind.
    private static string? IconSourceProblem(string? sourcePath)
    {
        string extension = Path.GetExtension(sourcePath ?? string.Empty);
        if (!MacroPanelChoices.ImageIconExtensions.Contains(extension, StringComparer.OrdinalIgnoreCase))
            return "Pick a PNG, JPEG, or BMP image.";

        long? length = FileLength(sourcePath!);
        if (length is null)
            return "The image file was not found.";

        return length > MacroPanelChoices.MaxImageIconBytes ? "The image is larger than 2 MB. Pick a smaller image." : null;
    }

    private static long? FileLength(string path)
    {
        try
        {
            var info = new FileInfo(path);
            return info.Exists ? info.Length : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    // Copies off the caller's thread (the panel calls from the UI thread). Ensures: null on success, else a plain message.
    private async Task<string?> CopyIconAsync(string sourcePath, string target, CancellationToken cancellationToken)
    {
        try
        {
            await Task.Run(
                () =>
                {
                    Directory.CreateDirectory(IconDirectory);
                    File.Copy(sourcePath, target, overwrite: false);
                },
                cancellationToken).ConfigureAwait(false);
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return $"Could not copy the icon: {ex.Message}";
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // An orphan icon file is harmless; the macro still has its old icon.
        }
    }
}
