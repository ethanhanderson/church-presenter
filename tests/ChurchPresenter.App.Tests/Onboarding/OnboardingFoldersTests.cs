using ChurchPresenter.Onboarding.Flow;

namespace ChurchPresenter.App.Tests.Onboarding;

[TestClass]
public sealed class OnboardingFoldersTests
{
    private string _root = "";

    [TestInitialize]
    public void Init()
    {
        _root = Path.Combine(Path.GetTempPath(), "cp-folders-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
    }

    [TestCleanup]
    public void Cleanup()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    [TestMethod]
    public void SuggestJoinFolder_uses_documents_and_name_when_free()
    {
        var result = OnboardingFolders.SuggestJoinFolder(_root, "Grace", Path.Combine(_root, "Library"));
        Assert.AreEqual(Path.Combine(_root, "Church Presenter - Grace"), result);
    }

    [TestMethod]
    public void SuggestJoinFolder_numbers_non_empty_folders_from_2()
    {
        var first = Path.Combine(_root, "Church Presenter - Grace");
        Directory.CreateDirectory(first);
        File.WriteAllText(Path.Combine(first, "a.txt"), "x");
        Assert.AreEqual(first + " (2)", OnboardingFolders.SuggestJoinFolder(_root, "Grace", ""));

        var second = first + " (2)";
        Directory.CreateDirectory(Path.Combine(second, "sub"));
        Assert.AreEqual(first + " (3)", OnboardingFolders.SuggestJoinFolder(_root, "Grace", ""));
    }

    [TestMethod]
    public void SuggestJoinFolder_reuses_an_empty_existing_folder()
    {
        var first = Path.Combine(_root, "Church Presenter - Grace");
        Directory.CreateDirectory(first);
        Assert.AreEqual(first, OnboardingFolders.SuggestJoinFolder(_root, "Grace", ""));
    }

    [TestMethod]
    [DataRow("", "Cloud workspace")]
    [DataRow("   ", "Cloud workspace")]
    [DataRow("a/b:c", "abc")]
    [DataRow("Grace?*", "Grace")]
    public void SuggestJoinFolder_cleans_the_name(string name, string expected)
    {
        var result = OnboardingFolders.SuggestJoinFolder(_root, name, "");
        Assert.AreEqual(Path.Combine(_root, "Church Presenter - " + expected), result);
    }

    [TestMethod(DisplayName = "I137: the suggestion is never inside the active root")]
    public void SuggestJoinFolder_is_never_inside_the_active_root()
    {
        var active = Path.Combine(_root, "Library");
        Directory.CreateDirectory(active);

        var result = OnboardingFolders.SuggestJoinFolder(Path.Combine(active, "Docs"), "Grace", active);

        Assert.IsFalse(OnboardingFolders.OverlapsAny(result, [active]));
    }

    [TestMethod]
    public void SuggestJoinFolder_throws_for_a_relative_documents_folder_and_null_arguments()
    {
        Assert.ThrowsExactly<ArgumentException>(() => OnboardingFolders.SuggestJoinFolder("docs", "Grace", ""));
        Assert.ThrowsExactly<ArgumentNullException>(() => OnboardingFolders.SuggestJoinFolder(null!, "Grace", ""));
    }

    [TestMethod]
    [DataRow(@"C:\Library", true)]
    [DataRow(@"C:\Library\", true)]
    [DataRow("", false)]
    [DataRow("   ", false)]
    [DataRow(@"Library\Sub", false)]
    [DataRow(@"C:\Lib*rary", false)]
    [DataRow(@"C:\Lib|rary", false)]
    public void IsValidRootedPath_checks_form(string path, bool expected)
    {
        Assert.AreEqual(expected, OnboardingFolders.IsValidRootedPath(path));
    }

    [TestMethod]
    public void IsEmptyOrMissing_is_true_for_missing_and_empty_folders()
    {
        Assert.IsTrue(OnboardingFolders.IsEmptyOrMissing(Path.Combine(_root, "missing")));
        Assert.IsTrue(OnboardingFolders.IsEmptyOrMissing(_root));
    }

    [TestMethod]
    public void IsEmptyOrMissing_is_false_with_a_file_or_a_folder_inside()
    {
        var withFile = Path.Combine(_root, "f");
        Directory.CreateDirectory(withFile);
        File.WriteAllText(Path.Combine(withFile, "a.txt"), "x");
        var withFolder = Path.Combine(_root, "d");
        Directory.CreateDirectory(Path.Combine(withFolder, "sub"));

        Assert.IsFalse(OnboardingFolders.IsEmptyOrMissing(withFile));
        Assert.IsFalse(OnboardingFolders.IsEmptyOrMissing(withFolder));
    }

    [TestMethod]
    public void IsEmptyOrMissing_is_false_for_invalid_paths_and_files()
    {
        var file = Path.Combine(_root, "file.txt");
        File.WriteAllText(file, "x");

        Assert.IsFalse(OnboardingFolders.IsEmptyOrMissing("relative"));
        Assert.IsFalse(OnboardingFolders.IsEmptyOrMissing(""));
        Assert.IsFalse(OnboardingFolders.IsEmptyOrMissing(file));
    }

    [TestMethod(DisplayName = "I137: equal, nested, and containing paths overlap; siblings do not")]
    [DataRow(@"C:\Lib", @"C:\Lib", true)]
    [DataRow(@"c:\lib\", @"C:\LIB", true)]
    [DataRow(@"C:\Lib\Sub", @"C:\Lib", true)]
    [DataRow(@"C:\Lib", @"C:\Lib\Sub", true)]
    [DataRow(@"C:\Library", @"C:\Lib", false)]
    [DataRow(@"D:\Lib", @"C:\Lib", false)]
    public void OverlapsAny_compares_full_paths(string path, string known, bool expected)
    {
        Assert.AreEqual(expected, OnboardingFolders.OverlapsAny(path, [@"E:\Other", known]));
    }

    [TestMethod]
    public void OverlapsAny_ignores_blank_roots_and_blank_path()
    {
        Assert.IsFalse(OnboardingFolders.OverlapsAny(@"C:\Lib", ["", "  "]));
        Assert.IsFalse(OnboardingFolders.OverlapsAny("", [@"C:\Lib"]));
        Assert.ThrowsExactly<ArgumentNullException>(() => OnboardingFolders.OverlapsAny(@"C:\Lib", null!));
    }
}
