namespace ChurchPresenter.App.Tests.Services.Settings;

[TestClass]
public sealed class HiddenSettingDefaultsTests
{
    [TestMethod]
    public void Apply_sets_the_five_fixed_values()
    {
        var settings = new AppSettingsDto();
        settings.Show.DefaultCenterView = "media";
        settings.Editor.AutosaveInterval = 120;
        settings.Editor.AutoSaveOnCreate = false;
        settings.Reflow.PreviewDensity = "compact";
        settings.MaxRecentFiles = 25;

        HiddenSettingDefaults.Apply(settings);

        Assert.AreEqual("slides", settings.Show.DefaultCenterView);
        Assert.AreEqual(30, settings.Editor.AutosaveInterval);
        Assert.IsTrue(settings.Editor.AutoSaveOnCreate);
        Assert.AreEqual("comfortable", settings.Reflow.PreviewDensity);
        Assert.AreEqual(10, settings.MaxRecentFiles);
    }

    [TestMethod]
    public void Apply_does_not_force_a_field_that_is_still_changed_elsewhere()
    {
        var settings = new AppSettingsDto();
        settings.Show.MediaSeekSeconds = 15;
        settings.Editor.ShowGrid = true;
        settings.Editor.SnapToGrid = false;
        settings.Editor.GridSize = 42;
        settings.Reflow.TextSize = 77;
        settings.Editor.AutoSaveEnabled = false;
        settings.Theme = "dark";

        HiddenSettingDefaults.Apply(settings);

        Assert.AreEqual(15, settings.Show.MediaSeekSeconds);
        Assert.IsTrue(settings.Editor.ShowGrid);
        Assert.IsFalse(settings.Editor.SnapToGrid);
        Assert.AreEqual(42, settings.Editor.GridSize);
        Assert.AreEqual(77, settings.Reflow.TextSize);
        Assert.IsFalse(settings.Editor.AutoSaveEnabled);
        Assert.AreEqual("dark", settings.Theme);
    }

    [TestMethod]
    public void Apply_twice_gives_the_same_result()
    {
        var once = new AppSettingsDto { MaxRecentFiles = 3 };
        var twice = new AppSettingsDto { MaxRecentFiles = 3 };

        HiddenSettingDefaults.Apply(once);
        HiddenSettingDefaults.Apply(twice);
        HiddenSettingDefaults.Apply(twice);

        Assert.AreEqual(once.MaxRecentFiles, twice.MaxRecentFiles);
        Assert.AreEqual(once.Show.DefaultCenterView, twice.Show.DefaultCenterView);
        Assert.AreEqual(once.Editor.AutosaveInterval, twice.Editor.AutosaveInterval);
        Assert.AreEqual(once.Reflow.PreviewDensity, twice.Reflow.PreviewDensity);
    }

    [TestMethod]
    public void Apply_rejects_null()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => HiddenSettingDefaults.Apply(null!));
    }
}
