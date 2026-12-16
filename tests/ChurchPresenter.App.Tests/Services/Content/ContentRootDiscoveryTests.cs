using ChurchPresenter.Services.Content;

namespace ChurchPresenter.App.Tests.Services.Content;

[TestClass]
public sealed class ContentRootDiscoveryTests
{
    [TestMethod]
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

            Assert.AreEqual(Path.GetFullPath(profileDocuments), selected);
            Assert.AreEqual(0, ContentRootDiscovery.ScoreContentRoot(knownFolder));
            Assert.AreEqual(2, ContentRootDiscovery.ScoreContentRoot(profileDocuments));
        }
        finally
        {
            if (Directory.Exists(temp))
                Directory.Delete(temp, recursive: true);
        }
    }

    [TestMethod]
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

            Assert.AreEqual(Path.GetFullPath(knownFolder), selected);
        }
        finally
        {
            if (Directory.Exists(temp))
                Directory.Delete(temp, recursive: true);
        }
    }

    [TestMethod]
    public void CountIndexEntries_ReturnsZeroForMissingOrInvalidJson()
    {
        Assert.AreEqual(0, ContentRootDiscovery.CountIndexEntries(Path.Combine(Path.GetTempPath(), "missing-index.json")));

        string invalid = Path.Combine(Path.GetTempPath(), "invalid-index-" + Guid.NewGuid().ToString("N") + ".json");
        File.WriteAllText(invalid, "{ not json");
        try
        {
            Assert.AreEqual(0, ContentRootDiscovery.CountIndexEntries(invalid));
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
