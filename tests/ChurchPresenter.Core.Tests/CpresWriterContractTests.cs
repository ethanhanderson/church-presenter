using System.IO.Compression;

using ChurchPresenter.Core.Cpres;

namespace ChurchPresenter.Core.Tests;

/// <summary>
/// Writer and reader contracts of the daily store and the <c>.cpres</c> archive: I63 (atomic writes), I67 (write visible to the
/// next read), encoding, format version, inventory. Spec cpres REQ-001, REQ-002, REQ-005, REQ-011, §1, §9.
/// </summary>
[TestClass]
public sealed class CpresWriterContractTests
{
    [TestMethod]
    public void REQ_011_failed_bundle_save_leaves_the_destination_byte_identical_and_no_temp()
    {
        var dir = CpresTestFiles.NewTempDirectory();
        var path = Path.Combine(dir, "song.cpres");
        CpresBundleWriter.Save(path, CpresTestFiles.State());
        var before = File.ReadAllBytes(path);
        var media = new[] { new MediaFileRef { Id = "m", SourcePath = CpresStoragePaths.BundlePrefix + "media/missing.bin", BundlePath = "media/missing.bin" } };

        var act = () => CpresBundleWriter.Save(path, CpresTestFiles.State(media: media));

        Assert.Throws<CpresException>(act);
        Assert.AreSequenceEqual(before, File.ReadAllBytes(path));
        Assert.IsEmpty(Directory.EnumerateFiles(dir, "*.tmp"));
    }

    [TestMethod]
    public void REQ_011_failed_folder_save_leaves_the_old_folder_and_no_saving_folder()
    {
        var dir = CpresTestFiles.NewTempDirectory();
        var folder = Path.Combine(dir, "Song");
        CpresFolderWriter.Save(folder, CpresTestFiles.State());
        var before = File.ReadAllText(CpresStoragePaths.GetManifestPath(folder));
        var media = new[] { new MediaFileRef { Id = "m", SourcePath = CpresStoragePaths.FolderPrefix + "media/missing.bin", BundlePath = "media/missing.bin" } };

        var act = () => CpresFolderWriter.Save(folder, CpresTestFiles.State(manifest: """{"formatVersion":"1.0.0","presentationId":"changed"}""", media: media));

        Assert.Throws<CpresException>(act);
        Assert.AreEqual(before, File.ReadAllText(CpresStoragePaths.GetManifestPath(folder)));
        Assert.IsEmpty(Directory.EnumerateDirectories(dir, "*.saving"));
    }

    // A read-only file used to stop the old folder's recursive delete halfway: the writable files (here the theme) were already
    // gone, so a failed save destroyed part of the presentation (C303).
    [TestMethod]
    public void I63_a_folder_save_over_a_read_only_file_fails_and_keeps_every_old_file()
    {
        var dir = CpresTestFiles.NewTempDirectory();
        var folder = Path.Combine(dir, "Song");
        var theme = new[] { new ThemeFileEntry { FileName = "themes/scripture.json", Content = """{"id":"scripture"}""" } };
        CpresFolderWriter.Save(folder, CpresTestFiles.State(themes: theme));
        var before = Snapshot(folder);
        var arrangement = CpresStoragePaths.GetArrangementPath(folder);
        File.SetAttributes(arrangement, FileAttributes.ReadOnly);
        try
        {
            var act = () => CpresFolderWriter.Save(folder, CpresTestFiles.State(manifest: """{"formatVersion":"1.0.0","presentationId":"changed"}"""));

            Assert.Throws<UnauthorizedAccessException>(act);
            CollectionAssert.AreEquivalent(before.Keys.ToList(), Snapshot(folder).Keys.ToList());
            foreach (var (path, bytes) in Snapshot(folder))
                Assert.AreSequenceEqual(before[path], bytes);
            Assert.IsEmpty(Directory.EnumerateDirectories(dir, ".*"));
        }
        finally
        {
            File.SetAttributes(arrangement, FileAttributes.Normal);
        }
    }

    [TestMethod]
    public void C303_a_folder_save_leaves_no_backup_or_saving_folder_beside_the_presentation()
    {
        var dir = CpresTestFiles.NewTempDirectory();
        var folder = Path.Combine(dir, "Song");
        CpresFolderWriter.Save(folder, CpresTestFiles.State());

        CpresFolderWriter.Save(folder, CpresTestFiles.State(manifest: """{"formatVersion":"1.0.0","presentationId":"second"}"""));

        Assert.AreEqual(1, Directory.EnumerateDirectories(dir).Count());
        StringAssert.Contains(File.ReadAllText(CpresStoragePaths.GetManifestPath(folder)), "second");
    }

    private static Dictionary<string, byte[]> Snapshot(string folder) =>
        Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
            .ToDictionary(path => Path.GetRelativePath(folder, path), File.ReadAllBytes);

    [TestMethod]
    public void I67_a_folder_save_is_visible_to_the_next_open_and_a_second_save_replaces_it()
    {
        var folder = Path.Combine(CpresTestFiles.NewTempDirectory(), "Song");
        CpresStorage.Save(folder, CpresTestFiles.State());
        var second = """{"formatVersion":"1.0.0","presentationId":"pid","title":"Second"}""";

        CpresStorage.Save(folder, CpresTestFiles.State(manifest: second));

        Assert.AreEqual(second, CpresStorage.Open(folder).ManifestJson.TrimStart('﻿'));
    }

    [TestMethod]
    public void R_9_empty_document_round_trips_through_folder_and_archive()
    {
        var dir = CpresTestFiles.NewTempDirectory();
        var archive = Path.Combine(dir, "empty.cpres");
        CpresStorage.Save(archive, CpresTestFiles.State());
        var folder = Path.Combine(dir, "Empty");

        CpresStorage.UnpackArchiveToFolder(archive, folder);

        var parsed = CpresStorage.Open(folder);
        Assert.AreEqual("[]", parsed.SlidesJson.TrimStart('﻿'));
        Assert.Contains("\"order\":[]", parsed.ArrangementJson);
    }

    [TestMethod]
    public void R_1_archive_entries_use_forward_slashes_and_json_has_no_bom()
    {
        var dir = CpresTestFiles.NewTempDirectory();
        var source = Path.Combine(dir, "clip.bin");
        File.WriteAllText(source, "bytes");
        var path = Path.Combine(dir, "song.cpres");
        var media = new[] { new MediaFileRef { Id = "m", SourcePath = source, BundlePath = "media\\clip.bin" } };

        CpresBundleWriter.Save(path, CpresTestFiles.State(media: media));

        using var zip = ZipFile.OpenRead(path);
        Assert.IsNotEmpty(zip.Entries.Select(e => e.FullName));
        Assert.IsTrue(zip.Entries.Select(e => e.FullName).All(n => !n.Contains('\\')));
        using var manifest = zip.GetEntry("manifest.json")!.Open();
        Assert.AreNotEqual(0xEF, manifest.ReadByte(), "zip JSON entries are UTF-8 without BOM");
    }

    [TestMethod]
    [Ignore("Gap C308: CpresFolderWriter writes daily-store JSON with a UTF-8 BOM (File.WriteAllText with Encoding.UTF8).")]
    public void R_1_daily_store_json_has_no_bom()
    {
        var folder = Path.Combine(CpresTestFiles.NewTempDirectory(), "Song");
        CpresFolderWriter.Save(folder, CpresTestFiles.State());

        Assert.AreNotSequenceEqual(new byte[] { 0xEF, 0xBB, 0xBF }, File.ReadAllBytes(CpresStoragePaths.GetManifestPath(folder)).Take(3));
    }

    [TestMethod]
    [Ignore("Gap C305: readers check formatVersion presence only; no semver major check.")]
    public void REQ_002_reader_rejects_an_unsupported_major_version()
    {
        var dir = CpresTestFiles.NewTempDirectory();
        var archive = CpresTestFiles.WriteRawArchive(dir, "v2.cpres", CpresTestFiles.RequiredEntries("""{"formatVersion":"2.0.0","presentationId":"pid"}"""));

        var act = () => CpresBundleReader.Open(archive);

        Assert.Throws<CpresException>(act);
    }

    [TestMethod]
    [Ignore("Gap C305: CpresFormatVersion.IsSupported is a skeleton stub.")]
    public void REQ_002_format_version_accepts_any_v1_minor_and_patch()
    {
        Assert.IsTrue(CpresFormatVersion.IsSupported("1.0.0"));
        Assert.IsTrue(CpresFormatVersion.IsSupported("1.3.7"));
        Assert.IsFalse(CpresFormatVersion.IsSupported("2.0.0"));
        Assert.IsFalse(CpresFormatVersion.IsSupported("1.0"));
        Assert.IsFalse(CpresFormatVersion.IsSupported(null));
    }

    [TestMethod]
    [Ignore("Gap C306: an empty presentationId passes ValidateManifest.")]
    public void REQ_003_reader_rejects_an_empty_presentation_id()
    {
        var dir = CpresTestFiles.NewTempDirectory();
        var archive = CpresTestFiles.WriteRawArchive(dir, "noid.cpres", CpresTestFiles.RequiredEntries("""{"formatVersion":"1.0.0","presentationId":""}"""));

        var act = () => CpresBundleReader.Open(archive);

        Assert.Throws<CpresException>(act);
    }

    [TestMethod]
    [Ignore("Gap C307: the bundle reader never checks the inventory against the entries.")]
    public void REQ_005_bundle_mode_missing_media_entry_fails_open()
    {
        var dir = CpresTestFiles.NewTempDirectory();
        var manifest = """{"formatVersion":"1.0.0","presentationId":"pid","bundleMode":"bundle","media":[{"id":"m","path":"media/bg.mp4"}]}""";
        var archive = CpresTestFiles.WriteRawArchive(dir, "broken.cpres", CpresTestFiles.RequiredEntries(manifest));

        var act = () => CpresBundleReader.Open(archive);

        Assert.Throws<CpresException>(act);
    }

    [TestMethod]
    [Ignore("Gap C307: CpresBundleWriter writes a 0-byte entry when a media source does not resolve.")]
    public void REQ_005_writer_fails_instead_of_writing_an_empty_entry_for_a_missing_source()
    {
        var dir = CpresTestFiles.NewTempDirectory();
        var media = new[] { new MediaFileRef { Id = "m", SourcePath = Path.Combine(dir, "nope.mp4"), BundlePath = "media/nope.mp4" } };

        var act = () => CpresBundleWriter.Save(Path.Combine(dir, "song.cpres"), CpresTestFiles.State(media: media));

        Assert.Throws<CpresException>(act);
    }
}
