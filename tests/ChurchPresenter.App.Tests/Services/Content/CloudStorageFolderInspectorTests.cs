using ChurchPresenter.Services.Content;

using FluentAssertions;

namespace ChurchPresenter.App.Tests.Services.Content;

public sealed class CloudStorageFolderInspectorTests
{
    [Theory]
    [InlineData(@"C:\Users\demo\OneDrive\Documents\Church Presenter", CloudFolderKind.OneDrive, "OneDrive")]
    [InlineData(@"C:\Users\demo\Dropbox\Church Presenter", CloudFolderKind.Dropbox, "Dropbox")]
    [InlineData(@"C:\Users\demo\Google Drive\My Drive\Church Presenter", CloudFolderKind.GoogleDrive, "Google Drive")]
    [InlineData(@"C:\Users\demo\iCloudDrive\Church Presenter", CloudFolderKind.ICloud, "iCloud")]
    public void AC_ADM_012_DetectKind_NamesCloudClientFolder(string path, CloudFolderKind kind, string displayName)
    {
        CloudStorageFolderInspector.DetectKind(path).Should().Be(kind);
        CloudFolderProfile profile = CloudStorageFolderInspector.Inspect(path);
        profile.Kind.Should().Be(kind);
        profile.DisplayName.Should().Be(displayName);
        profile.IsCloudSynced.Should().BeTrue();
    }

    [Fact]
    public void Inspect_LocalDocumentsPath_IsThisPc()
    {
        string path = Path.Combine(Path.GetTempPath(), "church-presenter-local-root-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        try
        {
            CloudFolderProfile profile = CloudStorageFolderInspector.Inspect(path);
            profile.Kind.Should().Be(CloudFolderKind.None);
            profile.DisplayName.Should().Be("This PC");
            profile.IsCloudSynced.Should().BeFalse();
            profile.HasOnlineOnlyFiles.Should().BeFalse();
        }
        finally
        {
            Directory.Delete(path, recursive: true);
        }
    }

    [Fact]
    public void FormatSettingsDescription_LocalPath_IsPathOnly()
    {
        string path = @"C:\Users\demo\Documents\Church Presenter";
        CloudStorageFolderInspector.FormatSettingsDescription(path, CloudFolderProfile.Local)
            .Should().Be(path);
    }

    [Fact]
    public void AC_ADM_012_FormatSettingsDescription_NamesOneDriveWithoutSyncNow()
    {
        string path = @"C:\Users\demo\OneDrive\Documents\Church Presenter";
        var profile = new CloudFolderProfile(CloudFolderKind.OneDrive, "OneDrive", false, 0);
        string description = CloudStorageFolderInspector.FormatSettingsDescription(path, profile);
        description.Should().Be(path + Environment.NewLine + "OneDrive");
        description.Should().NotContain("Sync now");
    }

    [Fact]
    public void AC_ADM_013_FormatSettingsDescription_OnlineOnly_AsksToKeepFilesOnDevice()
    {
        string path = @"C:\Users\demo\OneDrive\Documents\Church Presenter";
        var profile = new CloudFolderProfile(CloudFolderKind.OneDrive, "OneDrive", true, 3);
        CloudStorageFolderInspector.FormatSettingsDescription(path, profile)
            .Should().Be(path + Environment.NewLine + "OneDrive · keep files on this device");
    }

    [Fact]
    public void IsOnlineOnlyPlaceholder_RegularFile_IsFalse()
    {
        string path = Path.Combine(Path.GetTempPath(), "church-presenter-local-file-" + Guid.NewGuid().ToString("N") + ".txt");
        File.WriteAllText(path, "ok");
        try
        {
            CloudStorageFolderInspector.IsOnlineOnlyPlaceholder(path).Should().BeFalse();
        }
        finally
        {
            File.Delete(path);
        }
    }
}
