using ChurchPresenter.App.Tests.Structure;
using ChurchPresenter.Models.Editor;

namespace ChurchPresenter.App.Tests.Editor;

/// <summary>
/// Shell catalog and capability rules. The host catalog and plugins cannot be referenced from this project (no WinUI), so the rule
/// lives in the pure <see cref="EditorShellCapabilityTable"/> and a source scan guards the owner rule: no per-shell branch in the shared core.
/// </summary>
[TestClass]
public sealed class EditorShellCatalogTests
{

    [TestMethod]
    public void Presentation_has_notes_build_guides_show_save_as_and_theme_apply()
    {
        EditorShellCapabilities caps = EditorShellCapabilityTable.For(EditorShellKind.Presentation);
        Assert.AreEqual(EditorShellCapabilities.Notes | EditorShellCapabilities.Build | EditorShellCapabilities.Guides
            | EditorShellCapabilities.ShowLive | EditorShellCapabilities.SaveAs | EditorShellCapabilities.ApplyThemeInInspector
            | EditorShellCapabilities.SlideShowData | EditorShellCapabilities.SlideTransition
            | EditorShellCapabilities.SectionSetsSlideLabel, caps);
    }

    [TestMethod]
    public void Theme_hides_notes_build_guides_show_and_save_as()
    {
        Assert.AreEqual(EditorShellCapabilities.None, EditorShellCapabilityTable.For(EditorShellKind.Theme));
    }

    [TestMethod]
    [DataRow(EditorShellKind.Stage)]
    [DataRow(EditorShellKind.Props)]
    [DataRow(EditorShellKind.Mask)]
    public void Unbuilt_shells_are_not_built_and_throw_NotSupported_C421(EditorShellKind kind)
    {
        Assert.IsFalse(EditorShellCapabilityTable.IsBuilt(kind));
        Assert.ThrowsExactly<NotSupportedException>(() => EditorShellCapabilityTable.For(kind));
    }

    [TestMethod]
    public void Host_catalog_resolves_only_built_kinds_through_the_capability_table()
    {
        // Source scan of Features/Editor/Shells/EditorShellCatalog.cs: Resolve calls EditorShellCapabilityTable.IsBuilt before it returns a plugin.
        string text = File.ReadAllText(Path.Combine(RepoLocator.Root, "apps", "windows", "ChurchPresenter", "Features", "Editor", "Shells", "EditorShellCatalog.cs"));
        StringAssert.Contains(text, "EditorShellCapabilityTable.IsBuilt");
    }

    /// <summary>Owner rule (I143): the shared core and its view model hold no per-shell branch. Live: it passes now and fails on a new branch.</summary>
    [TestMethod]
    public void Shared_editor_view_model_has_no_per_shell_branch()
    {
        string folder = Path.Combine(RepoLocator.Root, "apps", "windows", "ChurchPresenter", "ViewModels", "Editor");
        string[] forbidden = ["IsThemeShell", "IsPresentationShell", "EditorShellKind.Theme", "EditorShellKind.Presentation", "is ThemeShellPlugin", "is PresentationShellPlugin"];
        var violations = new List<string>();
        foreach (string file in Directory.EnumerateFiles(folder, "*.cs", SearchOption.AllDirectories))
        {
            foreach (string line in File.ReadLines(file))
            {
                string trimmed = line.TrimStart();
                if (trimmed.StartsWith("//", StringComparison.Ordinal) || trimmed.StartsWith("*", StringComparison.Ordinal))
                    continue;
                foreach (string token in forbidden)
                {
                    if (line.Contains(token, StringComparison.Ordinal))
                        violations.Add($"{Path.GetFileName(file)}|{token}");
                }
            }
        }

        Assert.IsEmpty(violations, string.Join(", ", violations));
    }
}
