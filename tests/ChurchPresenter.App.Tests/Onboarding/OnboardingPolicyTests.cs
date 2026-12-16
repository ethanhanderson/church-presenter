using ChurchPresenter.Onboarding.Flow;
using ChurchPresenter.Onboarding.Model;
using ChurchPresenter.Onboarding.State;

namespace ChurchPresenter.App.Tests.Onboarding;

[TestClass]
public sealed class OnboardingPolicyTests
{
    [TestMethod(DisplayName = "I142: no state shows setup")]
    public void Decide_no_state_shows()
    {
        Assert.AreEqual(OnboardingLaunchDecision.Show, OnboardingPolicy.Decide(null));
    }

    [TestMethod(DisplayName = "I142: a Completed state of the current version does nothing")]
    public void Decide_completed_current_version_gives_None()
    {
        var state = new OnboardingState(OnboardingPolicy.CurrentVersion, OnboardingOutcome.Completed, DateTimeOffset.UnixEpoch);
        Assert.AreEqual(OnboardingLaunchDecision.None, OnboardingPolicy.Decide(state));
    }

    [TestMethod]
    public void Decide_completed_newer_version_gives_None()
    {
        var state = new OnboardingState(OnboardingPolicy.CurrentVersion + 1, OnboardingOutcome.Completed, DateTimeOffset.UnixEpoch);
        Assert.AreEqual(OnboardingLaunchDecision.None, OnboardingPolicy.Decide(state));
    }

    [TestMethod(DisplayName = "I142: a Completed state of an older version shows setup")]
    public void Decide_completed_older_version_shows()
    {
        var state = new OnboardingState(OnboardingPolicy.CurrentVersion - 1, OnboardingOutcome.Completed, DateTimeOffset.UnixEpoch);
        Assert.AreEqual(OnboardingLaunchDecision.Show, OnboardingPolicy.Decide(state));
    }
}
