using ChurchPresenter.Services.Authoring;

namespace ChurchPresenter.App.Tests.Services.Authoring;

/// <summary>Authoring shortcut table (AUTH-066, AUTH-037, REQ-SEL-062).</summary>
[TestCategory("spec-design-authoring")]
[TestClass]
public sealed class AuthoringShortcutRouterTests
{
    [TestMethod]
    [Ignore("Gap C420: shortcut router is a stub; Ctrl+E/Ctrl+R are not wired")]
    public void Ctrl_E_opens_the_Slide_Editor_and_Ctrl_R_opens_Reflow_AUTH_066()
    {
        Assert.AreEqual(AuthoringShortcutCommand.OpenSlideEditor, AuthoringShortcutRouter.Resolve(new AuthoringKeyChord("E", true, false, false), AuthoringFocusScope.Shell));
        Assert.AreEqual(AuthoringShortcutCommand.OpenReflow, AuthoringShortcutRouter.Resolve(new AuthoringKeyChord("R", true, false, false), AuthoringFocusScope.Shell));
    }

    [TestMethod]
    [Ignore("Gap C420: shortcut router is a stub")]
    public void Ctrl_E_in_a_text_edit_is_not_Bold_and_not_navigation_AUTH_066()
    {
        Assert.AreEqual(AuthoringShortcutCommand.None, AuthoringShortcutRouter.Resolve(new AuthoringKeyChord("E", true, false, false), AuthoringFocusScope.EditorTextEdit));
    }

    [TestMethod]
    [Ignore("Gap C420/C419: undo is not built")]
    public void Undo_never_applies_in_the_shell_AUTH_067()
    {
        Assert.AreEqual(AuthoringShortcutCommand.None, AuthoringShortcutRouter.Resolve(new AuthoringKeyChord("Z", true, false, false), AuthoringFocusScope.Shell));
        Assert.AreEqual(AuthoringShortcutCommand.Undo, AuthoringShortcutRouter.Resolve(new AuthoringKeyChord("Z", true, false, false), AuthoringFocusScope.EditorCanvas));
    }

    [TestMethod]
    [Ignore("Gap C420: shortcut router is a stub")]
    public void Delete_targets_slides_in_the_Navigator_and_objects_on_the_canvas_GUD_EDT_002b()
    {
        var delete = new AuthoringKeyChord("Delete", false, false, false);

        Assert.AreEqual(AuthoringShortcutCommand.DeleteSlide, AuthoringShortcutRouter.Resolve(delete, AuthoringFocusScope.EditorNavigator));
        Assert.AreEqual(AuthoringShortcutCommand.DeleteObjects, AuthoringShortcutRouter.Resolve(delete, AuthoringFocusScope.EditorCanvas));
    }

    [TestMethod]
    [Ignore("Gap C422/C420: Reflow slide break is not built")]
    public void Ctrl_Enter_in_Reflow_is_a_slide_break_AUTH_037()
    {
        Assert.AreEqual(AuthoringShortcutCommand.ReflowSlideBreak, AuthoringShortcutRouter.Resolve(new AuthoringKeyChord("Enter", true, false, false), AuthoringFocusScope.Reflow));
    }
}
