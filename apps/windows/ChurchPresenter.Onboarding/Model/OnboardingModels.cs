namespace ChurchPresenter.Onboarding.Model;

/// <summary>One page of the setup dialog, in display order.</summary>
public enum OnboardingStep
{
    /// <summary>What setup does, and the way out.</summary>
    Welcome,

    /// <summary>Local library, a new cloud workspace, or join a cloud workspace.</summary>
    Workspace,

    /// <summary>Cloud sign-in, invite code, and the workspace to create or join. Only for a cloud choice.</summary>
    CloudAccount,

    /// <summary>Audience and stage screens on this PC.</summary>
    Displays,

    /// <summary>Theme, media handling, autosave, and update checks.</summary>
    Preferences,

    /// <summary>Optional Sunday Manager sign-in for set-list pulls.</summary>
    SetLists,

    /// <summary>Summary of every choice, and Finish.</summary>
    Review,
}

/// <summary>Where this PC keeps its library.</summary>
public enum WorkspaceChoice
{
    /// <summary>A folder on this PC only.</summary>
    Local,

    /// <summary>Upload the local library as a new cloud workspace.</summary>
    CloudNew,

    /// <summary>Download an existing cloud workspace into a new empty folder.</summary>
    CloudJoin,

    /// <summary>
    /// Keep the active library, which is already bound to a cloud workspace. Offered (and the default) only when the active root has a
    /// binding; then <see cref="Local"/> and <see cref="CloudNew"/> are not offered. No folder move and no cloud call.
    /// </summary>
    CurrentCloud,
}

/// <summary>App theme. Maps to the settings literals <c>system</c>, <c>light</c>, <c>dark</c>.</summary>
public enum OnboardingTheme
{
    System,
    Light,
    Dark,
}

/// <summary>
/// How setup ended on this PC. Setup cannot be skipped, so the only outcome is Completed. A state file with any other value
/// (older builds wrote "Skipped" and "ExistingInstall") does not parse, reads as no state, and setup shows again (I142).
/// </summary>
public enum OnboardingOutcome
{
    /// <summary>The user pressed Finish and every step applied.</summary>
    Completed,
}

/// <summary>Why the current step cannot advance. The message is shown under the step content.</summary>
public enum OnboardingIssueKind
{
    LibraryFolderMissing,
    LibraryFolderInvalid,
    NotSignedIn,
    WorkspaceNameMissing,
    JoinWorkspaceMissing,
    JoinFolderMissing,
    JoinFolderNotEmpty,
    JoinFolderInsideLibrary,

    /// <summary>Local or CloudNew was chosen while the active root is bound to a cloud workspace.</summary>
    AlreadyCloudWorkspace,

    /// <summary>CurrentCloud was chosen while the active root has no binding.</summary>
    NotACloudWorkspace,
}

/// <summary>A blocking problem on one step.</summary>
public sealed record OnboardingIssue(OnboardingIssueKind Kind, string Message);

/// <summary>One connected display, as setup shows it.</summary>
/// <param name="Index">The monitor index that settings store as the monitor id string.</param>
public sealed record OnboardingDisplay(int Index, string Name, int Width, int Height, int X, int Y, bool IsPrimary);

/// <summary>Every answer the dialog collects. Immutable; the view model builds a new one for each check.</summary>
/// <param name="Workspace">Where the library lives.</param>
/// <param name="LocalRoot">The library folder for <see cref="WorkspaceChoice.Local"/> and <see cref="WorkspaceChoice.CloudNew"/>.</param>
/// <param name="CloudWorkspaceName">The name for <see cref="WorkspaceChoice.CloudNew"/>.</param>
/// <param name="JoinWorkspaceId">The workspace for <see cref="WorkspaceChoice.CloudJoin"/>.</param>
/// <param name="JoinFolder">The empty target folder for <see cref="WorkspaceChoice.CloudJoin"/>.</param>
/// <param name="AudienceDisplay">Audience screen monitor index, or null for none.</param>
/// <param name="StageDisplay">Stage screen monitor index, or null for none. Never equal to <paramref name="AudienceDisplay"/>.</param>
public sealed record OnboardingChoices(
    WorkspaceChoice Workspace,
    string LocalRoot,
    string CloudWorkspaceName,
    Guid? JoinWorkspaceId,
    string JoinFolder,
    int? AudienceDisplay,
    int? StageDisplay,
    OnboardingTheme Theme,
    bool ManageMediaAutomatically,
    bool AutoSave,
    bool AutoCheckUpdates);

/// <summary>Facts about the world that validation needs. The view model reads them; the flow never touches disk.</summary>
/// <param name="IsSignedIn">The workspaces account has a live or offline session.</param>
/// <param name="LocalRootIsValidPath">The local root is a rooted, well-formed path.</param>
/// <param name="JoinFolderIsEmptyOrMissing">The join folder does not exist, or exists with no entries.</param>
/// <param name="JoinFolderIsInsideKnownRoot">The join folder is inside, or contains, a known library root.</param>
/// <param name="ActiveRootIsBound">The active library root has a cloud workspace binding on this PC.</param>
public sealed record OnboardingFacts(
    bool IsSignedIn,
    bool LocalRootIsValidPath,
    bool JoinFolderIsEmptyOrMissing,
    bool JoinFolderIsInsideKnownRoot,
    bool ActiveRootIsBound = false);

/// <summary>The end of one Finish attempt. Closed hierarchy.</summary>
public closed record OnboardingApplyResult
{
    /// <summary>Every step applied and the state file says Completed.</summary>
    public sealed record Completed : OnboardingApplyResult;

    /// <summary>
    /// The local steps applied, then the cloud step (convert or join) failed. The state file is unchanged.
    /// The user can retry, or finish as a local workspace.
    /// </summary>
    public sealed record CloudFailed(string Message) : OnboardingApplyResult;
}
