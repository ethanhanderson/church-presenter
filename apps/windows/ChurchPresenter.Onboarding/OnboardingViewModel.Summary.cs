using ChurchPresenter.Onboarding.Model;

namespace ChurchPresenter.Onboarding;

// The Review page lines.
public sealed partial class OnboardingViewModel
{
    private const string FromWorkspaceText = "From the workspace";

    private void RebuildSummary()
    {
        Summary.Clear();
        Summary.Add(new OnboardingSummaryLine(OnboardingStep.Workspace, "Library", WorkspaceSummary()));
        Summary.Add(new OnboardingSummaryLine(OnboardingStep.Displays, "Screens", ScreensSummary()));
        Summary.Add(new OnboardingSummaryLine(OnboardingStep.Preferences, "Theme", Shared(Theme.ToString())));
        Summary.Add(new OnboardingSummaryLine(OnboardingStep.Preferences, "Media", Shared(ManageMediaAutomatically ? "Managed automatically" : "Managed by hand")));
        Summary.Add(new OnboardingSummaryLine(OnboardingStep.Preferences, "Autosave", Shared(OnOff(AutoSave))));
        Summary.Add(new OnboardingSummaryLine(OnboardingStep.Preferences, "Updates", AutoCheckUpdates ? "Check automatically" : "Do not check"));
        Summary.Add(new OnboardingSummaryLine(OnboardingStep.SetLists, "Sunday Manager", SetListsSummary()));
    }

    private string Shared(string value) => SharedPreferencesComeFromWorkspace ? FromWorkspaceText : value;

    private static string OnOff(bool value) => value ? "On" : "Off";

    private string WorkspaceSummary() => Workspace switch
    {
        WorkspaceChoice.CloudNew => $"New cloud workspace — {CloudWorkspaceName.Trim()}",
        WorkspaceChoice.CloudJoin => $"Join — {SelectedJoinWorkspace?.Name ?? "no workspace"} into {JoinFolder.Trim()}",
        WorkspaceChoice.CurrentCloud => $"Cloud workspace — {BoundWorkspaceName}",
        _ => $"On this PC — {LocalRoot.Trim()}",
    };

    private string ScreensSummary()
    {
        var parts = new List<string>();
        if (AudienceDisplay is { } audience)
            parts.Add($"Audience: {DisplayName(audience)}");

        if (StageDisplay is { } stage)
            parts.Add($"Stage: {DisplayName(stage)}");

        return parts.Count == 0 ? "None" : string.Join("; ", parts);
    }

    private string DisplayName(int index) => Displays.FirstOrDefault(d => d.Index == index)?.Name ?? $"Display {index}";

    private string SetListsSummary() =>
        IsSundayManagerSignedIn ? $"Connected · {SundayManagerEmail.Trim()}" : "Not connected";
}
