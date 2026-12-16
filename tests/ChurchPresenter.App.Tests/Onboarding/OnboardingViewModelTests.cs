using ChurchPresenter.App.Tests.TestSupport.Fakes;
using ChurchPresenter.Cloud.Model;
using ChurchPresenter.Cloud.Remote;
using ChurchPresenter.Cloud.Workspaces;
using ChurchPresenter.Models.Settings;
using ChurchPresenter.Onboarding;
using ChurchPresenter.Onboarding.Apply;
using ChurchPresenter.Onboarding.Model;
using ChurchPresenter.Onboarding.State;

namespace ChurchPresenter.App.Tests.Onboarding;

[TestClass]
public sealed class OnboardingViewModelTests
{
    private const string Active = @"C:\Library";

    private readonly OnboardingFakes _fakes = new();
    private readonly FakeSettingsService _settings = new() { Settings = new AppSettingsDto() };
    private readonly FakeContentDirectoryService _directories = new() { GetDocumentsDataDirectoryHandler = () => Active };
    private readonly List<OnboardingOutcome> _closed = [];

    private OnboardingViewModel NewViewModel(IOnboardingHost? host = null, OnboardingCloud? cloud = null, IOnboardingStateStore? state = null)
    {
        host ??= _fakes.Host;
        cloud ??= _fakes.Cloud;
        var applier = new OnboardingApplier(host, cloud, state ?? _fakes.State, TimeProvider.System);
        var vm = new OnboardingViewModel(host, cloud, applier, _settings, _directories);
        vm.CloseRequested += (_, outcome) => _closed.Add(outcome);
        return vm;
    }

    private async Task<OnboardingViewModel> LoadedAsync()
    {
        var vm = NewViewModel();
        await vm.LoadAsync();
        return vm;
    }

    private static CloudWorkspaceSummary Summary(string name, long bytes = 0, int devices = 1) =>
        new(Guid.NewGuid(), name, CloudRole.Admin, DateTimeOffset.UnixEpoch, bytes, devices);

    private void SignInWorkspaces(string email = "a@b.c") =>
        _fakes.WorkspacesAuth.State = new CloudAccountState.SignedIn(Guid.NewGuid(), email);

    private static string CloudText(CloudFailure failure, bool transfer = false) => CloudFailureMessages.Describe(failure, transfer);

    private bool Applied() => _fakes.Calls.Any(c =>
        c.StartsWith("Host.SaveSettings", StringComparison.Ordinal)
        || c.StartsWith("Host.ChangeLibraryRoot", StringComparison.Ordinal)
        || c.StartsWith("Service.", StringComparison.Ordinal)
        || c.StartsWith("State.Write", StringComparison.Ordinal));

    [TestMethod]
    public async Task Load_fills_the_properties_from_settings_and_the_host()
    {
        _fakes.Host.Displays.Add(new OnboardingDisplay(1, "Main", 1920, 1080, 0, 0, true));
        _fakes.Host.Displays.Add(new OnboardingDisplay(2, "Hall", 1920, 1080, 1920, 0, false));
        _settings.Settings.Theme = "dark";
        _settings.Settings.Updates.AutoCheck = false;
        _settings.Settings.Output.AudienceMonitorIds = ["2"];
        _settings.Settings.Output.StageMonitorIds = ["1"];

        var vm = await LoadedAsync();

        Assert.AreEqual(Active, vm.ActiveRoot);
        Assert.AreEqual(Active, vm.LocalRoot);
        Assert.AreEqual(WorkspaceChoice.Local, vm.Workspace);
        Assert.AreEqual(OnboardingTheme.Dark, vm.Theme);
        Assert.IsFalse(vm.AutoCheckUpdates);
        Assert.AreEqual(2, vm.AudienceDisplay);
        Assert.AreEqual(1, vm.StageDisplay);
        Assert.HasCount(2, vm.Displays);
        Assert.AreEqual(OnboardingStep.Welcome, vm.CurrentStep);
        Assert.DoesNotContain("Host.PreviewTheme(Dark)", _fakes.Calls);
        Assert.IsFalse(vm.IsSignedIn);
    }

    [TestMethod]
    public async Task Load_reads_both_sign_in_states_and_lists_joinable_workspaces_not_on_this_pc()
    {
        SignInWorkspaces("grace@example.org");
        _fakes.SundayManagerAuth.State = new CloudAccountState.Offline(Guid.NewGuid(), "sm@example.org");
        var shown = Summary("Grace", 120L * 1024 * 1024, 3);
        var onThisPc = Summary("Local copy");
        _fakes.Api.Workspaces.AddRange([shown, onThisPc]);
        _fakes.Catalog.Local.Add(new LocalWorkspaceSummary(@"C:\Other", "Other", new CloudWorkspaceBinding(@"C:\Other", onThisPc.Id, "Local copy", DateTimeOffset.UnixEpoch)));

        var vm = await LoadedAsync();

        Assert.IsTrue(vm.IsSignedIn);
        Assert.AreEqual("grace@example.org", vm.AccountEmail);
        Assert.IsTrue(vm.IsSundayManagerSignedIn);
        Assert.AreEqual("sm@example.org", vm.SundayManagerEmail);
        Assert.HasCount(1, vm.JoinableWorkspaces);
        Assert.AreEqual(shown.Id, vm.JoinableWorkspaces[0].Id);
        Assert.AreEqual("Admin \u00B7 3 devices \u00B7 120 MB", vm.JoinableWorkspaces[0].Detail);
    }

    [TestMethod]
    [DataRow(WorkspaceChoice.Local, 6)]
    [DataRow(WorkspaceChoice.CloudNew, 7)]
    [DataRow(WorkspaceChoice.CloudJoin, 7)]
    public async Task Steps_rebuild_for_each_workspace_choice(WorkspaceChoice choice, int count)
    {
        var vm = await LoadedAsync();

        vm.Workspace = choice;

        Assert.HasCount(count, vm.Steps);
        Assert.AreEqual(choice != WorkspaceChoice.Local, vm.Steps.Any(s => s.Step == OnboardingStep.CloudAccount));
        CollectionAssert.AreEqual(Enumerable.Range(1, count).ToList(), vm.Steps.Select(s => s.Number).ToList());
        Assert.AreEqual(choice == WorkspaceChoice.CloudJoin, vm.SharedPreferencesComeFromWorkspace);
    }

    [TestMethod]
    public async Task Step_states_follow_the_current_step()
    {
        var vm = await LoadedAsync();

        vm.GoToCommand.Execute(OnboardingStep.Displays);

        CollectionAssert.AreEqual(
            new[]
            {
                OnboardingStepState.Done, OnboardingStepState.Done, OnboardingStepState.Current,
                OnboardingStepState.Upcoming, OnboardingStepState.Upcoming, OnboardingStepState.Upcoming,
            },
            vm.Steps.Select(s => s.State).ToList());
    }

    [TestMethod]
    public async Task Next_text_changes_on_welcome_and_review()
    {
        var vm = await LoadedAsync();
        Assert.AreEqual("Get started", vm.NextText);

        vm.GoToCommand.Execute(OnboardingStep.Displays);
        Assert.AreEqual("Next", vm.NextText);

        vm.GoToCommand.Execute(OnboardingStep.Review);
        Assert.AreEqual("Finish setup", vm.NextText);
    }

    [TestMethod]
    public async Task Next_is_blocked_by_an_issue_then_allowed()
    {
        var vm = await LoadedAsync();
        await vm.NextCommand.ExecuteAsync(null);
        Assert.AreEqual(OnboardingStep.Workspace, vm.CurrentStep);

        vm.LocalRoot = string.Empty;
        await vm.NextCommand.ExecuteAsync(null);

        Assert.AreEqual(OnboardingStep.Workspace, vm.CurrentStep);
        Assert.AreNotEqual(string.Empty, vm.IssueText);

        vm.LocalRoot = @"C:\Other Library";
        await vm.NextCommand.ExecuteAsync(null);

        Assert.AreEqual(OnboardingStep.Displays, vm.CurrentStep);
        Assert.AreEqual(string.Empty, vm.IssueText);
    }

    [TestMethod]
    public async Task Back_moves_and_clears_the_issue_and_stops_on_welcome()
    {
        var vm = await LoadedAsync();
        await vm.NextCommand.ExecuteAsync(null);
        vm.IssueText = "Something";

        vm.BackCommand.Execute(null);

        Assert.AreEqual(OnboardingStep.Welcome, vm.CurrentStep);
        Assert.AreEqual(string.Empty, vm.IssueText);
        Assert.IsFalse(vm.CanGoBack);

        vm.BackCommand.Execute(null);
        Assert.AreEqual(OnboardingStep.Welcome, vm.CurrentStep);
    }

    [TestMethod]
    public async Task GoTo_moves_only_to_a_step_in_the_list_and_clears_the_issue()
    {
        var vm = await LoadedAsync();
        vm.IssueText = "Something";

        vm.GoToCommand.Execute(OnboardingStep.CloudAccount);
        Assert.AreEqual(OnboardingStep.Welcome, vm.CurrentStep);
        Assert.AreEqual("Something", vm.IssueText);

        vm.GoToCommand.Execute(OnboardingStep.Preferences);
        Assert.AreEqual(OnboardingStep.Preferences, vm.CurrentStep);
        Assert.AreEqual(string.Empty, vm.IssueText);
    }

    [TestMethod]
    public async Task Review_builds_a_summary_line_for_each_choice()
    {
        var vm = await LoadedAsync();

        vm.GoToCommand.Execute(OnboardingStep.Review);

        Assert.HasCount(7, vm.Summary);
        Assert.AreEqual(@"On this PC " + "\u2014" + @" C:\Library", vm.Summary[0].Value);
        Assert.AreEqual("None", vm.Summary.Single(l => l.Label == "Screens").Value);
        Assert.AreEqual("Not connected", vm.Summary.Single(l => l.Label == "Sunday Manager").Value);
        Assert.AreEqual(OnboardingStep.SetLists, vm.Summary.Single(l => l.Label == "Sunday Manager").Step);
    }

    [TestMethod(DisplayName = "I142: ReportCloseBlocked explains why, changes no state, and calls no host save")]
    public async Task ReportCloseBlocked_sets_IssueText_and_writes_nothing()
    {
        var vm = await LoadedAsync();
        var callsBefore = _fakes.Calls.Count;

        vm.ReportCloseBlocked();

        StringAssert.Contains(vm.IssueText, "Finish setup");
        Assert.IsNull(_fakes.State.Stored);
        Assert.IsEmpty(_closed);
        Assert.AreEqual(callsBefore, _fakes.Calls.Count);
        Assert.IsFalse(_fakes.Calls.Any(c => c.StartsWith("Host.SaveSettings", StringComparison.Ordinal)));
    }

    [TestMethod(DisplayName = "I142: ReportCloseBlocked after close does nothing")]
    public async Task ReportCloseBlocked_after_close_does_nothing()
    {
        var vm = await LoadedAsync();
        vm.GoToCommand.Execute(OnboardingStep.Review);
        await vm.NextCommand.ExecuteAsync(null);
        Assert.HasCount(1, _closed);
        vm.IssueText = string.Empty;

        vm.ReportCloseBlocked();

        Assert.AreEqual(string.Empty, vm.IssueText);
        Assert.HasCount(1, _closed);
    }

    [TestMethod(DisplayName = "I142: setup has no skip command")]
    public void ViewModel_has_no_skip_command()
    {
        var names = typeof(OnboardingViewModel).GetProperties().Select(p => p.Name);
        Assert.IsFalse(names.Any(n => n.EndsWith("SkipCommand", StringComparison.Ordinal)));
    }

    [TestMethod]
    public async Task Theme_change_previews_on_the_host()
    {
        var vm = await LoadedAsync();

        vm.Theme = OnboardingTheme.Light;

        Assert.AreEqual(OnboardingTheme.Light, _fakes.Host.PreviewedTheme);
    }

    [TestMethod]
    public async Task FinishLocal_applies_in_order_and_closes_as_completed()
    {
        var vm = await LoadedAsync();
        vm.LocalRoot = @"C:\New";

        await vm.FinishLocalCommand.ExecuteAsync(null);

        CollectionAssert.AreEqual(
            new[] { @"Host.ChangeLibraryRoot(C:\New)", "Host.SaveSettings()", "State.Write(Completed)" },
            _fakes.Calls);
        CollectionAssert.AreEqual(new[] { OnboardingOutcome.Completed }, _closed);
        Assert.IsFalse(vm.IsApplying);
    }

    [TestMethod]
    public async Task Finish_of_a_new_cloud_workspace_reports_progress_and_completes()
    {
        SignInWorkspaces();
        var vm = await LoadedAsync();
        vm.Workspace = WorkspaceChoice.CloudNew;
        vm.GoToCommand.Execute(OnboardingStep.Review);

        await vm.NextCommand.ExecuteAsync(null);

        CollectionAssert.AreEqual(
            new[] { "Host.SaveSettings()", "Service.Convert(Library)", "State.Write(Completed)" },
            _fakes.Calls);
        Assert.AreEqual("Uploading 1 of 1 file", vm.ApplyText);
        Assert.AreEqual(100d, vm.ApplyPercent);
        CollectionAssert.AreEqual(new[] { OnboardingOutcome.Completed }, _closed);
    }

    [TestMethod]
    public async Task Cloud_failure_keeps_the_dialog_open_then_FinishLocal_closes()
    {
        SignInWorkspaces();
        var vm = await LoadedAsync();
        vm.Workspace = WorkspaceChoice.CloudNew;
        vm.GoToCommand.Execute(OnboardingStep.Review);
        _fakes.Service.Error = new CloudException(new CloudFailure.Forbidden());

        await vm.NextCommand.ExecuteAsync(null);

        Assert.AreEqual(CloudText(new CloudFailure.Forbidden(), transfer: true), vm.ApplyError);
        Assert.AreEqual(OnboardingStep.Review, vm.CurrentStep);
        Assert.IsEmpty(_closed);
        Assert.IsNull(_fakes.State.Stored);
        Assert.IsFalse(vm.IsApplying);

        await vm.FinishLocalCommand.ExecuteAsync(null);

        CollectionAssert.AreEqual(new[] { OnboardingOutcome.Completed }, _closed);
        Assert.AreEqual(OnboardingOutcome.Completed, _fakes.State.Stored!.Outcome);
    }

    [TestMethod]
    public async Task Finish_jumps_to_the_first_blocked_step()
    {
        var vm = await LoadedAsync();
        vm.Workspace = WorkspaceChoice.CloudNew;
        vm.GoToCommand.Execute(OnboardingStep.Review);

        await vm.NextCommand.ExecuteAsync(null);

        Assert.AreEqual(OnboardingStep.CloudAccount, vm.CurrentStep);
        Assert.AreEqual("Sign in to continue.", vm.IssueText);
        Assert.IsFalse(Applied());
        Assert.IsEmpty(_closed);
    }

    [TestMethod(DisplayName = "I142: Setup applies nothing before Finish")]
    public async Task Nothing_applies_before_finish()
    {
        _fakes.Api.Invites["code"] = Summary("Grace");
        _fakes.Api.Workspaces.Add(Summary("Other"));
        SignInWorkspaces();
        var vm = await LoadedAsync();
        _fakes.Host.Displays.Add(new OnboardingDisplay(1, "Main", 1, 1, 0, 0, true));

        vm.Theme = OnboardingTheme.Dark;
        vm.LocalRoot = @"C:\Elsewhere";
        vm.AssignAudienceCommand.Execute(1);
        await vm.AcceptInviteCommand.ExecuteAsync("code");
        await vm.SignOutCommand.ExecuteAsync(null);
        await vm.SundayManagerSignInCommand.ExecuteAsync("pw");
        for (var i = 0; i < 5; i++)
            await vm.NextCommand.ExecuteAsync(null);

        Assert.IsFalse(Applied());
        Assert.IsEmpty(_closed);
    }

    [TestMethod(DisplayName = "I142: CloseRequested fires once even when Finish and FinishLocal both run")]
    public async Task Close_fires_once()
    {
        var vm = await LoadedAsync();
        vm.GoToCommand.Execute(OnboardingStep.Review);

        await vm.NextCommand.ExecuteAsync(null);
        await vm.FinishLocalCommand.ExecuteAsync(null);

        CollectionAssert.AreEqual(new[] { OnboardingOutcome.Completed }, _closed);
    }

    [TestMethod]
    public async Task Join_suggests_a_folder_and_follows_the_selected_workspace_until_edited()
    {
        SignInWorkspaces();
        var grace = Summary("Grace");
        var hope = Summary("Hope");
        _fakes.Api.Workspaces.AddRange([grace, hope]);
        var vm = await LoadedAsync();

        vm.Workspace = WorkspaceChoice.CloudJoin;
        StringAssert.StartsWith(Path.GetFileName(vm.JoinFolder), "Church Presenter - Cloud workspace");

        vm.SelectedJoinWorkspace = vm.JoinableWorkspaces.Single(w => w.Id == grace.Id);
        StringAssert.StartsWith(Path.GetFileName(vm.JoinFolder), "Church Presenter - Grace");

        vm.JoinFolder = @"C:\My Own Folder";
        vm.SelectedJoinWorkspace = vm.JoinableWorkspaces.Single(w => w.Id == hope.Id);
        Assert.AreEqual(@"C:\My Own Folder", vm.JoinFolder);
    }

    [TestMethod]
    public async Task Join_is_blocked_when_the_folder_overlaps_a_known_root()
    {
        SignInWorkspaces();
        var grace = Summary("Grace");
        _fakes.Api.Workspaces.Add(grace);
        var vm = await LoadedAsync();
        vm.Workspace = WorkspaceChoice.CloudJoin;
        vm.SelectedJoinWorkspace = vm.JoinableWorkspaces.Single();
        vm.JoinFolder = @"C:\Library\Inside";
        vm.GoToCommand.Execute(OnboardingStep.CloudAccount);

        await vm.NextCommand.ExecuteAsync(null);

        Assert.AreEqual(OnboardingStep.CloudAccount, vm.CurrentStep);
        Assert.AreNotEqual(string.Empty, vm.IssueText);
    }

    [TestMethod]
    public async Task New_cloud_workspace_takes_the_root_folder_name_when_blank()
    {
        var vm = await LoadedAsync();
        vm.CloudWorkspaceName = string.Empty;
        vm.LocalRoot = @"C:\Songs Of Praise";

        vm.Workspace = WorkspaceChoice.CloudNew;

        Assert.AreEqual("Songs Of Praise", vm.CloudWorkspaceName);
    }

    [TestMethod]
    public async Task AcceptInvite_selects_the_accepted_workspace()
    {
        SignInWorkspaces();
        var grace = Summary("Grace");
        _fakes.Api.Invites["abc"] = grace;
        var vm = await LoadedAsync();

        await vm.AcceptInviteCommand.ExecuteAsync(" abc ");

        Assert.Contains("Api.AcceptInvite(abc)", _fakes.Calls);
        Assert.AreEqual(grace.Id, vm.SelectedJoinWorkspace?.Id);
        Assert.AreEqual("You joined Grace. It is selected below.", vm.AccountMessage);
        Assert.IsFalse(vm.IsBusy);
    }

    [TestMethod]
    public async Task AcceptInvite_with_a_bad_code_shows_the_failure_text()
    {
        SignInWorkspaces();
        var vm = await LoadedAsync();

        await vm.AcceptInviteCommand.ExecuteAsync("nope");

        Assert.AreEqual(CloudText(new CloudFailure.InvalidArgument()), vm.AccountMessage);
        Assert.IsNull(vm.SelectedJoinWorkspace);
    }

    [TestMethod]
    public async Task SignIn_error_shows_the_failure_text_and_stays_signed_out()
    {
        var vm = await LoadedAsync();
        vm.AccountEmail = " a@b.c ";
        _fakes.WorkspacesAuth.Error = new CloudException(new CloudFailure.Offline());

        await vm.SignInCommand.ExecuteAsync("pw");

        Assert.AreEqual(CloudText(new CloudFailure.Offline()), vm.AccountMessage);
        Assert.IsFalse(vm.IsSignedIn);
        Assert.IsFalse(vm.IsBusy);
        Assert.Contains("workspaces.SignIn(a@b.c)", _fakes.Calls);
    }

    [TestMethod]
    public async Task SignIn_success_refreshes_the_account_and_workspaces()
    {
        _fakes.Api.Workspaces.Add(Summary("Grace"));
        var vm = await LoadedAsync();
        vm.AccountEmail = "a@b.c";

        await vm.SignInCommand.ExecuteAsync("pw");

        Assert.IsTrue(vm.IsSignedIn);
        Assert.HasCount(1, vm.JoinableWorkspaces);
        Assert.AreEqual(string.Empty, vm.AccountMessage);
    }

    [TestMethod]
    public async Task SignOut_clears_the_workspace_list_and_selection()
    {
        SignInWorkspaces();
        _fakes.Api.Workspaces.Add(Summary("Grace"));
        var vm = await LoadedAsync();
        vm.SelectedJoinWorkspace = vm.JoinableWorkspaces[0];

        await vm.SignOutCommand.ExecuteAsync(null);

        Assert.IsFalse(vm.IsSignedIn);
        Assert.IsEmpty(vm.JoinableWorkspaces);
        Assert.IsNull(vm.SelectedJoinWorkspace);
    }

    [TestMethod]
    public async Task Blank_email_shows_a_message_and_calls_nothing()
    {
        var vm = await LoadedAsync();
        vm.AccountEmail = "  ";

        await vm.SignInCommand.ExecuteAsync("pw");
        Assert.AreEqual("Enter your email address.", vm.AccountMessage);

        vm.AccountMessage = string.Empty;
        await vm.SendCodeCommand.ExecuteAsync(null);
        Assert.AreEqual("Enter your email address.", vm.AccountMessage);

        vm.SundayManagerEmail = string.Empty;
        await vm.SundayManagerSignInCommand.ExecuteAsync("pw");
        Assert.AreEqual("Enter your email address.", vm.SundayManagerMessage);
        Assert.IsEmpty(_fakes.Calls);
    }

    [TestMethod]
    public async Task Code_sign_in_sends_then_verifies()
    {
        var vm = await LoadedAsync();
        vm.AccountEmail = "a@b.c";

        await vm.SendCodeCommand.ExecuteAsync(null);
        Assert.IsTrue(vm.IsCodeSent);
        Assert.AreEqual("We sent a code to a@b.c.", vm.AccountMessage);

        await vm.VerifyCodeCommand.ExecuteAsync(" 123456 ");

        Assert.Contains("workspaces.Verify(a@b.c,123456)", _fakes.Calls);
        Assert.IsTrue(vm.IsSignedIn);
    }

    [TestMethod]
    public async Task Sunday_manager_signs_in_and_out_with_its_own_message()
    {
        var vm = await LoadedAsync();
        vm.SundayManagerEmail = "sm@example.org";

        await vm.SundayManagerSignInCommand.ExecuteAsync("pw");
        Assert.IsTrue(vm.IsSundayManagerSignedIn);
        Assert.Contains("sundayManager.SignIn(sm@example.org)", _fakes.Calls);

        await vm.SundayManagerSignOutCommand.ExecuteAsync(null);
        Assert.IsFalse(vm.IsSundayManagerSignedIn);

        _fakes.SundayManagerAuth.Error = new CloudException(new CloudFailure.Offline());
        await vm.SundayManagerSignInCommand.ExecuteAsync("pw");
        Assert.AreEqual(CloudText(new CloudFailure.Offline()), vm.SundayManagerMessage);
        Assert.AreEqual(string.Empty, vm.AccountMessage);
    }

    [TestMethod]
    public async Task Audience_and_stage_never_share_a_display()
    {
        var vm = await LoadedAsync();

        vm.AssignAudienceCommand.Execute(1);
        vm.AssignStageCommand.Execute(1);
        Assert.IsNull(vm.AudienceDisplay);
        Assert.AreEqual(1, vm.StageDisplay);

        vm.AssignAudienceCommand.Execute(1);
        Assert.AreEqual(1, vm.AudienceDisplay);
        Assert.IsNull(vm.StageDisplay);

        vm.AssignStageCommand.Execute(2);
        Assert.AreEqual(1, vm.AudienceDisplay);
        Assert.AreEqual(2, vm.StageDisplay);
    }

    [TestMethod]
    public async Task Identify_toggles_on_the_host()
    {
        var vm = await LoadedAsync();

        vm.IdentifyCommand.Execute(3);

        CollectionAssert.AreEqual(new[] { "Host.ToggleIdentify(3)" }, _fakes.Calls);
    }

    private const string GenericFailureText = "Setup could not finish. Check the library folder and try again.";

    [TestMethod(DisplayName = "I142: Back and Next do nothing while a step check runs")]
    public async Task Commands_are_disabled_while_Finish_checks_the_step()
    {
        var gate = new TaskCompletionSource();
        var catalog = new GatedCatalog();
        var vm = NewViewModel(cloud: _fakes.Cloud with { Catalog = catalog });
        await vm.LoadAsync();
        vm.JoinFolder = @"C:\Join";
        vm.GoToCommand.Execute(OnboardingStep.Review);
        catalog.Gate = gate;

        var finish = vm.NextCommand.ExecuteAsync(null);

        Assert.IsFalse(finish.IsCompleted);
        Assert.IsFalse(vm.NextCommand.CanExecute(null));
        Assert.IsFalse(vm.BackCommand.CanExecute(null));
        Assert.IsFalse(vm.CanGoBack);
        vm.BackCommand.Execute(null);
        Assert.AreEqual(OnboardingStep.Review, vm.CurrentStep);
        Assert.IsEmpty(_closed);
        Assert.IsNull(_fakes.State.Stored);

        gate.SetResult();
        await finish;

        CollectionAssert.AreEqual(new[] { OnboardingOutcome.Completed }, _closed);
        Assert.AreEqual(1, _fakes.Calls.Count(c => c.StartsWith("State.Write", StringComparison.Ordinal)));
        Assert.AreEqual(OnboardingOutcome.Completed, _fakes.State.Stored!.Outcome);
    }

    [TestMethod(DisplayName = "I142: a generic apply failure says nothing about what changed, is not a cloud failure, and refreshes ActiveRoot")]
    public async Task Generic_apply_failure_is_not_a_cloud_failure_and_refreshes_the_active_root()
    {
        var host = new WrapperHost(_fakes.Host) { ChangeError = new IOException("disk") };
        var vm = NewViewModel(host: host);
        await vm.LoadAsync();
        vm.LocalRoot = @"C:\New";
        vm.GoToCommand.Execute(OnboardingStep.Review);
        _directories.GetDocumentsDataDirectoryHandler = () => @"C:\Moved";

        await vm.NextCommand.ExecuteAsync(null);

        Assert.AreEqual(GenericFailureText, vm.ApplyError);
        Assert.IsFalse(vm.IsCloudFailure);
        Assert.AreEqual(@"C:\Moved", vm.ActiveRoot);
        Assert.IsEmpty(_closed);
        Assert.IsFalse(vm.IsApplying);
    }

    [TestMethod(DisplayName = "I142: a cloud apply failure sets IsCloudFailure and a retry that succeeds clears it")]
    public async Task Cloud_apply_failure_sets_IsCloudFailure()
    {
        SignInWorkspaces();
        var vm = await LoadedAsync();
        vm.Workspace = WorkspaceChoice.CloudNew;
        vm.GoToCommand.Execute(OnboardingStep.Review);
        _fakes.Service.Error = new CloudException(new CloudFailure.Forbidden());

        await vm.NextCommand.ExecuteAsync(null);
        Assert.IsTrue(vm.IsCloudFailure);

        _fakes.Service.Error = null;
        await vm.NextCommand.ExecuteAsync(null);

        Assert.IsFalse(vm.IsCloudFailure);
        Assert.AreEqual(string.Empty, vm.ApplyError);
    }

    [TestMethod]
    public async Task Identify_swallows_a_host_failure()
    {
        var host = new WrapperHost(_fakes.Host) { IdentifyError = new InvalidOperationException("no labels") };
        var vm = NewViewModel(host: host);
        await vm.LoadAsync();

        vm.IdentifyCommand.Execute(1);

        Assert.IsEmpty(_closed);
    }

    [TestMethod]
    public async Task Next_survives_a_catalog_failure_while_it_lists_known_roots()
    {
        var vm = NewViewModel(cloud: _fakes.Cloud with { Catalog = new GatedCatalog { Error = new UnauthorizedAccessException() } });
        await vm.LoadAsync();
        vm.JoinFolder = @"C:\Join";
        vm.GoToCommand.Execute(OnboardingStep.Review);

        await vm.NextCommand.ExecuteAsync(null);

        CollectionAssert.AreEqual(new[] { OnboardingOutcome.Completed }, _closed);
    }

    [TestMethod(DisplayName = "I142: leaving the Displays step hides the identify labels")]
    public async Task Leaving_displays_hides_identify_labels()
    {
        var vm = await LoadedAsync();
        vm.GoToCommand.Execute(OnboardingStep.Displays);
        _fakes.Calls.Clear();

        vm.GoToCommand.Execute(OnboardingStep.Displays);
        Assert.DoesNotContain("Host.HideIdentify()", _fakes.Calls);

        vm.GoToCommand.Execute(OnboardingStep.Preferences);

        CollectionAssert.AreEqual(new[] { "Host.HideIdentify()" }, _fakes.Calls);
    }

    private sealed class GatedCatalog : IWorkspaceCatalog
    {
        public TaskCompletionSource? Gate { get; set; }

        public Exception? Error { get; set; }

        public async Task<IReadOnlyList<LocalWorkspaceSummary>> ListLocalAsync(CancellationToken cancellationToken = default)
        {
            if (Error is not null)
                throw Error;

            if (Gate is not null)
                await Gate.Task.ConfigureAwait(true);

            return [];
        }

        public Task<IReadOnlyList<CloudWorkspaceSummary>> ListCloudAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task SwitchToAsync(string contentRootPath, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task ForgetLocalAsync(string contentRoot, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }


    private sealed class WrapperHost(IOnboardingHost inner) : IOnboardingHost
    {
        public Exception? ChangeError { get; set; }

        public Exception? IdentifyError { get; set; }

        public IReadOnlyList<OnboardingDisplay> GetDisplays() => inner.GetDisplays();

        public void ToggleIdentify(int displayIndex)
        {
            if (IdentifyError is not null)
                throw IdentifyError;

            inner.ToggleIdentify(displayIndex);
        }

        public void HideIdentify() => inner.HideIdentify();

        public void PreviewTheme(OnboardingTheme theme) => inner.PreviewTheme(theme);

        public Task ChangeLibraryRootAsync(string path, CancellationToken cancellationToken) =>
            ChangeError is null ? inner.ChangeLibraryRootAsync(path, cancellationToken) : Task.FromException(ChangeError);

        public Task SaveSettingsAsync(Action<AppSettingsDto> mutate, CancellationToken cancellationToken) => inner.SaveSettingsAsync(mutate, cancellationToken);
    }

    private void BindActiveRoot(string root = Active, string name = "Team") =>
        _fakes.Catalog.Local.Add(new LocalWorkspaceSummary(root, "x", new CloudWorkspaceBinding(root, Guid.NewGuid(), name, DateTimeOffset.UnixEpoch)));

    [TestMethod]
    public async Task Load_with_a_bound_active_root_selects_CurrentCloud_and_drops_the_CloudAccount_step()
    {
        BindActiveRoot(@"c:\library\");

        var vm = await LoadedAsync();

        Assert.IsTrue(vm.IsActiveRootBound);
        Assert.AreEqual("Team", vm.BoundWorkspaceName);
        Assert.AreEqual(WorkspaceChoice.CurrentCloud, vm.Workspace);
        Assert.AreEqual(Active, vm.LocalRoot);
        Assert.IsFalse(vm.Steps.Any(s => s.Step == OnboardingStep.CloudAccount));
    }

    [TestMethod]
    public async Task Load_with_no_binding_for_the_active_root_stays_Local()
    {
        BindActiveRoot(@"C:\Other");

        var vm = await LoadedAsync();

        Assert.IsFalse(vm.IsActiveRootBound);
        Assert.AreEqual(string.Empty, vm.BoundWorkspaceName);
        Assert.AreEqual(WorkspaceChoice.Local, vm.Workspace);
    }

    [TestMethod]
    public async Task Next_from_Workspace_passes_for_a_bound_root_and_Local_is_refused()
    {
        BindActiveRoot();
        var vm = await LoadedAsync();
        vm.GoToCommand.Execute(OnboardingStep.Workspace);

        await vm.NextCommand.ExecuteAsync(null);
        Assert.AreEqual(OnboardingStep.Displays, vm.CurrentStep);

        vm.GoToCommand.Execute(OnboardingStep.Workspace);
        vm.Workspace = WorkspaceChoice.Local;
        await vm.NextCommand.ExecuteAsync(null);
        Assert.AreEqual(OnboardingStep.Workspace, vm.CurrentStep);
        Assert.AreEqual("This library is already a cloud workspace. Keep it, or join a different one.", vm.IssueText);
    }

    [TestMethod(DisplayName = "I142: Finish of a bound library makes no cloud call and no root move")]
    public async Task Finish_of_CurrentCloud_saves_and_records_only()
    {
        BindActiveRoot();
        var vm = await LoadedAsync();
        vm.GoToCommand.Execute(OnboardingStep.Review);

        await vm.NextCommand.ExecuteAsync(null);

        CollectionAssert.AreEqual(new[] { "Host.SaveSettings()", "State.Write(Completed)" }, _fakes.Calls);
        CollectionAssert.AreEqual(new[] { OnboardingOutcome.Completed }, _closed);
    }

    [TestMethod]
    public async Task Review_summary_names_the_bound_workspace()
    {
        BindActiveRoot();
        var vm = await LoadedAsync();

        vm.GoToCommand.Execute(OnboardingStep.Review);

        Assert.AreEqual("Cloud workspace — Team", vm.Summary.First(l => l.Label == "Library").Value);
        Assert.AreEqual(OnboardingStep.Workspace, vm.Summary.First(l => l.Label == "Library").Step);
    }

    [TestMethod]
    public async Task Load_counts_a_failing_catalog_as_not_bound()
    {
        var cloud = new OnboardingCloud(_fakes.WorkspacesAuth, _fakes.SundayManagerAuth, _fakes.Api, _fakes.Service, new ThrowingCatalog());
        var vm = NewViewModel(cloud: cloud);

        await vm.LoadAsync();

        Assert.IsFalse(vm.IsActiveRootBound);
        Assert.AreEqual(WorkspaceChoice.Local, vm.Workspace);
    }

    private sealed class ThrowingCatalog : IWorkspaceCatalog
    {
        public Task<IReadOnlyList<LocalWorkspaceSummary>> ListLocalAsync(CancellationToken cancellationToken = default) =>
            Task.FromException<IReadOnlyList<LocalWorkspaceSummary>>(new InvalidOperationException("catalog"));

        public Task<IReadOnlyList<CloudWorkspaceSummary>> ListCloudAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task SwitchToAsync(string contentRootPath, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task ForgetLocalAsync(string contentRoot, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }
}
