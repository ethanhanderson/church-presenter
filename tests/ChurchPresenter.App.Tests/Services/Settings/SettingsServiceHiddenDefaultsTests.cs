using ChurchPresenter.App.Tests.TestSupport;

using Microsoft.Extensions.Logging.Abstractions;

namespace ChurchPresenter.App.Tests.Services.Settings;

/// <summary>I145: a value saved for a setting without a UI loads as its fixed default.</summary>
[TestClass]
public sealed class SettingsServiceHiddenDefaultsTests
{
    private static SettingsService Create(string root)
    {
        var paths = TestContentPaths.Create(root);
        return new SettingsService(
            paths,
            new SharedConfigService(paths, NullLogger<SharedConfigService>.Instance),
            new MachineStateService(paths, NullLogger<MachineStateService>.Instance),
            NullLogger<SettingsService>.Instance);
    }

    [TestMethod]
    public async Task A_saved_non_default_value_for_each_forced_field_loads_as_the_default()
    {
        string root = Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));
        var writer = Create(root);
        await writer.LoadAsync();
        writer.Update(s =>
        {
            s.Show.DefaultCenterView = "media";
            s.Editor.AutosaveInterval = 120;
            s.Editor.AutoSaveOnCreate = false;
            s.Reflow.PreviewDensity = "compact";
            s.MaxRecentFiles = 25;
            s.Show.MediaSeekSeconds = 15;
        });
        await writer.SaveAsync();

        var reader = Create(root);
        await reader.LoadAsync();

        Assert.AreEqual("slides", reader.Settings.Show.DefaultCenterView);
        Assert.AreEqual(30, reader.Settings.Editor.AutosaveInterval);
        Assert.IsTrue(reader.Settings.Editor.AutoSaveOnCreate);
        Assert.AreEqual("comfortable", reader.Settings.Reflow.PreviewDensity);
        Assert.AreEqual(10, reader.Settings.MaxRecentFiles);
        Assert.AreEqual(15, reader.Settings.Show.MediaSeekSeconds, "a field that is not forced keeps its saved value");
    }
}
