using ChurchPresenter.Cloud.Model;

namespace ChurchPresenter.App.Tests.Cloud;

[TestClass]
public sealed class SyncItemKeyTests
{
    [TestMethod(DisplayName = "I139 a file in a presentation folder maps to the folder")]
    [DataRow("Presentations/Sunday/slides.json", "Presentations/Sunday")]
    [DataRow("Presentations/Sunday/manifest.json", "Presentations/Sunday")]
    [DataRow("presentations/Sunday/deep/er/x.png", "presentations/Sunday")]
    [DataRow("PRESENTATIONS/Sunday/a", "PRESENTATIONS/Sunday")]
    public void For_maps_folder_files_to_the_folder(string path, string expected) =>
        Assert.AreEqual(new SyncItemKey(expected), SyncItemKey.For(SyncPath.Parse(path)));

    [TestMethod(DisplayName = "I139 a Presentations entry with no deeper segment is its own item")]
    [DataRow("Presentations/loose.json")]
    [DataRow("presentations/other")]
    [DataRow("Presentations")]
    public void For_maps_shallow_presentations_entries_to_themselves(string path) =>
        Assert.AreEqual(new SyncItemKey(path), SyncItemKey.For(SyncPath.Parse(path)));

    [TestMethod(DisplayName = "I139 any other path is its own item")]
    [DataRow("Media/a/b.png")]
    [DataRow("Themes/x.json")]
    [DataRow("PresentationsX/a/b")]
    [DataRow("Other/Presentations/a/b")]
    public void For_maps_other_paths_to_themselves(string path) =>
        Assert.AreEqual(new SyncItemKey(path), SyncItemKey.For(SyncPath.Parse(path)));

    [TestMethod(DisplayName = "I139 two files of one folder share an item, case-insensitively")]
    public void Siblings_share_one_key()
    {
        var a = SyncItemKey.For(SyncPath.Parse("Presentations/Sunday/slides.json"));
        var b = SyncItemKey.For(SyncPath.Parse("presentations/SUNDAY/arrangement.json"));

        Assert.AreEqual(a, b);
        Assert.AreEqual(a.GetHashCode(), b.GetHashCode());
    }

    [TestMethod(DisplayName = "I139 For rejects default")]
    public void For_rejects_default() =>
        Assert.ThrowsExactly<ArgumentException>(() => SyncItemKey.For(default));
}
