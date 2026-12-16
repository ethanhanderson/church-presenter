using ChurchPresenter.Onboarding.Model;

using CommunityToolkit.Mvvm.ComponentModel;

namespace ChurchPresenter.Onboarding;

/// <summary>Where a step is relative to the current one, for the step rail.</summary>
public enum OnboardingStepState
{
    Done,
    Current,
    Upcoming,
}

/// <summary>One row of the step rail.</summary>
public sealed partial class OnboardingStepItem(OnboardingStep step, string title) : ObservableObject
{
    public OnboardingStep Step { get; } = step;

    public string Title { get; } = title;

    [ObservableProperty]
    public partial OnboardingStepState State { get; set; }

    [ObservableProperty]
    public partial int Number { get; set; }
}
