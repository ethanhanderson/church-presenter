using ChurchPresenter.Onboarding.Flow;
using ChurchPresenter.Onboarding.Model;

namespace ChurchPresenter.App.Tests.Onboarding;

[TestClass]
public sealed class OnboardingFlowTests
{
    private static readonly OnboardingFacts Ok = new(true, true, true, false);

    private static OnboardingChoices Choices(
        WorkspaceChoice workspace = WorkspaceChoice.Local,
        string localRoot = @"C:\Library",
        string name = "Church",
        Guid? joinId = null,
        string joinFolder = "") =>
        new(workspace, localRoot, name, joinId, joinFolder, null, null, OnboardingTheme.System, true, true, true);

    [TestMethod]
    [DataRow(WorkspaceChoice.Local, 6)]
    [DataRow(WorkspaceChoice.CloudNew, 7)]
    [DataRow(WorkspaceChoice.CloudJoin, 7)]
    public void StepsFor_orders_steps_and_adds_CloudAccount_only_for_cloud(WorkspaceChoice choice, int count)
    {
        var steps = OnboardingFlow.StepsFor(choice).ToList();
        Assert.HasCount(count, steps);
        Assert.AreEqual(OnboardingStep.Welcome, steps[0]);
        Assert.AreEqual(OnboardingStep.Workspace, steps[1]);
        Assert.AreEqual(OnboardingStep.Review, steps[^1]);
        Assert.AreEqual(choice != WorkspaceChoice.Local, steps.Contains(OnboardingStep.CloudAccount));
        if (choice != WorkspaceChoice.Local)
            Assert.AreEqual(OnboardingStep.CloudAccount, steps[2]);
        Assert.IsLessThan(steps.IndexOf(OnboardingStep.Displays), steps.IndexOf(OnboardingStep.Workspace));
    }

    [TestMethod]
    [DataRow(WorkspaceChoice.Local)]
    [DataRow(WorkspaceChoice.CloudNew)]
    [DataRow(WorkspaceChoice.CloudJoin)]
    public void Next_and_Previous_walk_the_whole_list_without_skipping(WorkspaceChoice choice)
    {
        var steps = OnboardingFlow.StepsFor(choice);
        for (var i = 0; i < steps.Count; i++)
        {
            Assert.AreEqual(i + 1 < steps.Count ? steps[i + 1] : null, OnboardingFlow.Next(steps[i], choice));
            Assert.AreEqual(i > 0 ? steps[i - 1] : null, OnboardingFlow.Previous(steps[i], choice));
        }
    }

    [TestMethod]
    public void Next_after_Review_and_Previous_before_Welcome_are_null()
    {
        Assert.IsNull(OnboardingFlow.Next(OnboardingStep.Review, WorkspaceChoice.Local));
        Assert.IsNull(OnboardingFlow.Previous(OnboardingStep.Welcome, WorkspaceChoice.CloudNew));
    }

    [TestMethod]
    public void Next_and_Previous_throw_ArgumentException_for_CloudAccount_on_Local()
    {
        Assert.ThrowsExactly<ArgumentException>(() => OnboardingFlow.Next(OnboardingStep.CloudAccount, WorkspaceChoice.Local));
        Assert.ThrowsExactly<ArgumentException>(() => OnboardingFlow.Previous(OnboardingStep.CloudAccount, WorkspaceChoice.Local));
    }

    [TestMethod]
    public void Validate_and_FirstBlocked_throw_for_null_arguments()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => OnboardingFlow.Validate(OnboardingStep.Workspace, null!, Ok));
        Assert.ThrowsExactly<ArgumentNullException>(() => OnboardingFlow.Validate(OnboardingStep.Workspace, Choices(), null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => OnboardingFlow.FirstBlocked(null!, Ok));
        Assert.ThrowsExactly<ArgumentNullException>(() => OnboardingFlow.FirstBlocked(Choices(), null!));
    }

    [TestMethod]
    [DataRow(WorkspaceChoice.Local)]
    [DataRow(WorkspaceChoice.CloudNew)]
    public void Validate_Workspace_blank_root_gives_LibraryFolderMissing(WorkspaceChoice choice)
    {
        var issue = OnboardingFlow.Validate(OnboardingStep.Workspace, Choices(choice, localRoot: "  "), Ok);
        Assert.AreEqual(OnboardingIssueKind.LibraryFolderMissing, issue?.Kind);
        Assert.AreEqual("Choose a folder for your library.", issue?.Message);
    }

    [TestMethod]
    public void Validate_Workspace_invalid_path_gives_LibraryFolderInvalid()
    {
        var issue = OnboardingFlow.Validate(OnboardingStep.Workspace, Choices(localRoot: "relative"), Ok with { LocalRootIsValidPath = false });
        Assert.AreEqual(OnboardingIssueKind.LibraryFolderInvalid, issue?.Kind);
    }

    [TestMethod]
    public void Validate_Workspace_CloudJoin_is_not_checked()
    {
        var issue = OnboardingFlow.Validate(OnboardingStep.Workspace, Choices(WorkspaceChoice.CloudJoin, localRoot: ""), Ok with { LocalRootIsValidPath = false });
        Assert.IsNull(issue);
    }

    [TestMethod]
    public void Validate_CloudAccount_not_signed_in_gives_NotSignedIn_before_other_checks()
    {
        var issue = OnboardingFlow.Validate(OnboardingStep.CloudAccount, Choices(WorkspaceChoice.CloudNew, name: ""), Ok with { IsSignedIn = false });
        Assert.AreEqual(OnboardingIssueKind.NotSignedIn, issue?.Kind);
        Assert.AreEqual("Sign in to continue.", issue?.Message);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("   ")]
    public void Validate_CloudAccount_CloudNew_blank_name_gives_WorkspaceNameMissing(string name)
    {
        var issue = OnboardingFlow.Validate(OnboardingStep.CloudAccount, Choices(WorkspaceChoice.CloudNew, name: name), Ok);
        Assert.AreEqual(OnboardingIssueKind.WorkspaceNameMissing, issue?.Kind);
    }

    [TestMethod]
    public void Validate_CloudAccount_CloudNew_with_name_passes()
    {
        Assert.IsNull(OnboardingFlow.Validate(OnboardingStep.CloudAccount, Choices(WorkspaceChoice.CloudNew), Ok));
    }

    [TestMethod(DisplayName = "I142/I137: CloudJoin reports each issue in the contract order")]
    public void Validate_CloudJoin_reports_each_issue_in_order()
    {
        var join = Choices(WorkspaceChoice.CloudJoin, joinId: null, joinFolder: "");
        Assert.AreEqual(OnboardingIssueKind.JoinWorkspaceMissing, OnboardingFlow.Validate(OnboardingStep.CloudAccount, join, Ok)?.Kind);

        join = join with { JoinWorkspaceId = Guid.NewGuid() };
        Assert.AreEqual(OnboardingIssueKind.JoinFolderMissing, OnboardingFlow.Validate(OnboardingStep.CloudAccount, join, Ok)?.Kind);

        join = join with { JoinFolder = @"C:\Join" };
        var both = Ok with { JoinFolderIsEmptyOrMissing = false, JoinFolderIsInsideKnownRoot = true };
        Assert.AreEqual(OnboardingIssueKind.JoinFolderNotEmpty, OnboardingFlow.Validate(OnboardingStep.CloudAccount, join, both)?.Kind);

        var inside = Ok with { JoinFolderIsInsideKnownRoot = true };
        Assert.AreEqual(OnboardingIssueKind.JoinFolderInsideLibrary, OnboardingFlow.Validate(OnboardingStep.CloudAccount, join, inside)?.Kind);
        Assert.IsNull(OnboardingFlow.Validate(OnboardingStep.CloudAccount, join, Ok));
    }

    [TestMethod]
    [DataRow(OnboardingStep.Welcome)]
    [DataRow(OnboardingStep.Displays)]
    [DataRow(OnboardingStep.Preferences)]
    [DataRow(OnboardingStep.SetLists)]
    [DataRow(OnboardingStep.Review)]
    public void Validate_other_steps_are_never_blocked(OnboardingStep step)
    {
        var worst = new OnboardingFacts(false, false, false, true);
        Assert.IsNull(OnboardingFlow.Validate(step, Choices(WorkspaceChoice.CloudJoin, localRoot: ""), worst));
    }

    [TestMethod]
    public void FirstBlocked_returns_null_when_all_pass()
    {
        Assert.IsNull(OnboardingFlow.FirstBlocked(Choices(), Ok));
    }

    [TestMethod]
    public void FirstBlocked_returns_the_first_failing_step_in_step_order()
    {
        var choices = Choices(WorkspaceChoice.CloudNew, localRoot: "", name: "");
        var result = OnboardingFlow.FirstBlocked(choices, Ok with { IsSignedIn = false });
        Assert.AreEqual(OnboardingStep.Workspace, result?.Step);
        Assert.AreEqual(OnboardingIssueKind.LibraryFolderMissing, result?.Issue.Kind);

        result = OnboardingFlow.FirstBlocked(choices with { LocalRoot = @"C:\Library" }, Ok with { IsSignedIn = false });
        Assert.AreEqual(OnboardingStep.CloudAccount, result?.Step);
        Assert.AreEqual(OnboardingIssueKind.NotSignedIn, result?.Issue.Kind);
    }

    [TestMethod]
    public void StepsFor_CurrentCloud_is_the_Local_list()
    {
        CollectionAssert.AreEqual(
            OnboardingFlow.StepsFor(WorkspaceChoice.Local).ToList(),
            OnboardingFlow.StepsFor(WorkspaceChoice.CurrentCloud).ToList());
    }

    [TestMethod]
    [DataRow(WorkspaceChoice.Local)]
    [DataRow(WorkspaceChoice.CloudNew)]
    public void Validate_Workspace_bound_root_gives_AlreadyCloudWorkspace_before_other_checks(WorkspaceChoice choice)
    {
        var issue = OnboardingFlow.Validate(OnboardingStep.Workspace, Choices(choice, localRoot: ""), Ok with { ActiveRootIsBound = true });
        Assert.AreEqual(OnboardingIssueKind.AlreadyCloudWorkspace, issue?.Kind);
        Assert.AreEqual("This library is already a cloud workspace. Keep it, or join a different one.", issue?.Message);
    }

    [TestMethod]
    public void Validate_Workspace_CurrentCloud_unbound_gives_NotACloudWorkspace()
    {
        var issue = OnboardingFlow.Validate(OnboardingStep.Workspace, Choices(WorkspaceChoice.CurrentCloud), Ok);
        Assert.AreEqual(OnboardingIssueKind.NotACloudWorkspace, issue?.Kind);
        Assert.AreEqual("This library is not a cloud workspace. Choose where your library lives.", issue?.Message);
    }

    [TestMethod]
    public void Validate_Workspace_CurrentCloud_bound_passes_and_CloudJoin_passes_when_bound()
    {
        var bound = Ok with { ActiveRootIsBound = true };
        Assert.IsNull(OnboardingFlow.Validate(OnboardingStep.Workspace, Choices(WorkspaceChoice.CurrentCloud, localRoot: ""), bound));
        Assert.IsNull(OnboardingFlow.Validate(OnboardingStep.Workspace, Choices(WorkspaceChoice.CloudJoin), bound));
        Assert.IsNull(OnboardingFlow.FirstBlocked(Choices(WorkspaceChoice.CurrentCloud), bound));
    }
}
