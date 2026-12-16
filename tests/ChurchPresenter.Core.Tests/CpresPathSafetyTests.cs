using ChurchPresenter.Core.Cpres;

namespace ChurchPresenter.Core.Tests;

/// <summary>
/// I64 (zip-slip). Spec cpres REQ-012, AC-004; file-access SEC-FIL-001. HIGH PRIORITY gaps are skipped with C300.
/// </summary>
[TestClass]
public sealed class CpresPathSafetyTests
{
    [TestMethod]
    public void I64_folder_reader_refuses_a_media_path_outside_the_folder()
    {
        var root = CpresTestFiles.NewTempDirectory();
        var folder = Path.Combine(root, "Song");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(root, "secret.txt"), "x");

        var act = () => CpresFolderReader.ReadMediaFromFolder(folder, "../secret.txt");

        Assert.Throws<CpresException>(act);
    }

    [TestMethod]
    [Ignore("Gap C300: CpresStorage.UnpackArchiveToFolder writes inventory paths without a root check (zip-slip).")]
    public void REQ_012_unpack_rejects_an_inventory_path_that_escapes_the_folder()
    {
        var root = CpresTestFiles.NewTempDirectory();
        var manifest = """{"formatVersion":"1.0.0","presentationId":"pid","bundleMode":"bundle","media":[{"id":"m","path":"../escape.bin"}],"fonts":[]}""";
        var entries = CpresTestFiles.RequiredEntries(manifest);
        entries["../escape.bin"] = "payload";
        var archive = CpresTestFiles.WriteRawArchive(root, "evil.cpres", entries);
        var target = Path.Combine(root, "Presentations", "Evil");

        var act = () => CpresStorage.UnpackArchiveToFolder(archive, target);

        Assert.Throws<CpresException>(act);
        Assert.IsFalse(File.Exists(Path.Combine(root, "Presentations", "escape.bin")));
    }

    [TestMethod]
    [Ignore("Gap C300: CpresBundleReader.Open accepts theme entry names with '..' segments.")]
    public void REQ_012_reader_rejects_a_traversal_entry_name()
    {
        var root = CpresTestFiles.NewTempDirectory();
        var entries = CpresTestFiles.RequiredEntries();
        entries["themes/../../evil.json"] = "{}";
        var archive = CpresTestFiles.WriteRawArchive(root, "evil.cpres", entries);

        var act = () => CpresBundleReader.Open(archive);

        Assert.Throws<CpresException>(act);
    }

    [TestMethod]
    [Ignore("Gap C300: CpresFolderWriter.WriteBinary combines BundlePath with the folder without a root check.")]
    public void REQ_012_folder_writer_never_writes_outside_the_presentation_folder()
    {
        var root = CpresTestFiles.NewTempDirectory();
        var source = Path.Combine(root, "clip.bin");
        File.WriteAllText(source, "bytes");
        var media = new[] { new MediaFileRef { Id = "m", SourcePath = source, BundlePath = "../../outside.bin" } };

        var act = () => CpresFolderWriter.Save(Path.Combine(root, "Presentations", "Song"), CpresTestFiles.State(media: media));

        Assert.Throws<CpresException>(act);
        Assert.IsFalse(File.Exists(Path.Combine(root, "outside.bin")));
    }

    [TestMethod]
    [Ignore("Gap C300: CpresPathGuard is a skeleton stub.")]
    [DataRow("../x.png")]
    [DataRow("media/../../x.png")]
    [DataRow("/abs.png")]
    [DataRow("C:/Windows/x.png")]
    [DataRow("media\\x.png")]
    [DataRow("")]
    public void REQ_012_path_guard_rejects_hostile_entry_paths(string path)
    {
        var act = () => CpresPathGuard.NormalizeEntryPath(path);
        Assert.Throws<CpresException>(act);
    }
}
