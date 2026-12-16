using ChurchPresenter.App.Tests.Reference;

namespace ChurchPresenter.App.Tests.Structure;

/// <summary>
/// I173: the Macros panel view models change macros only through IMacroPanelService. They never call a library write member,
/// resolve services, or touch the pipeline runtime (I3, I9, I11, I118).
/// </summary>
[ReferenceArea(ReferenceAreas.LivePipeline)]
[TestClass]
public sealed class MacroPanelStructureTests
{
    private static readonly string[] Forbidden =
    {
        // The panel's own commands share names with the library members, so the check matches calls on the library field.
        "_library.Save", "_library.Delete", "_library.Duplicate", "_library.Import", "IMacroEditorService", "App.Services", "CuePipelineRuntime", "LayerRouter",
    };

    private static IReadOnlyList<string> PanelFiles() =>
        Directory.EnumerateFiles(Path.Combine(StructureSources.AppsWindows, "ChurchPresenter", "ViewModels", "Show", "Macros"), "*.cs")
            .Where(file => Path.GetFileName(file) is var name && (name.StartsWith("MacrosPanel", StringComparison.Ordinal) || name.StartsWith("MacroActionPopover", StringComparison.Ordinal)))
            .ToList();

    [TestMethod]
    public void I173_panel_view_models_write_only_through_the_panel_service()
    {
        IReadOnlyList<string> files = PanelFiles();
        Assert.IsNotEmpty(files, "the panel view models must exist, or this check proves nothing");
        var violations = files
            .SelectMany(file => Forbidden.Where(File.ReadAllText(file).Contains).Select(token => $"{StructureSources.Relative(file)}: {token}"))
            .ToList();
        Assert.IsEmpty(violations, "the Macros panel writes through IMacroPanelService only (I173)");
    }
}
