using System.Text.Json.Nodes;

using ChurchPresenter.Cloud.Model;
using ChurchPresenter.Cloud.Sync;

namespace ChurchPresenter.App.Tests.Cloud.Sync;

[TestClass]
public sealed class ConflictCopyWriterTests
{
    private static readonly DateTimeOffset At = new(2026, 11, 14, 9, 5, 0, TimeSpan.Zero);
    private const string Suffix = "(conflict, Front Desk, 2026-11-14 09-05)";

    private string _root = null!;

    [TestInitialize]
    public void Setup()
    {
        _root = Path.Combine(Path.GetTempPath(), "cp-conflict-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
    }

    [TestCleanup]
    public void Cleanup() => Directory.Delete(_root, recursive: true);

    private string Full(string relative) => Path.Combine(_root, relative.Replace('/', Path.DirectorySeparatorChar));

    private void Write(string relative, string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Full(relative))!);
        File.WriteAllText(Full(relative), content);
    }

    private Task<SyncPath> CopyAsync(string item, string device = "Front Desk") =>
        new ConflictCopyWriter().WriteConflictCopyAsync(_root, new SyncItemKey(item), device, At);

    [TestMethod]
    public async Task A_presentation_folder_is_copied_with_a_new_id_and_title_and_the_original_is_untouched()
    {
        const string original = "{\"formatVersion\":1,\"presentationId\":\"abc\",\"title\":\"Amazing Grace\"}";
        Write("Presentations/Amazing Grace/manifest.json", original);
        Write("Presentations/Amazing Grace/slides.json", "[1]");
        Write("Presentations/Amazing Grace/assets/bg.png", "png");

        var copy = await CopyAsync("Presentations/Amazing Grace");

        Assert.AreEqual($"Presentations/Amazing Grace {Suffix}", copy.Value);
        Assert.AreEqual("[1]", File.ReadAllText(Full(copy.Value + "/slides.json")));
        Assert.AreEqual("png", File.ReadAllText(Full(copy.Value + "/assets/bg.png")));
        var manifest = JsonNode.Parse(File.ReadAllText(Full(copy.Value + "/manifest.json")))!;
        Assert.AreNotEqual("abc", (string?)manifest["presentationId"]);
        Assert.AreEqual(32, ((string?)manifest["presentationId"])!.Length);
        Assert.AreEqual($"Amazing Grace {Suffix}", (string?)manifest["title"]);
        Assert.AreEqual(1, (int?)manifest["formatVersion"]);
        Assert.AreEqual(original, File.ReadAllText(Full("Presentations/Amazing Grace/manifest.json")));
    }

    [TestMethod]
    public async Task A_presentation_without_a_title_uses_the_folder_name()
    {
        Write("Presentations/Untitled/manifest.json", "{\"presentationId\":\"abc\"}");

        var copy = await CopyAsync("Presentations/Untitled");

        var manifest = JsonNode.Parse(File.ReadAllText(Full(copy.Value + "/manifest.json")))!;
        Assert.AreEqual($"Untitled {Suffix}", (string?)manifest["title"]);
    }

    [TestMethod]
    public async Task A_name_collision_adds_a_number_for_folders()
    {
        Write("Presentations/Song/manifest.json", "{\"presentationId\":\"a\",\"title\":\"Song\"}");

        var first = await CopyAsync("Presentations/Song");
        var second = await CopyAsync("Presentations/Song");
        var third = await CopyAsync("Presentations/Song");

        Assert.AreEqual($"Presentations/Song {Suffix}", first.Value);
        Assert.AreEqual($"Presentations/Song {Suffix} 2", second.Value);
        Assert.AreEqual($"Presentations/Song {Suffix} 3", third.Value);
    }

    [TestMethod]
    public async Task A_plain_file_is_copied_next_to_the_original_keeping_the_extension()
    {
        Write("Themes/Dark.json", "theme");

        var copy = await CopyAsync("Themes/Dark.json");

        Assert.AreEqual($"Themes/Dark {Suffix}.json", copy.Value);
        Assert.AreEqual("theme", File.ReadAllText(Full(copy.Value)));
        Assert.AreEqual("theme", File.ReadAllText(Full("Themes/Dark.json")));
    }

    [TestMethod]
    public async Task A_name_collision_adds_a_number_for_files_and_never_overwrites()
    {
        Write("Themes/Dark.json", "theme");
        Write($"Themes/Dark {Suffix}.json", "keep me");

        var copy = await CopyAsync("Themes/Dark.json");

        Assert.AreEqual($"Themes/Dark {Suffix} 2.json", copy.Value);
        Assert.AreEqual("keep me", File.ReadAllText(Full($"Themes/Dark {Suffix}.json")));
    }

    [TestMethod]
    public async Task The_device_name_is_sanitized_for_file_names()
    {
        Write("a.json", "x");

        var copy = await CopyAsync("a.json", "PC:1/<main>.");

        Assert.AreEqual("a (conflict, PC_1__main_, 2026-11-14 09-05).json", copy.Value);
    }

    [TestMethod]
    public async Task A_conflict_copy_is_scanned_as_a_normal_synced_item_and_leaves_no_staging_behind()
    {
        Write("Presentations/Song/manifest.json", "{\"presentationId\":\"a\"}");

        var copy = await CopyAsync("Presentations/Song");

        var scanned = await new LocalSnapshotScanner().ScanAsync(_root);
        Assert.IsTrue(scanned.ContainsKey(SyncPath.Parse(copy.Value + "/manifest.json")));
        Assert.IsEmpty(Directory.GetFileSystemEntries(Full(".cloud-trash")));
    }

    [TestMethod]
    public async Task A_missing_item_throws_and_a_path_outside_the_root_is_rejected()
    {
        await Assert.ThrowsAsync<FileNotFoundException>(() => CopyAsync("Themes/Missing.json"));
        await Assert.ThrowsAsync<ArgumentException>(() => CopyAsync("../escape.json"));
    }
}
