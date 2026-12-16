
using Microsoft.Extensions.Logging.Abstractions;

namespace ChurchPresenter.App.Tests.Services.Show.Workspace;

[TestClass]
public sealed class WorkspaceServiceTests
{
    [TestMethod]
    public async Task LoadAsync_missing_file_uses_defaults()
    {
        var root = Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);

        var paths = new FakeContentDirectoryService();
        paths.GetAppDataDirectoryHandler = () => root;

        var svc = new WorkspaceService(paths, NullLogger<WorkspaceService>.Instance);
        await svc.LoadAsync();

        Assert.AreEqual("show", svc.Workspace.ActivePage);
        Assert.IsNull(svc.Workspace.SelectedLibraryId);
        Assert.AreEqual(WorkspaceDto.ShowOutputPanelDefaultWidthDpi, svc.Workspace.ShowOutputPanelWidth);
    }

    [TestMethod]
    public async Task LoadAsync_invalid_json_uses_defaults()
    {
        var root = Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        await File.WriteAllTextAsync(Path.Combine(root, "workspace.json"), "{ not valid json");

        var paths = new FakeContentDirectoryService();
        paths.GetAppDataDirectoryHandler = () => root;

        var svc = new WorkspaceService(paths, NullLogger<WorkspaceService>.Instance);
        await svc.LoadAsync();

        Assert.AreEqual("show", svc.Workspace.ActivePage);
        Assert.IsNull(svc.Workspace.SelectedPresentationPath);
        Assert.AreEqual(WorkspaceDto.ShowOutputPanelDefaultWidthDpi, svc.Workspace.ShowOutputPanelWidth);
    }

    [TestMethod]
    public async Task LoadAsync_blank_active_page_normalizes_to_show()
    {
        var root = Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        await File.WriteAllTextAsync(
            Path.Combine(root, "workspace.json"),
            """
            {
              "activePage": "  ",
              "selectedLibraryId": "lib-1"
            }
            """);

        var paths = new FakeContentDirectoryService();
        paths.GetAppDataDirectoryHandler = () => root;

        var svc = new WorkspaceService(paths, NullLogger<WorkspaceService>.Instance);
        await svc.LoadAsync();

        Assert.AreEqual("show", svc.Workspace.ActivePage);
        Assert.AreEqual("lib-1", svc.Workspace.SelectedLibraryId);
        Assert.AreEqual(WorkspaceDto.ShowOutputPanelDefaultWidthDpi, svc.Workspace.ShowOutputPanelWidth);
    }

    [TestMethod]
    public async Task LoadAsync_clamps_legacy_small_output_panel_width_to_min()
    {
        var root = Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        await File.WriteAllTextAsync(
            Path.Combine(root, "workspace.json"),
            """
            {
              "activePage": "show",
              "showOutputPanelWidth": 260
            }
            """);

        var paths = new FakeContentDirectoryService();
        paths.GetAppDataDirectoryHandler = () => root;

        var svc = new WorkspaceService(paths, NullLogger<WorkspaceService>.Instance);
        await svc.LoadAsync();

        Assert.AreEqual("show", svc.Workspace.ActivePage);
        Assert.AreEqual(WorkspaceDto.ShowOutputPanelMinWidthDpi, svc.Workspace.ShowOutputPanelWidth);
    }

    [TestMethod]
    public async Task SaveAsync_round_trips_workspace()
    {
        var root = Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);

        var paths = new FakeContentDirectoryService();
        paths.GetAppDataDirectoryHandler = () => root;

        var svc = new WorkspaceService(paths, NullLogger<WorkspaceService>.Instance);
        svc.Update(ws =>
        {
            ws.SelectedLibraryId = "lib-1";
            ws.SelectedPlaylistId = null;
            ws.SelectedPresentationPath = @"C:\x\a.cpres";
            ws.ShowOutputPanelWidth = 420;
        });
        await svc.SaveAsync();

        var svc2 = new WorkspaceService(paths, NullLogger<WorkspaceService>.Instance);
        await svc2.LoadAsync();

        Assert.AreEqual("lib-1", svc2.Workspace.SelectedLibraryId);
        Assert.AreEqual(@"C:\x\a.cpres", svc2.Workspace.SelectedPresentationPath);
        Assert.AreEqual<double>(420, svc2.Workspace.ShowOutputPanelWidth);
    }
}