using ChurchPresenter.Backend.Media;

using FluentAssertions;

namespace ChurchPresenter.App.Tests.Backend.Media;

public sealed class MediaRelinkerTests
{
    [Fact]
    public void AC_FIL_014_TryRelink_MatchesFileNameUnderSearchRoot()
    {
        var asset = new MediaAsset
        {
            AssetId = "media-1",
            DisplayName = "Logo",
            Kind = MediaAssetKind.Image,
            OriginalSourcePath = @"D:\old-shows\logo.png",
            Availability = MediaAvailability.Missing(@"D:\old-shows\logo.png", "Missing"),
        };

        var roots = new[]
        {
            new MediaSearchRoot
            {
                RootId = "search-0",
                RootPath = @"C:\MediaSearch",
                Priority = 0,
                IsEnabled = true,
            },
        };

        var result = MediaRelinker.TryRelink(
            asset,
            roots,
            [@"C:\MediaSearch\branding\logo.png"],
            DateTimeOffset.UnixEpoch);

        result.Success.Should().BeTrue();
        result.ResolvedPath.Should().Be(Path.GetFullPath(@"C:\MediaSearch\branding\logo.png"));
    }
}
