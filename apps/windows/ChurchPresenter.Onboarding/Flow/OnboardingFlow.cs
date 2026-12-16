using ChurchPresenter.Onboarding.Model;

namespace ChurchPresenter.Onboarding.Flow;

/// <summary>The pure step sequence and step checks. No I/O, no clock.</summary>
public static class OnboardingFlow
{
    /// <summary>The steps for a workspace choice, in display order.</summary>
    /// <remarks>
    /// Ensures: always Welcome, Workspace, Displays, Preferences, SetLists, Review in that order; CloudAccount comes right after Workspace
    /// only for <see cref="WorkspaceChoice.CloudNew"/> and <see cref="WorkspaceChoice.CloudJoin"/>. The workspace step comes before every
    /// settings step, because a join replaces the shared settings with the workspace's own.
    /// </remarks>
    public static IReadOnlyList<OnboardingStep> StepsFor(WorkspaceChoice workspace)
    {
        var steps = new List<OnboardingStep> { OnboardingStep.Welcome, OnboardingStep.Workspace };
        if (workspace is WorkspaceChoice.CloudNew or WorkspaceChoice.CloudJoin)
            steps.Add(OnboardingStep.CloudAccount);

        steps.AddRange([OnboardingStep.Displays, OnboardingStep.Preferences, OnboardingStep.SetLists, OnboardingStep.Review]);
        return steps;
    }

    /// <summary>The step after <paramref name="current"/>, or null on Review.</summary>
    /// <remarks>Requires: <paramref name="current"/> is in <see cref="StepsFor"/> of the choice. Ensures: never skips a step of that list.</remarks>
    /// <exception cref="ArgumentException"><paramref name="current"/> is not a step for this choice.</exception>
    public static OnboardingStep? Next(OnboardingStep current, WorkspaceChoice workspace)
    {
        var steps = StepsFor(workspace);
        var index = IndexOfStep(steps, current);
        return index + 1 < steps.Count ? steps[index + 1] : null;
    }

    /// <summary>The step before <paramref name="current"/>, or null on Welcome.</summary>
    /// <remarks>Requires and ensures as <see cref="Next"/>, in reverse.</remarks>
    /// <exception cref="ArgumentException"><paramref name="current"/> is not a step for this choice.</exception>
    public static OnboardingStep? Previous(OnboardingStep current, WorkspaceChoice workspace)
    {
        var steps = StepsFor(workspace);
        var index = IndexOfStep(steps, current);
        return index > 0 ? steps[index - 1] : null;
    }

    /// <summary>Checks whether the user may leave <paramref name="step"/> forward.</summary>
    /// <remarks>
    /// Ensures: null means the step may advance. Back is never blocked. The checks:
    /// <list type="bullet">
    /// <item>Workspace, Local or CloudNew: a bound active root gives AlreadyCloudWorkspace (checked first); an empty LocalRoot gives
    /// LibraryFolderMissing; an invalid path gives LibraryFolderInvalid. Workspace, CurrentCloud: an unbound active root gives NotACloudWorkspace.
    /// CurrentCloud has no CloudAccount step (StepsFor treats it like Local), because the library is already bound.</item>
    /// <item>CloudAccount: not signed in gives NotSignedIn. CloudNew: a blank name gives WorkspaceNameMissing. CloudJoin: no workspace gives
    /// JoinWorkspaceMissing; an empty folder gives JoinFolderMissing; a non-empty folder gives JoinFolderNotEmpty; a folder inside or around a
    /// known root gives JoinFolderInsideLibrary (nested roots are refused, I137).</item>
    /// <item>Welcome, Displays, Preferences, SetLists, Review: never blocked. Every setting has a default, so every step is optional.</item>
    /// </list>
    /// The first failing check in that order wins; each message is one short sentence that says what to do.
    /// </remarks>
    public static OnboardingIssue? Validate(OnboardingStep step, OnboardingChoices choices, OnboardingFacts facts)
    {
        ArgumentNullException.ThrowIfNull(choices);
        ArgumentNullException.ThrowIfNull(facts);
        return step switch
        {
            OnboardingStep.Workspace => ValidateWorkspace(choices, facts),
            OnboardingStep.CloudAccount => ValidateCloudAccount(choices, facts),
            _ => null,
        };
    }

    /// <summary>Checks every step of the choice, for Finish.</summary>
    /// <remarks>Ensures: the first step (in <see cref="StepsFor"/> order) whose <see cref="Validate"/> fails, with its issue; null when all pass.</remarks>
    public static (OnboardingStep Step, OnboardingIssue Issue)? FirstBlocked(OnboardingChoices choices, OnboardingFacts facts)
    {
        ArgumentNullException.ThrowIfNull(choices);
        ArgumentNullException.ThrowIfNull(facts);
        foreach (var step in StepsFor(choices.Workspace))
        {
            var issue = Validate(step, choices, facts);
            if (issue is not null)
                return (step, issue);
        }

        return null;
    }

    private static int IndexOfStep(IReadOnlyList<OnboardingStep> steps, OnboardingStep current)
    {
        for (var i = 0; i < steps.Count; i++)
        {
            if (steps[i] == current)
                return i;
        }

        throw new ArgumentException($"Step {current} is not part of this workspace choice.", nameof(current));
    }

    private static OnboardingIssue? ValidateWorkspace(OnboardingChoices choices, OnboardingFacts facts)
    {
        if (choices.Workspace == WorkspaceChoice.CloudJoin)
            return null;

        if (choices.Workspace == WorkspaceChoice.CurrentCloud)
            return ValidateCurrentCloud(facts);

        if (facts.ActiveRootIsBound)
            return Issue(OnboardingIssueKind.AlreadyCloudWorkspace, "This library is already a cloud workspace. Keep it, or join a different one.");

        return ValidateLocalRoot(choices, facts);
    }

    private static OnboardingIssue? ValidateCurrentCloud(OnboardingFacts facts) =>
        facts.ActiveRootIsBound
            ? null
            : Issue(OnboardingIssueKind.NotACloudWorkspace, "This library is not a cloud workspace. Choose where your library lives.");

    private static OnboardingIssue? ValidateLocalRoot(OnboardingChoices choices, OnboardingFacts facts)
    {
        if (string.IsNullOrWhiteSpace(choices.LocalRoot))
            return Issue(OnboardingIssueKind.LibraryFolderMissing, "Choose a folder for your library.");

        return facts.LocalRootIsValidPath
            ? null
            : Issue(OnboardingIssueKind.LibraryFolderInvalid, "This folder path is not valid. Choose a different folder.");
    }

    private static OnboardingIssue? ValidateCloudAccount(OnboardingChoices choices, OnboardingFacts facts)
    {
        if (!facts.IsSignedIn)
            return Issue(OnboardingIssueKind.NotSignedIn, "Sign in to continue.");

        return choices.Workspace switch
        {
            WorkspaceChoice.CloudNew => ValidateNewName(choices),
            WorkspaceChoice.CloudJoin => ValidateJoin(choices, facts),
            _ => null,
        };
    }

    private static OnboardingIssue? ValidateNewName(OnboardingChoices choices) =>
        string.IsNullOrWhiteSpace(choices.CloudWorkspaceName)
            ? Issue(OnboardingIssueKind.WorkspaceNameMissing, "Enter a name for the cloud workspace.")
            : null;

    private static OnboardingIssue? ValidateJoin(OnboardingChoices choices, OnboardingFacts facts)
    {
        if (choices.JoinWorkspaceId is null)
            return Issue(OnboardingIssueKind.JoinWorkspaceMissing, "Choose a workspace to join.");

        if (string.IsNullOrWhiteSpace(choices.JoinFolder))
            return Issue(OnboardingIssueKind.JoinFolderMissing, "Choose an empty folder for the joined workspace.");

        if (!facts.JoinFolderIsEmptyOrMissing)
            return Issue(OnboardingIssueKind.JoinFolderNotEmpty, "This folder is not empty. Choose an empty folder.");

        return facts.JoinFolderIsInsideKnownRoot
            ? Issue(OnboardingIssueKind.JoinFolderInsideLibrary, "This folder overlaps a library on this PC. Choose a different folder.")
            : null;
    }

    private static OnboardingIssue Issue(OnboardingIssueKind kind, string message) => new(kind, message);
}
