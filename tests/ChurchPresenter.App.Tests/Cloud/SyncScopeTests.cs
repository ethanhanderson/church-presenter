using ChurchPresenter.Cloud.Model;
using ChurchPresenter.Cloud.Sync;

namespace ChurchPresenter.App.Tests.Cloud;

[TestClass]
public sealed class SyncScopeTests
{
    [TestMethod(DisplayName = "I134 ordinary content files sync")]
    [DataRow("Presentations/Sunday/slides.json")]
    [DataRow("Media/photo.png")]
    [DataRow("Themes/Default.json")]
    [DataRow("notes.txt")]
    [DataRow("Machine/x.json")]
    public void Content_files_sync(string path) => Assert.IsTrue(SyncScope.IsSynced(SyncPath.Parse(path)));

    [TestMethod(DisplayName = "I134 temp names at any depth do not sync")]
    [DataRow("a.tmp")]
    [DataRow("Presentations/Sunday/slides.json.TMP")]
    [DataRow("~lock.json")]
    [DataRow("Media/sub/~photo.png")]
    public void Temp_names_do_not_sync(string path) => Assert.IsFalse(SyncScope.IsSynced(SyncPath.Parse(path)));

    [TestMethod(DisplayName = "I134 a cloud online-only placeholder does not sync")]
    [DataRow("Media/.photo.png.icloud")]
    [DataRow(".a.ICLOUD")]
    public void Placeholders_do_not_sync(string path) => Assert.IsFalse(SyncScope.IsSynced(SyncPath.Parse(path)));

    [TestMethod(DisplayName = "I134 names that only resemble temp or placeholder names sync")]
    [DataRow("tmp")]
    [DataRow("a.tmpl")]
    [DataRow("a~b.json")]
    [DataRow("x.icloud")]
    public void Lookalikes_sync(string path) => Assert.IsTrue(SyncScope.IsSynced(SyncPath.Parse(path)));

    [TestMethod(DisplayName = "I134 default does not sync")]
    public void Default_does_not_sync() => Assert.IsFalse(SyncScope.IsSynced(default));
}
