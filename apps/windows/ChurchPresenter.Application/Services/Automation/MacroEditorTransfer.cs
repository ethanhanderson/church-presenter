using ChurchPresenter.Services.Automation.Macros;

namespace ChurchPresenter.Services.Automation;

/// <summary>One entry of the Action Palette list: a category header, or an action kind (the Macros panel Add Action groups).</summary>
/// <param name="Kind">The action kind; empty for a header.</param>
/// <param name="Name">The display name (the category name for a header).</param>
/// <param name="Glyph">The icon glyph; empty for a header.</param>
public sealed record MacroPaletteEntry(string Kind, string Name, string Glyph)
{
    /// <summary>True for a category header (not draggable).</summary>
    public bool IsHeader => Kind.Length == 0;
}

/// <summary>What Export writes.</summary>
public enum MacroExportScope
{
    /// <summary>The stored version of the open macro.</summary>
    OpenMacro,

    /// <summary>Every macro the list shows (the chosen collection, or all).</summary>
    ListedMacros,
}

/// <summary>
/// The rules of the action palette entries, Export, and Import (C808). Export and Import go through <c>IMacroLibraryService</c>
/// (<c>ExportAsync</c>, <c>ImportAsync</c>); the editor writes nothing itself (I172). Pure.
/// </summary>
public static class MacroEditorTransfer
{
    /// <summary>The file extension of an export.</summary>
    public const string Extension = ".json";

    /// <summary>The file type name the pickers show.</summary>
    public const string FileTypeLabel = "Church Presenter macros";

    /// <summary>The palette list: each category in category order as a header, then its actions in palette order.</summary>
    public static IReadOnlyList<MacroPaletteEntry> PaletteEntries(IReadOnlyList<MacroActionDescriptor> available)
    {
        ArgumentNullException.ThrowIfNull(available);
        return
        [
            .. available.GroupBy(descriptor => descriptor.Category).OrderBy(group => group.Key).SelectMany(group =>
                group.Select(descriptor => new MacroPaletteEntry(descriptor.Kind, descriptor.DisplayName, descriptor.Glyph))
                    .Prepend(new MacroPaletteEntry(string.Empty, group.Key.ToString(), string.Empty))),
        ];
    }

    /// <summary>
    /// The ids Export writes: the open macro when it is stored (a never-saved macro exports nothing), or the listed macros.
    /// The library adds the macros they run (<c>IMacroLibraryService.ExportAsync</c>).
    /// </summary>
    public static IReadOnlyList<string> ExportIds(MacroExportScope scope, string? openStoredId, IReadOnlyList<MacroDefinition> listed)
    {
        ArgumentNullException.ThrowIfNull(listed);
        if (scope == MacroExportScope.ListedMacros)
            return [.. listed.Select(macro => macro.Id)];

        return openStoredId is null ? [] : [openStoredId];
    }

    /// <summary>The suggested file name (no extension): the open macro's name, or the collection name, or "Macros"; characters a file name cannot hold become '_'.</summary>
    public static string SuggestedFileName(MacroExportScope scope, string? openName, string? collectionName)
    {
        string? name = scope == MacroExportScope.OpenMacro ? openName : collectionName;
        string chosen = string.IsNullOrWhiteSpace(name) ? "Macros" : name.Trim();
        char[] invalid = Path.GetInvalidFileNameChars();
        return new string([.. chosen.Select(c => invalid.Contains(c) ? '_' : c)]);
    }

    /// <summary>
    /// The status after an export. Ensures: says when nothing was written (a never-saved macro or an empty list), and warns that unsaved
    /// changes are not in the file (Export writes the stored macros, not the draft).
    /// </summary>
    public static string ExportMessage(int count, bool openIsDirty)
    {
        if (count == 0)
            return "Nothing to export: save the macro first, or choose a list with macros.";

        string written = count == 1 ? "Exported 1 macro." : $"Exported {count} macros.";
        return openIsDirty ? $"{written} Unsaved changes are not in the file: export writes the stored macros." : written;
    }

    /// <summary>The status after an import: "Imported." or the reason the library refused it (nothing is saved then).</summary>
    public static string ImportMessage(MacroLibraryResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        return result.Succeeded ? "Imported. Imported macros with an id that already exists got a new id." : MacroEditorStatus.Failure(result, "import") ?? "Could not import.";
    }
}
