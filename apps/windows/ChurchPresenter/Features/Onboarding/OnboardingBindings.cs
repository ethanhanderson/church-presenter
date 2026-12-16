using ChurchPresenter.Onboarding;
using ChurchPresenter.Onboarding.Model;

using Microsoft.UI.Xaml;

namespace ChurchPresenter.Features.Onboarding;

/// <summary>Static helpers for <c>x:Bind</c> function bindings in the setup dialog and its step pages.</summary>
/// <remarks>Ensures: every member is pure and total.</remarks>
public static class OnboardingBindings
{
    public static Visibility Show(bool value) => value ? Visibility.Visible : Visibility.Collapsed;

    public static Visibility Hide(bool value) => value ? Visibility.Collapsed : Visibility.Visible;

    public static bool Not(bool value) => !value;

    public static bool Both(bool first, bool second) => first && second;

    public static bool NeitherOf(bool first, bool second) => !first && !second;

    public static bool HasText(string? value) => !string.IsNullOrWhiteSpace(value);

    public static bool IsEmpty(string? value) => string.IsNullOrWhiteSpace(value);

    public static Visibility ShowText(string? value) => HasText(value) ? Visibility.Visible : Visibility.Collapsed;

    public static bool IsCloudError(string? text, bool isCloudFailure) => HasText(text) && isCloudFailure;

    public static bool IsGenericError(string? text, bool isCloudFailure) => HasText(text) && !isCloudFailure;

    public static bool IsIndeterminate(double percent) => percent < 0;

    // ---- Step visibility ---------------------------------------------------------------------------------------

    public static Visibility OnWelcome(OnboardingStep step) => Show(step == OnboardingStep.Welcome);

    public static Visibility OnWorkspace(OnboardingStep step) => Show(step == OnboardingStep.Workspace);

    public static Visibility OnCloudAccount(OnboardingStep step) => Show(step == OnboardingStep.CloudAccount);

    public static Visibility OnDisplays(OnboardingStep step) => Show(step == OnboardingStep.Displays);

    public static Visibility OnPreferences(OnboardingStep step) => Show(step == OnboardingStep.Preferences);

    public static Visibility OnSetLists(OnboardingStep step) => Show(step == OnboardingStep.SetLists);

    public static Visibility OnReview(OnboardingStep step) => Show(step == OnboardingStep.Review);

    public static Visibility ShowHeader(OnboardingStep step) => Show(step != OnboardingStep.Welcome);

    public static double BackOpacity(OnboardingStep step) => step == OnboardingStep.Welcome ? 0 : 1;

    public static bool BackActive(OnboardingStep step) => step != OnboardingStep.Welcome;

    // ---- Header text -------------------------------------------------------------------------------------------

    public static string StepTitle(OnboardingStep step) => step switch
    {
        OnboardingStep.Welcome => "Welcome",
        OnboardingStep.Workspace => "Library",
        OnboardingStep.CloudAccount => "Cloud account",
        OnboardingStep.Displays => "Screens",
        OnboardingStep.Preferences => "Preferences",
        OnboardingStep.SetLists => "Sunday Manager",
        _ => "Review",
    };

    public static string StepGlyph(OnboardingStep step) => step switch
    {
        OnboardingStep.Workspace => "",
        OnboardingStep.CloudAccount => "",
        OnboardingStep.Displays => "",
        OnboardingStep.Preferences => "",
        OnboardingStep.SetLists => "",
        _ => "",
    };

    /// <summary>Next button label. Empty on middle steps, where the button is a round chevron.</summary>
    public static string NextLabel(OnboardingStep step, bool applying) =>
        applying ? "Finishing…" : step switch
        {
            OnboardingStep.Welcome => "Get started",
            OnboardingStep.Review => "Finish",
            _ => string.Empty,
        };

    public static string NextGlyph(OnboardingStep step) => step == OnboardingStep.Review ? "" : "";

    // ---- Workspace choice --------------------------------------------------------------------------------------

    public static bool IsLocal(WorkspaceChoice choice) => choice == WorkspaceChoice.Local;

    public static bool IsCloudNew(WorkspaceChoice choice) => choice == WorkspaceChoice.CloudNew;

    public static bool IsCloudJoin(WorkspaceChoice choice) => choice == WorkspaceChoice.CloudJoin;

    public static bool IsCurrentCloud(WorkspaceChoice choice) => choice == WorkspaceChoice.CurrentCloud;

    public static Visibility ShowForCurrentCloud(WorkspaceChoice choice) => Show(choice == WorkspaceChoice.CurrentCloud);

    public static Visibility ShowWhenBound(bool bound) => Show(bound);

    public static Visibility ShowWhenNotBound(bool bound) => Show(!bound);

    public static string CurrentCloudDescription(string workspaceName) => $"{workspaceName} · syncs with your team";

    public static bool IsNotJoin(WorkspaceChoice choice) => choice != WorkspaceChoice.CloudJoin;

    public static Visibility ShowForLocal(WorkspaceChoice choice) => Show(choice == WorkspaceChoice.Local);

    public static Visibility ShowForCloudNew(WorkspaceChoice choice, bool signedIn) => Show(choice == WorkspaceChoice.CloudNew && signedIn);

    public static Visibility ShowForCloudJoin(WorkspaceChoice choice, bool signedIn) => Show(choice == WorkspaceChoice.CloudJoin && signedIn);

    public static string LibraryPathText(string localRoot, string activeRoot) =>
        HasText(localRoot) ? localRoot : HasText(activeRoot) ? activeRoot : "No folder chosen";

    // ---- Theme choice ------------------------------------------------------------------------------------------

    public static bool IsSystemTheme(OnboardingTheme theme) => theme == OnboardingTheme.System;

    public static bool IsLightTheme(OnboardingTheme theme) => theme == OnboardingTheme.Light;

    public static bool IsDarkTheme(OnboardingTheme theme) => theme == OnboardingTheme.Dark;

    // ---- Account text ------------------------------------------------------------------------------------------

    public static string ChangeName(string label) => $"Change {label}";

    public static string SignedInAs(string email) => HasText(email) ? $"Signed in as {email}" : "Signed in";

    // ---- Displays ----------------------------------------------------------------------------------------------

    public static string DisplayLabel(OnboardingDisplay display) =>
        $"{display.Index + 1} · {display.Name} · {display.Width}×{display.Height}";
}
