
namespace ChurchPresenter.App.Tests.Services.Show.Transitions;

[TestClass]
public sealed class ShowTransitionToolbarTests
{
    [TestMethod]
    public void ToSlideTransition_returns_null_when_toolbar_transition_is_missing()
    {
        Assert.IsNull(ShowTransitionToolbar.ToSlideTransition(null));
    }

    [TestMethod]
    public void ToSlideTransition_returns_null_when_toolbar_mode_is_unset()
    {
        var dto = new ShowToolbarTransitionDto
        {
            Mode = string.Empty,
            DissolveDurationMs = 200,
        };

        Assert.IsNull(ShowTransitionToolbar.ToSlideTransition(dto));
    }

    [TestMethod]
    public void ToSlideTransition_returns_dissolve_when_explicitly_selected()
    {
        var dto = new ShowToolbarTransitionDto
        {
            Mode = "dissolve",
            DissolveDurationMs = 300,
        };

        var transition = ShowTransitionToolbar.ToSlideTransition(dto);

        Assert.IsNotNull(transition);
        Assert.AreEqual("fade", transition!.Type);
        Assert.AreEqual(300, transition.Duration);
    }
}