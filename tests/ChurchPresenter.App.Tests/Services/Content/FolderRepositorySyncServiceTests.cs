using ChurchPresenter.Services.Content;

using FluentAssertions;

namespace ChurchPresenter.App.Tests.Services.Content;

public sealed class FolderRepositorySyncServiceTests
{
    private readonly FolderRepositorySyncService _sync = new();

    [Fact]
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

            preview.IsBlocked.Should().BeTrue();
            preview.BlockReason.Should().Contain("library");
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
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

            preview.IsBlocked.Should().BeFalse();
            preview.Actions.Should().Contain(a => a.Op == "Replace" && a.RelativePath.Contains("Songs"));
            preview.Actions.Should().Contain(a => a.Op == "Add" && a.RelativePath.Contains("song1.cpres"));
            preview.Actions.Should().NotContain(a => a.Op == "Delete");
            preview.DeleteCount.Should().Be(0);
        }
        finally
        {
            if (Directory.Exists(temp))
                Directory.Delete(temp, recursive: true);
        }
    }

    [Fact]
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
            preview.DeleteCount.Should().Be(1);
            preview.Actions.Should().Contain(a => a.Op == "Delete" && a.RequiresConfirm);

            FolderRepositoryPreview executed = _sync.Execute(new FolderRepositoryCopyRequest(
                mailbox,
                library,
                FolderRepositoryDirection.CopyIntoLibrary,
                [FolderRepositoryCategory.Playlists],
                ReplaceFiles: true));

            executed.IsBlocked.Should().BeFalse();
            File.ReadAllText(Path.Combine(library, "Playlists", "Sunday", "playlist.json")).Should().Be("usb");
            File.Exists(Path.Combine(library, "Playlists", "Kids", "playlist.json")).Should().BeFalse();
        }
        finally
        {
            if (Directory.Exists(temp))
                Directory.Delete(temp, recursive: true);
        }
    }

    [Fact]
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

            executed.IsBlocked.Should().BeFalse();
            File.ReadAllText(Path.Combine(mailbox, "Themes", "Index.json")).Should().Contain("entries");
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
