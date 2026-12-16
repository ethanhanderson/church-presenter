using ChurchPresenter.Services.Content;

namespace ChurchPresenter.App.Tests.Services.Content;

[TestClass]
public sealed class CloudStorageFolderInspectorTests
{
    [TestMethod]
    [DataRow(@"C:\Users\demo\OneDrive\Documents\Church Presenter", CloudFolderKind.OneDrive, "OneDrive")]
    [DataRow(@"C:\Users\demo\Dropbox\Church Presenter", CloudFolderKind.Dropbox, "Dropbox")]
    [DataRow(@"C:\Users\demo\Google Drive\My Drive\Church Presenter", CloudFolderKind.GoogleDrive, "Google Drive")]
    [DataRow(@"C:\Users\demo\iCloudDrive\Church Presenter", CloudFolderKind.ICloud, "iCloud")]
    public void AC_ADM_012_DetectKind_NamesCloudClientFolder(string path, CloudFolderKind kind, string displayName)
    {
        Assert.AreEqual(kind, CloudStorageFolderInspector.DetectKind(path));
        CloudFolderProfile profile = CloudStorageFolderInspector.Inspect(path);
        Assert.AreEqual(kind, profile.Kind);
        Assert.AreEqual(displayName, profile.DisplayName);
        Assert.IsTrue(profile.IsCloudSynced);
    }

    [TestMethod]
    public void Inspect_LocalDocumentsPath_IsThisPc()
    {
        string path = Path.Combine(Path.GetTempPath(), "church-presenter-local-root-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        try
        {
            CloudFolderProfile profile = CloudStorageFolderInspector.Inspect(path);
            Assert.AreEqual(CloudFolderKind.None, profile.Kind);
            Assert.AreEqual("This PC", profile.DisplayName);
            Assert.IsFalse(profile.IsCloudSynced);
            Assert.IsFalse(profile.HasOnlineOnlyFiles);
        }
        finally
        {
            Directory.Delete(path, recursive: true);
        }
    }

    [TestMethod]
    public void FormatSettingsDescription_LocalPath_IsPathOnly()
    {
        string path = @"C:\Users\demo\Documents\Church Presenter";
        Assert.AreEqual(path, CloudStorageFolderInspector.FormatSettingsDescription(path, CloudFolderProfile.Local));
    }

    [TestMethod]
    public void AC_ADM_012_FormatSettingsDescription_NamesOneDriveWithoutSyncNow()
    {
        string path = @"C:\Users\demo\OneDrive\Documents\Church Presenter";
        var profile = new CloudFolderProfile(CloudFolderKind.OneDrive, "OneDrive", false, 0);
        string description = CloudStorageFolderInspector.FormatSettingsDescription(path, profile);
        Assert.AreEqual(path + Environment.NewLine + "OneDrive", description);
        Assert.DoesNotContain("Sync now", description);
    }

    [TestMethod]
    public void AC_ADM_013_FormatSettingsDescription_OnlineOnly_AsksToKeepFilesOnDevice()
    {
        string path = @"C:\Users\demo\OneDrive\Documents\Church Presenter";
        var profile = new CloudFolderProfile(CloudFolderKind.OneDrive, "OneDrive", true, 3);
        Assert.AreEqual(path + Environment.NewLine + "OneDrive · keep files on this device", CloudStorageFolderInspector.FormatSettingsDescription(path, profile));
    }

    [TestMethod]
    public void IsOnlineOnlyPlaceholder_RegularFile_IsFalse()
    {
        string path = Path.Combine(Path.GetTempPath(), "church-presenter-local-file-" + Guid.NewGuid().ToString("N") + ".txt");
        File.WriteAllText(path, "ok");
        try
        {
            Assert.IsFalse(CloudStorageFolderInspector.IsOnlineOnlyPlaceholder(path));
        }
        finally
        {
            File.Delete(path);
        }
    }
}
