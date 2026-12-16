using ChurchPresenter.Services.Content;

namespace ChurchPresenter.App.Tests.Services.Content;

[TestClass]
public sealed class FolderRepositorySyncServiceTests
{
    private readonly FolderRepositorySyncService _sync = new();

    [TestMethod]
    public void AC_ADM_012_Preview_BlocksWhenMailboxIsContentRoot()
    {
        string root = Path.Combine(Path.GetTempPath(), "church-presenter-mailbox-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            FolderRepositoryPreview preview = _sync.Preview(new FolderRepositoryCopyRequest(
                root,
                root,
                FolderRepositoryDirection.CopyIntoLibrary,
                [FolderRepositoryCategory.Libraries],
                ReplaceFiles: false));

            Assert.IsTrue(preview.IsBlocked);
            Assert.Contains("library", preview.BlockReason!);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [TestMethod]
    public void Preview_AddsAndReplacesWithoutDeletingWhenReplaceIsOff()
    {
        string temp = Path.Combine(Path.GetTempPath(), "church-presenter-copy-" + Guid.NewGuid().ToString("N"));
        string mailbox = Path.Combine(temp, "usb");
        string library = Path.Combine(temp, "library");
        try
        {
            Write(Path.Combine(mailbox, "Libraries", "Songs", "library.json"), "mailbox");
            Write(Path.Combine(mailbox, "Presentations", "song1.cpres"), "doc");
            Write(Path.Combine(library, "Libraries", "Songs", "library.json"), "library");
            Write(Path.Combine(library, "Libraries", "Kids", "library.json"), "keep");

            FolderRepositoryPreview preview = _sync.Preview(new FolderRepositoryCopyRequest(
                mailbox,
                library,
                FolderRepositoryDirection.CopyIntoLibrary,
                [FolderRepositoryCategory.Libraries],
                ReplaceFiles: false));

            Assert.IsFalse(preview.IsBlocked);
            Assert.Contains(a => a.Op == "Replace" && a.RelativePath.Contains("Songs"), preview.Actions);
            Assert.Contains(a => a.Op == "Add" && a.RelativePath.Contains("song1.cpres"), preview.Actions);
            Assert.DoesNotContain(a => a.Op == "Delete", preview.Actions);
            Assert.AreEqual(0, preview.DeleteCount);
        }
        finally
        {
            if (Directory.Exists(temp))
                Directory.Delete(temp, recursive: true);
        }
    }

    [TestMethod]
    public void AC_ADM_010_Execute_ReplaceDeletesDestinationOnlyFilesWhenConfirmed()
    {
        string temp = Path.Combine(Path.GetTempPath(), "church-presenter-replace-" + Guid.NewGuid().ToString("N"));
        string mailbox = Path.Combine(temp, "usb");
        string library = Path.Combine(temp, "library");
        try
        {
            Write(Path.Combine(mailbox, "Playlists", "Sunday", "playlist.json"), "usb");
            Write(Path.Combine(library, "Playlists", "Sunday", "playlist.json"), "old");
            Write(Path.Combine(library, "Playlists", "Kids", "playlist.json"), "unique");

            FolderRepositoryPreview preview = _sync.Preview(new FolderRepositoryCopyRequest(
                mailbox,
                library,
                FolderRepositoryDirection.CopyIntoLibrary,
                [FolderRepositoryCategory.Playlists],
                ReplaceFiles: true));
            Assert.AreEqual(1, preview.DeleteCount);
            Assert.Contains(a => a.Op == "Delete" && a.RequiresConfirm, preview.Actions);

            FolderRepositoryPreview executed = _sync.Execute(new FolderRepositoryCopyRequest(
                mailbox,
                library,
                FolderRepositoryDirection.CopyIntoLibrary,
                [FolderRepositoryCategory.Playlists],
                ReplaceFiles: true));

            Assert.IsFalse(executed.IsBlocked);
            Assert.AreEqual("usb", File.ReadAllText(Path.Combine(library, "Playlists", "Sunday", "playlist.json")));
            Assert.IsFalse(File.Exists(Path.Combine(library, "Playlists", "Kids", "playlist.json")));
        }
        finally
        {
            if (Directory.Exists(temp))
                Directory.Delete(temp, recursive: true);
        }
    }

    [TestMethod]
    public void Execute_CopyFromLibraryWritesMailbox()
    {
        string temp = Path.Combine(Path.GetTempPath(), "church-presenter-from-" + Guid.NewGuid().ToString("N"));
        string mailbox = Path.Combine(temp, "usb");
        string library = Path.Combine(temp, "library");
        try
        {
            Directory.CreateDirectory(mailbox);
            Write(Path.Combine(library, "Themes", "Index.json"), "{\"entries\":[]}");

            FolderRepositoryPreview executed = _sync.Execute(new FolderRepositoryCopyRequest(
                mailbox,
                library,
                FolderRepositoryDirection.CopyFromLibrary,
                [FolderRepositoryCategory.Themes],
                ReplaceFiles: false));

            Assert.IsFalse(executed.IsBlocked);
            Assert.Contains("entries", File.ReadAllText(Path.Combine(mailbox, "Themes", "Index.json")));
        }
        finally
        {
            if (Directory.Exists(temp))
                Directory.Delete(temp, recursive: true);
        }
    }

    private static void Write(string path, string contents)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, contents);
    }
}
