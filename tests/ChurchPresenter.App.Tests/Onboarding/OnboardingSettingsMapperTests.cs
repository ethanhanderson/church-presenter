using System.Text.Json;

using ChurchPresenter.Onboarding.Flow;
using ChurchPresenter.Onboarding.Model;

namespace ChurchPresenter.App.Tests.Onboarding;

[TestClass]
public sealed class OnboardingSettingsMapperTests
{
    private static readonly OnboardingDisplay[] Displays =
    [
        new(0, "Main", 1920, 1080, 0, 0, true),
        new(1, "Projector", 1920, 1080, 1920, 0, false),
        new(2, "Stage", 1280, 720, 3840, 0, false),
    ];

    private static OnboardingChoices Choices(WorkspaceChoice workspace, int? audience = 1, int? stage = 2) =>
        new(workspace, @"C:\Lib", "Lib", Guid.NewGuid(), @"C:\Join", audience, stage, OnboardingTheme.Dark, false, false, false);

    private static AppSettingsDto Customized()
    {
        var settings = new AppSettingsDto { Theme = "light", ManageMediaAutomatically = true };
        settings.Output.AudienceMonitorIds = ["0"];
        settings.Editor.AutoSaveEnabled = true;
        settings.Updates.AutoCheck = true;
        return settings;
    }

    private static string Snapshot(AppSettingsDto settings) => JsonSerializer.Serialize(settings);

    [TestMethod]
    public void FromSettings_reads_displays_theme_flags_and_root_name()
    {
        var settings = new AppSettingsDto { Theme = "light", ManageMediaAutomatically = false };
        settings.Output.AudienceMonitorIds = ["1"];
        settings.Output.StageMonitorIds = ["2"];
        settings.Editor.AutoSaveEnabled = false;
        settings.Updates.AutoCheck = false;

        var choices = OnboardingSettingsMapper.FromSettings(settings, @"C:\Church Files\", Displays);

        Assert.AreEqual(WorkspaceChoice.Local, choices.Workspace);
        Assert.AreEqual(@"C:\Church Files\", choices.LocalRoot);
        Assert.AreEqual("Church Files", choices.CloudWorkspaceName);
        Assert.AreEqual(1, choices.AudienceDisplay);
        Assert.AreEqual(2, choices.StageDisplay);
        Assert.AreEqual(OnboardingTheme.Light, choices.Theme);
        Assert.IsFalse(choices.ManageMediaAutomatically);
        Assert.IsFalse(choices.AutoSave);
        Assert.IsFalse(choices.AutoCheckUpdates);
    }

    [TestMethod]
    public void FromSettings_stage_equal_to_audience_becomes_null()
    {
        var settings = new AppSettingsDto();
        settings.Output.AudienceMonitorIds = ["1"];
        settings.Output.StageMonitorIds = ["1"];

        var choices = OnboardingSettingsMapper.FromSettings(settings, @"C:\Lib", Displays);

        Assert.AreEqual(1, choices.AudienceDisplay);
        Assert.IsNull(choices.StageDisplay);
    }

    [TestMethod]
    [DataRow("x", "9", null)]
    [DataRow("x", "2", 2)]
    [DataRow("7", "1", 1)]
    [DataRow("0", "1", 0)]
    public void FromSettings_takes_the_first_parseable_known_id(string first, string second, int? expected)
    {
        var settings = new AppSettingsDto();
        settings.Output.AudienceMonitorIds = [first, second];

        Assert.AreEqual(expected, OnboardingSettingsMapper.FromSettings(settings, @"C:\Lib", Displays).AudienceDisplay);
    }

    [TestMethod]
    [DataRow("light", OnboardingTheme.Light)]
    [DataRow("dark", OnboardingTheme.Dark)]
    [DataRow("system", OnboardingTheme.System)]
    [DataRow("purple", OnboardingTheme.System)]
    public void FromSettings_maps_theme_literals(string literal, OnboardingTheme expected)
    {
        var choices = OnboardingSettingsMapper.FromSettings(new AppSettingsDto { Theme = literal }, @"C:\Lib", Displays);
        Assert.AreEqual(expected, choices.Theme);
    }

    [TestMethod]
    public void FromSettings_then_Apply_leaves_settings_unchanged()
    {
        var settings = Customized();
        settings.Output.StageMonitorIds = ["2"];
        var before = Snapshot(settings);

        OnboardingSettingsMapper.Apply(settings, OnboardingSettingsMapper.FromSettings(settings, @"C:\Lib", Displays));

        Assert.AreEqual(before, Snapshot(settings));
    }

    [TestMethod]
    public void FromSettings_throws_for_null_arguments()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => OnboardingSettingsMapper.FromSettings(null!, @"C:\Lib", Displays));
        Assert.ThrowsExactly<ArgumentNullException>(() => OnboardingSettingsMapper.FromSettings(new AppSettingsDto(), null!, Displays));
        Assert.ThrowsExactly<ArgumentNullException>(() => OnboardingSettingsMapper.FromSettings(new AppSettingsDto(), @"C:\Lib", null!));
    }

    [TestMethod]
    [DataRow(WorkspaceChoice.Local)]
    [DataRow(WorkspaceChoice.CloudNew)]
    public void Apply_writes_machine_and_shared_fields(WorkspaceChoice workspace)
    {
        var settings = Customized();

        OnboardingSettingsMapper.Apply(settings, Choices(workspace));

        CollectionAssert.AreEqual(new[] { "1" }, settings.Output.AudienceMonitorIds);
        CollectionAssert.AreEqual(new[] { "2" }, settings.Output.StageMonitorIds);
        Assert.IsFalse(settings.Updates.AutoCheck);
        Assert.AreEqual("dark", settings.Theme);
        Assert.IsFalse(settings.ManageMediaAutomatically);
        Assert.IsFalse(settings.Editor.AutoSaveEnabled);
    }

    [TestMethod(DisplayName = "I142: Apply for CloudJoin writes only the machine-local fields")]
    public void Apply_CloudJoin_writes_only_machine_fields()
    {
        var settings = Customized();

        OnboardingSettingsMapper.Apply(settings, Choices(WorkspaceChoice.CloudJoin));

        Assert.AreEqual("light", settings.Theme);
        Assert.IsTrue(settings.ManageMediaAutomatically);
        Assert.IsTrue(settings.Editor.AutoSaveEnabled);
        CollectionAssert.AreEqual(new[] { "1" }, settings.Output.AudienceMonitorIds);
        CollectionAssert.AreEqual(new[] { "2" }, settings.Output.StageMonitorIds);
        Assert.IsFalse(settings.Updates.AutoCheck);
    }

    [TestMethod]
    [DataRow(WorkspaceChoice.Local)]
    [DataRow(WorkspaceChoice.CloudNew)]
    [DataRow(WorkspaceChoice.CloudJoin)]
    public void Apply_touches_no_other_field(WorkspaceChoice workspace)
    {
        var settings = Customized();
        var original = Customized();

        OnboardingSettingsMapper.Apply(settings, Choices(workspace));

        // Put the written fields back. What is left must equal the untouched copy.
        settings.Theme = original.Theme;
        settings.ManageMediaAutomatically = original.ManageMediaAutomatically;
        settings.Editor.AutoSaveEnabled = original.Editor.AutoSaveEnabled;
        settings.Output.AudienceMonitorIds = original.Output.AudienceMonitorIds;
        settings.Output.StageMonitorIds = original.Output.StageMonitorIds;
        settings.Updates.AutoCheck = original.Updates.AutoCheck;
        Assert.AreEqual(Snapshot(original), Snapshot(settings));
    }

    [TestMethod]
    public void Apply_with_no_display_writes_empty_lists()
    {
        var settings = new AppSettingsDto();
        settings.Output.AudienceMonitorIds = ["3"];

        OnboardingSettingsMapper.Apply(settings, Choices(WorkspaceChoice.Local, audience: null, stage: null));

        Assert.IsEmpty(settings.Output.AudienceMonitorIds);
        Assert.IsEmpty(settings.Output.StageMonitorIds);
    }

    [TestMethod]
    public void Apply_throws_for_null_arguments()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => OnboardingSettingsMapper.Apply(null!, Choices(WorkspaceChoice.Local)));
        Assert.ThrowsExactly<ArgumentNullException>(() => OnboardingSettingsMapper.Apply(new AppSettingsDto(), null!));
    }

    [TestMethod]
    [DataRow(OnboardingTheme.System, "system")]
    [DataRow(OnboardingTheme.Light, "light")]
    [DataRow(OnboardingTheme.Dark, "dark")]
    public void ThemeLiteral_maps_each_theme(OnboardingTheme theme, string literal)
    {
        Assert.AreEqual(literal, OnboardingSettingsMapper.ThemeLiteral(theme));
    }

    [TestMethod]
    public void Apply_CurrentCloud_writes_the_shared_fields_like_Local()
    {
        var settings = Customized();

        OnboardingSettingsMapper.Apply(settings, Choices(WorkspaceChoice.CurrentCloud));

        Assert.AreEqual("dark", settings.Theme);
        Assert.IsFalse(settings.ManageMediaAutomatically);
        Assert.IsFalse(settings.Editor.AutoSaveEnabled);
        Assert.IsFalse(settings.Updates.AutoCheck);
        CollectionAssert.AreEqual(new[] { "1" }, settings.Output.AudienceMonitorIds);
    }
}
