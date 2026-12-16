
namespace ChurchPresenter.App.Tests.Services.Show.Browse;

[TestClass]
public sealed class StartupWorkspaceSelectorTests
{
    [TestMethod]
    public void TrySelectInitial_picks_newest_library_presentation()
    {
        var catalog = new CatalogDto
        {
            Libraries =
            {
                new LibraryDto
                {
                    Id = "L1",
                    Name = "Main",
                    Presentations =
                    {
                        new PresentationRefDto
                        {
                            Path = @"C:\a.cpres",
                            Title = "Old",
                            UpdatedAt = "2020-01-01T00:00:00Z",
                        },
                        new PresentationRefDto
                        {
                            Path = @"C:\b.cpres",
                            Title = "New",
                            UpdatedAt = "2025-06-01T00:00:00Z",
                        },
                    },
                },
            },
        };
        var settings = new AppSettingsDto();
        var result = StartupWorkspaceSelector.TrySelectInitial(catalog, settings);
        Assert.IsNotNull(result);
        Assert.AreEqual(@"C:\b.cpres", result!.SelectedPresentationPath);
        Assert.AreEqual("L1", result.SelectedLibraryId);
    }
}