using ChurchPresenter.Onboarding.Model;
using ChurchPresenter.Onboarding.State;

namespace ChurchPresenter.Onboarding.Flow;

/// <summary>What launch does about setup.</summary>
public enum OnboardingLaunchDecision
{
    /// <summary>Setup finished on this PC. Do nothing.</summary>
    None,

    /// <summary>Open the setup dialog after the main window has loaded, and keep the app open until Finish.</summary>
    Show,
}

/// <summary>The first-run rule (I142): setup is required, and it shows on every launch until it finishes.</summary>
public static class OnboardingPolicy
{
    /// <summary>The setup version. Raise it only when a new step must reach every PC once.</summary>
    public const int CurrentVersion = 1;

    /// <summary>Decides what launch does.</summary>
    /// <remarks>
    /// Ensures: <see cref="OnboardingLaunchDecision.None"/> only for a state with <see cref="OnboardingOutcome.Completed"/> and
    /// <c>Version</c> ≥ <see cref="CurrentVersion"/>; every other case (no state, an unreadable state, an older version) gives
    /// <see cref="OnboardingLaunchDecision.Show"/>. A crash, a power loss, or a killed process before Finish leaves no Completed state,
    /// so setup shows again at the next launch. There is no exception for a PC that ran the app before setup existed.
    /// </remarks>
    public static OnboardingLaunchDecision Decide(OnboardingState? state) =>
        state is { Outcome: OnboardingOutcome.Completed } && state.Version >= CurrentVersion
            ? OnboardingLaunchDecision.None
            : OnboardingLaunchDecision.Show;
}
