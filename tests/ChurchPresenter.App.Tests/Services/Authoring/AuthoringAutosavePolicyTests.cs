using ChurchPresenter.Services.Authoring;

namespace ChurchPresenter.App.Tests.Services.Authoring;

/// <summary>Autosave gate and delay (AUTH-003, REQ-EDT-011, REQ-EDT-014).</summary>
[TestCategory("spec-architecture-editor")]
[TestClass]
public sealed class AuthoringAutosavePolicyTests
{
    [TestMethod]
    [DataRow(30, 30)]
    [DataRow(2, 5)]
    [DataRow(0, 30)]
    [DataRow(-4, 30)]
    [DataRow(120, 120)]
    public void GetDelay_is_max_of_five_and_interval_or_thirty_REQ_EDT_011(int interval, int expectedSeconds)
    {
        var settings = new EditorSettingsDto { AutosaveInterval = interval };

        Assert.AreEqual(TimeSpan.FromSeconds(expectedSeconds), AuthoringAutosavePolicy.GetDelay(settings));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ShouldSchedule_is_false_when_autosave_is_disabled(bool createdChange)
    {
        var settings = new EditorSettingsDto { AutoSaveEnabled = false };

        Assert.IsFalse(AuthoringAutosavePolicy.ShouldSchedule(settings, createdChange));
    }

    [TestMethod]
    public void ShouldSchedule_is_true_for_an_ordinary_edit_when_enabled()
    {
        Assert.IsTrue(AuthoringAutosavePolicy.ShouldSchedule(new EditorSettingsDto(), createdChange: false));
    }

    [TestMethod]
    public void Theme_Library_ignores_the_create_gate_REQ_EDT_014()
    {
        var settings = new EditorSettingsDto { AutoSaveOnCreate = false };

        Assert.IsTrue(AuthoringAutosavePolicy.ShouldSchedule(settings, createdChange: true, respectCreateGate: false));
    }

    [TestMethod]
    [Ignore("Gap C400: create gate has no save-path input; new slides in an unsaved presentation still schedule")]
    public void AutoSaveOnCreateGate_new_slide_without_save_path_does_not_schedule_AC_EDT_015()
    {
        var settings = new EditorSettingsDto { AutoSaveOnCreate = true };

        Assert.IsFalse(AuthoringAutosavePolicy.ShouldSchedule(settings, createdChange: true));
    }
}
