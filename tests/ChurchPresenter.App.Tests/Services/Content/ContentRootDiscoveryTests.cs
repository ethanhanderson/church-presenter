using ChurchPresenter.Services.Content;

using FluentAssertions;

namespace ChurchPresenter.App.Tests.Services.Content;

public sealed class ContentRootDiscoveryTests
{
    [Fact]
    public void AC_CNT_015_SelectContentRoot_PrefersPopulatedProfileDocumentsOverEmptyKnownFolder()
    {
        string temp = Path.Combine(Path.GetTempPath(), "church-presenter-content-root-" + Guid.NewGuid().ToString("N"));
        string knownFolder = Path.Combine(temp, "OneDrive", "Documents", ContentRootDiscovery.ContentRootFolderName);
        string profileDocuments = Path.Combine(temp, "Profile", "Documents", ContentRootDiscovery.ContentRootFolderName);
        try
        {
            WriteIndex(Path.Combine(knownFolder, "Libraries", "Index.json"), entryCount: 0);
            WriteIndex(Path.Combine(knownFolder, "Playlists", "Index.json"), entryCount: 0);
            WriteIndex(Path.Combine(profileDocuments, "Libraries", "Index.json"), entryCount: 1);
            WriteIndex(Path.Combine(profileDocuments, "Playlists", "Index.json"), entryCount: 1);

            string selected = ContentRootDiscovery.SelectContentRoot(
                [knownFolder, profileDocuments],
                knownFolder);

            selected.Should().Be(Path.GetFullPath(profileDocuments));
            ContentRootDiscovery.ScoreContentRoot(knownFolder).Should().Be(0);
            ContentRootDiscovery.ScoreContentRoot(profileDocuments).Should().Be(2);
        }
        finally
        {
            if (Directory.Exists(temp))
                Directory.Delete(temp, recursive: true);
        }
    }

    [Fact]
    public void SelectContentRoot_KeepsDefaultWhenBothEmpty()
    {
        string temp = Path.Combine(Path.GetTempPath(), "church-presenter-content-root-" + Guid.NewGuid().ToString("N"));
        string knownFolder = Path.Combine(temp, "OneDrive", ContentRootDiscovery.ContentRootFolderName);
        string profileDocuments = Path.Combine(temp, "Profile", ContentRootDiscovery.ContentRootFolderName);
        try
        {
            Directory.CreateDirectory(knownFolder);
            Directory.CreateDirectory(profileDocuments);

            string selected = ContentRootDiscovery.SelectContentRoot(
                [knownFolder, profileDocuments],
                knownFolder);

            selected.Should().Be(Path.GetFullPath(knownFolder));
        }
        finally
        {
            if (Directory.Exists(temp))
                Directory.Delete(temp, recursive: true);
        }
    }

    [Fact]
    public void CountIndexEntries_ReturnsZeroForMissingOrInvalidJson()
    {
        ContentRootDiscovery.CountIndexEntries(Path.Combine(Path.GetTempPath(), "missing-index.json"))
            .Should().Be(0);

        string invalid = Path.Combine(Path.GetTempPath(), "invalid-index-" + Guid.NewGuid().ToString("N") + ".json");
        File.WriteAllText(invalid, "{ not json");
        try
        {
            ContentRootDiscovery.CountIndexEntries(invalid).Should().Be(0);
        }
        finally
        {
            File.Delete(invalid);
        }
    }

    private static void WriteIndex(string path, int entryCount)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var entries = string.Join(
            ",",
            Enumerable.Range(0, entryCount).Select(i => $"{{\"id\":\"lib-{i}\",\"name\":\"Lib {i}\"}}"));
        File.WriteAllText(path, $"{{\"schemaVersion\":1,\"entries\":[{entries}]}}");
    }
}
