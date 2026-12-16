using ChurchPresenter.Cloud.Model;
using ChurchPresenter.Cloud.Remote;
using ChurchPresenter.Onboarding.Apply;
using ChurchPresenter.Onboarding.Flow;
using ChurchPresenter.Onboarding.Model;
using ChurchPresenter.Onboarding.State;

namespace ChurchPresenter.App.Tests.Onboarding;

[TestClass]
public sealed class OnboardingApplierTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 16, 12, 0, 0, TimeSpan.Zero);

    private readonly OnboardingFakes _fakes = new();
    private readonly IProgress<CloudTransferProgress> _progress = new Progress<CloudTransferProgress>();

    private OnboardingApplier Applier() => new(_fakes.Host, _fakes.Cloud, _fakes.State, new FixedClock(Now));

    private static OnboardingChoices Choices(WorkspaceChoice workspace, string root = @"C:\New", Guid? joinId = null) =>
        new(workspace, root, "Grace", joinId, @"C:\Join", 1, 2, OnboardingTheme.Dark, false, false, false);

    [TestMethod(DisplayName = "I142: Local with a root change runs move, save, state in order")]
    public async Task Local_with_root_change_runs_in_fixed_order()
    {
        var result = await Applier().ApplyAsync(Choices(WorkspaceChoice.Local), @"C:\Old", _progress);

        Assert.IsInstanceOfType<OnboardingApplyResult.Completed>(result);
        CollectionAssert.AreEqual(
            new[] { @"Host.ChangeLibraryRoot(C:\New)", "Host.SaveSettings()", "State.Write(Completed)" },
            _fakes.Calls);
    }

    [TestMethod(DisplayName = "I142: Local on the same root (any case or trailing slash) skips the move")]
    [DataRow(@"C:\New")]
    [DataRow(@"c:\new\")]
    [DataRow(@"C:\NEW")]
    public async Task Local_with_same_root_skips_the_move(string activeRoot)
    {
        await Applier().ApplyAsync(Choices(WorkspaceChoice.Local), activeRoot, _progress);

        CollectionAssert.AreEqual(new[] { "Host.SaveSettings()", "State.Write(Completed)" }, _fakes.Calls);
    }

    [TestMethod(DisplayName = "I142: CloudNew moves, saves, converts, then writes state")]
    public async Task CloudNew_runs_move_save_convert_state()
    {
        var result = await Applier().ApplyAsync(Choices(WorkspaceChoice.CloudNew), @"C:\Old", _progress);

        Assert.IsInstanceOfType<OnboardingApplyResult.Completed>(result);
        CollectionAssert.AreEqual(
            new[] { @"Host.ChangeLibraryRoot(C:\New)", "Host.SaveSettings()", "Service.Convert(Grace)", "State.Write(Completed)" },
            _fakes.Calls);
    }

    [TestMethod(DisplayName = "I142: CloudJoin saves machine fields, then joins; no root move")]
    public async Task CloudJoin_runs_save_join_state_without_a_root_move()
    {
        var id = Guid.NewGuid();
        var result = await Applier().ApplyAsync(Choices(WorkspaceChoice.CloudJoin, joinId: id), @"C:\Old", _progress);

        Assert.IsInstanceOfType<OnboardingApplyResult.Completed>(result);
        CollectionAssert.AreEqual(
            new[] { "Host.SaveSettings()", $@"Service.Join({id},C:\Join)", "State.Write(Completed)" },
            _fakes.Calls);
        Assert.AreEqual("system", _fakes.Settings.Theme);
        Assert.IsTrue(_fakes.Settings.ManageMediaAutomatically);
        CollectionAssert.AreEqual(new[] { "1" }, _fakes.Settings.Output.AudienceMonitorIds);
    }

    [TestMethod(DisplayName = "I142: a cloud failure keeps local steps applied and writes no state")]
    [DataRow(WorkspaceChoice.CloudNew)]
    [DataRow(WorkspaceChoice.CloudJoin)]
    public async Task Cloud_failure_returns_CloudFailed_and_writes_no_state(WorkspaceChoice workspace)
    {
        _fakes.Service.Error = new CloudException(new CloudFailure.Offline());

        var result = await Applier().ApplyAsync(Choices(workspace, joinId: Guid.NewGuid()), @"C:\Old", _progress);

        var failed = Assert.IsInstanceOfType<OnboardingApplyResult.CloudFailed>(result);
        Assert.AreEqual(CloudFailureMessages.Describe(new CloudFailure.Offline(), isFileTransfer: true), failed.Message);
        Assert.Contains("Host.SaveSettings()", _fakes.Calls);
        Assert.DoesNotContain("State.Write(Completed)", _fakes.Calls);
        Assert.IsNull(_fakes.State.Stored);
    }

    [TestMethod]
    public async Task Cloud_failure_uses_the_file_transfer_text_for_InvalidArgument()
    {
        _fakes.Service.Error = new CloudException(new CloudFailure.InvalidArgument());

        var result = await Applier().ApplyAsync(Choices(WorkspaceChoice.CloudNew), @"C:\New", _progress);

        Assert.AreEqual("File is larger than the cloud limit (50 MB).", Assert.IsInstanceOfType<OnboardingApplyResult.CloudFailed>(result).Message);
    }

    [TestMethod]
    public async Task Other_exceptions_propagate()
    {
        var applier = new OnboardingApplier(_fakes.Host, _fakes.Cloud, new ThrowingStore(), new FixedClock(Now));

        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => applier.ApplyAsync(Choices(WorkspaceChoice.Local), @"C:\New", _progress));
    }

    [TestMethod]
    public async Task Retry_after_a_cloud_failure_runs_the_whole_order_again()
    {
        _fakes.Service.Error = new CloudException(new CloudFailure.Offline());
        await Applier().ApplyAsync(Choices(WorkspaceChoice.CloudNew), @"C:\Old", _progress);
        _fakes.Service.Error = null;
        _fakes.Calls.Clear();

        var result = await Applier().ApplyAsync(Choices(WorkspaceChoice.CloudNew), @"C:\New", _progress);

        Assert.IsInstanceOfType<OnboardingApplyResult.Completed>(result);
        CollectionAssert.AreEqual(new[] { "Host.SaveSettings()", "Service.Convert(Grace)", "State.Write(Completed)" }, _fakes.Calls);
    }

    [TestMethod]
    public async Task State_record_has_current_version_outcome_and_clock_time()
    {
        await Applier().ApplyAsync(Choices(WorkspaceChoice.Local), @"C:\New", _progress);

        Assert.AreEqual(new OnboardingState(OnboardingPolicy.CurrentVersion, OnboardingOutcome.Completed, Now), _fakes.State.Stored);
    }

    [TestMethod(DisplayName = "I142: FinishLocal forces Local, skips the cloud step, and writes Completed")]
    [DataRow(WorkspaceChoice.CloudNew)]
    [DataRow(WorkspaceChoice.CloudJoin)]
    public async Task FinishLocal_runs_move_save_state_only(WorkspaceChoice workspace)
    {
        await Applier().FinishLocalAsync(Choices(workspace, joinId: Guid.NewGuid()), @"C:\Old");

        CollectionAssert.AreEqual(
            new[] { @"Host.ChangeLibraryRoot(C:\New)", "Host.SaveSettings()", "State.Write(Completed)" },
            _fakes.Calls);
        Assert.AreEqual("dark", _fakes.Settings.Theme);
    }


    [TestMethod]
    public void Constructor_and_methods_throw_for_null_arguments()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new OnboardingApplier(null!, _fakes.Cloud, _fakes.State, TimeProvider.System));
        Assert.ThrowsExactly<ArgumentNullException>(() => new OnboardingApplier(_fakes.Host, null!, _fakes.State, TimeProvider.System));
        Assert.ThrowsExactly<ArgumentNullException>(() => new OnboardingApplier(_fakes.Host, _fakes.Cloud, null!, TimeProvider.System));
        Assert.ThrowsExactly<ArgumentNullException>(() => new OnboardingApplier(_fakes.Host, _fakes.Cloud, _fakes.State, null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => Applier().ApplyAsync(null!, @"C:\Old", _progress));
        Assert.ThrowsExactly<ArgumentNullException>(() => Applier().ApplyAsync(Choices(WorkspaceChoice.Local), null!, _progress));
        Assert.ThrowsExactly<ArgumentNullException>(() => Applier().FinishLocalAsync(null!, @"C:\Old"));
        Assert.ThrowsExactly<ArgumentNullException>(() => Applier().FinishLocalAsync(Choices(WorkspaceChoice.Local), null!));
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class ThrowingStore : IOnboardingStateStore
    {
        public Task<OnboardingState?> ReadAsync(CancellationToken cancellationToken = default) => Task.FromResult<OnboardingState?>(null);

        public Task WriteAsync(OnboardingState state, CancellationToken cancellationToken = default) =>
            Task.FromException(new InvalidOperationException("disk"));
    }

    [TestMethod(DisplayName = "I142: CurrentCloud never moves the root and makes no cloud call, even when LocalRoot differs")]
    public async Task CurrentCloud_saves_and_records_without_a_move_or_cloud_call()
    {
        var result = await Applier().ApplyAsync(Choices(WorkspaceChoice.CurrentCloud, @"C:\Elsewhere"), @"C:\Old", _progress);

        Assert.IsInstanceOfType<OnboardingApplyResult.Completed>(result);
        CollectionAssert.AreEqual(new[] { "Host.SaveSettings()", "State.Write(Completed)" }, _fakes.Calls);
        Assert.AreEqual("dark", _fakes.Settings.Theme);
        Assert.AreEqual(OnboardingOutcome.Completed, _fakes.State.Stored!.Outcome);
    }
}
