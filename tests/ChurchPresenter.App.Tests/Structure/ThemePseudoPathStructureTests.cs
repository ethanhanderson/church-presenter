namespace ChurchPresenter.App.Tests.Structure;

/// <summary>
/// I143 (pseudo-path half): the <c>theme:{id}</c> session key never reaches a file or path service. A source scan, line by line,
/// of every hand-written file under <c>apps/windows</c> except <c>ThemeDocumentProjection.cs</c> (the owner of the prefix).
/// Comments are not scanned. It is a text scan: it catches the key and a path call on one line, not a value that flows through a variable.
/// </summary>
[TestClass]
public sealed class ThemePseudoPathStructureTests
{
    private static readonly string[] PathCallTokens =
    [
        "IContentDirectoryService", "_contentDirectories", "IContentStore", "_contentStore", "File.", "Directory.", "Path.",
        "SaveProjectAsync", "OpenProject", "IPresentationDocumentService",
    ];

    [TestMethod]
    public void I143_theme_pseudo_path_never_reaches_a_file_or_path_service()
    {
        var violations = new List<string>();
        foreach (string file in StructureSources.EnumerateAppSources(".cs"))
        {
            if (file.EndsWith("ThemeDocumentProjection.cs", StringComparison.Ordinal))
                continue;
            int number = 0;
            foreach (string line in File.ReadLines(file))
            {
                number++;
                if (IsViolation(line))
                    violations.Add($"{StructureSources.Relative(file)}:{number}");
            }
        }

        Assert.IsEmpty(violations, string.Join(", ", violations));
    }

    [TestMethod]
    public void I143_scan_detects_a_pseudo_path_in_a_path_call()
    {
        Assert.IsTrue(IsViolation("File.ReadAllText(ThemeDocumentProjection.PseudoPath(id));"));
        Assert.IsTrue(IsViolation("await mutation.SaveProjectAsync(project, \"theme:\" + id);"));
        Assert.IsFalse(IsViolation("// File.ReadAllText(ThemeDocumentProjection.PseudoPath(id));"));
        Assert.IsFalse(IsViolation("string key = ThemeDocumentProjection.PseudoPath(id);"));
    }

    private static bool IsViolation(string line)
    {
        string trimmed = line.TrimStart();
        if (trimmed.StartsWith("//", StringComparison.Ordinal) || trimmed.StartsWith("*", StringComparison.Ordinal)
            || trimmed.StartsWith("/*", StringComparison.Ordinal))
            return false;

        bool namesKey = line.Contains("PseudoPath(", StringComparison.Ordinal)
            || line.Contains("PseudoPathPrefix", StringComparison.Ordinal)
            || line.Contains("\"theme:", StringComparison.Ordinal);
        return namesKey && PathCallTokens.Any(token => line.Contains(token, StringComparison.Ordinal));
    }
}
