using ChurchPresenter.Cloud.Model;
using ChurchPresenter.Cloud.Remote;
using ChurchPresenter.Onboarding.Flow;
using ChurchPresenter.Onboarding.Model;
using ChurchPresenter.Onboarding.State;

namespace ChurchPresenter.Onboarding.Apply;

/// <summary>Applies the choices at Finish, in a fixed order.</summary>
/// <remarks>
/// Order (I142):
/// <list type="number">
/// <item>Local and CloudNew: when LocalRoot differs from the active root (full path, case-insensitive), move the library there.
/// CurrentCloud and CloudJoin never move the library in this step.</item>
/// <item>Save settings through <see cref="IOnboardingHost.SaveSettingsAsync"/> with <c>OnboardingSettingsMapper.Apply</c>.
/// For CloudJoin only the machine-local fields change.</item>
/// <item>CloudNew: convert the active root, named CloudWorkspaceName (the upload holds the settings saved in step 2).
/// CloudJoin: join JoinWorkspaceId into JoinFolder; the join makes that folder the active root. Local and CurrentCloud: no cloud call
/// (a CurrentCloud library keeps its binding, and the running sync engine uploads the saved settings).</item>
/// <item>Write the state file: <see cref="OnboardingOutcome.Completed"/>, <c>OnboardingPolicy.CurrentVersion</c>.</item>
/// </list>
/// Ensures: a cloud failure (a <c>CloudException</c>) in step 3 returns <see cref="OnboardingApplyResult.CloudFailed"/> with the
/// <c>CloudFailureMessages</c> text, leaves steps 1 and 2 applied, and does not write the state file. Any other exception propagates.
/// A retry runs the whole order again; steps 1 and 2 are idempotent. Every await resumes on the caller's context, because
/// <see cref="IOnboardingHost"/> members must run on the UI thread.
/// </remarks>
public sealed class OnboardingApplier(IOnboardingHost host, OnboardingCloud cloud, IOnboardingStateStore state, TimeProvider clock)
{
    private readonly IOnboardingHost _host = host ?? throw new ArgumentNullException(nameof(host));
    private readonly OnboardingCloud _cloud = cloud ?? throw new ArgumentNullException(nameof(cloud));
    private readonly IOnboardingStateStore _state = state ?? throw new ArgumentNullException(nameof(state));
    private readonly TimeProvider _clock = clock ?? throw new ArgumentNullException(nameof(clock));

    /// <summary>Runs the order above.</summary>
    /// <remarks>Requires: <c>OnboardingFlow.FirstBlocked</c> is null for these choices; <paramref name="activeRoot"/> is the active library root.</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="choices"/> or <paramref name="activeRoot"/> is null.</exception>
    public Task<OnboardingApplyResult> ApplyAsync(
        OnboardingChoices choices,
        string activeRoot,
        IProgress<CloudTransferProgress> progress,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(choices);
        ArgumentNullException.ThrowIfNull(activeRoot);
        return ApplyCoreAsync(choices, activeRoot, progress, cancellationToken);
    }

    /// <summary>Applies steps 1, 2, and 4 only, with Workspace forced to Local. Used by "Finish without the cloud step" after a cloud failure; for a bound root LocalRoot equals the active root, so nothing moves and the binding stays.</summary>
    public Task FinishLocalAsync(OnboardingChoices choices, string activeRoot, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(choices);
        ArgumentNullException.ThrowIfNull(activeRoot);
        return FinishLocalCoreAsync(choices with { Workspace = WorkspaceChoice.Local }, activeRoot, cancellationToken);
    }

    private static bool SameRoot(string left, string right) =>
        string.Equals(NormalizeRoot(left), NormalizeRoot(right), StringComparison.OrdinalIgnoreCase);

    private static string NormalizeRoot(string path) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));

    private async Task<OnboardingApplyResult> ApplyCoreAsync(
        OnboardingChoices choices,
        string activeRoot,
        IProgress<CloudTransferProgress> progress,
        CancellationToken cancellationToken)
    {
        if (choices.Workspace is WorkspaceChoice.Local or WorkspaceChoice.CloudNew)
            await MoveRootIfNeededAsync(choices, activeRoot, cancellationToken).ConfigureAwait(true);

        await SaveSettingsAsync(choices, cancellationToken).ConfigureAwait(true);

        var failure = await RunCloudStepAsync(choices, progress, cancellationToken).ConfigureAwait(true);
        if (failure is not null)
            return failure;

        await RecordAsync(OnboardingOutcome.Completed, cancellationToken).ConfigureAwait(true);
        return new OnboardingApplyResult.Completed();
    }

    private async Task FinishLocalCoreAsync(OnboardingChoices local, string activeRoot, CancellationToken cancellationToken)
    {
        await MoveRootIfNeededAsync(local, activeRoot, cancellationToken).ConfigureAwait(true);
        await SaveSettingsAsync(local, cancellationToken).ConfigureAwait(true);
        await RecordAsync(OnboardingOutcome.Completed, cancellationToken).ConfigureAwait(true);
    }

    private async Task<OnboardingApplyResult.CloudFailed?> RunCloudStepAsync(
        OnboardingChoices choices,
        IProgress<CloudTransferProgress> progress,
        CancellationToken cancellationToken)
    {
        try
        {
            await RunCloudCallAsync(choices, progress, cancellationToken).ConfigureAwait(true);
            return null;
        }
        catch (CloudException ex)
        {
            return new OnboardingApplyResult.CloudFailed(CloudFailureMessages.Describe(ex.Failure, isFileTransfer: true));
        }
    }

    private async Task RunCloudCallAsync(OnboardingChoices choices, IProgress<CloudTransferProgress> progress, CancellationToken cancellationToken)
    {
        switch (choices.Workspace)
        {
            case WorkspaceChoice.CloudNew:
                await _cloud.WorkspaceService.ConvertActiveRootAsync(choices.CloudWorkspaceName, progress, cancellationToken).ConfigureAwait(true);
                break;
            case WorkspaceChoice.CloudJoin:
                var workspaceId = choices.JoinWorkspaceId
                    ?? throw new InvalidOperationException("A join needs a workspace id. Run OnboardingFlow.FirstBlocked first.");
                await _cloud.WorkspaceService.JoinAsync(workspaceId, choices.JoinFolder, progress, cancellationToken).ConfigureAwait(true);
                break;
        }
    }

    private async Task MoveRootIfNeededAsync(OnboardingChoices choices, string activeRoot, CancellationToken cancellationToken)
    {
        if (!SameRoot(choices.LocalRoot, activeRoot))
            await _host.ChangeLibraryRootAsync(choices.LocalRoot, cancellationToken).ConfigureAwait(true);
    }

    private Task SaveSettingsAsync(OnboardingChoices choices, CancellationToken cancellationToken) =>
        _host.SaveSettingsAsync(settings => OnboardingSettingsMapper.Apply(settings, choices), cancellationToken);

    private Task RecordAsync(OnboardingOutcome outcome, CancellationToken cancellationToken) =>
        _state.WriteAsync(new OnboardingState(OnboardingPolicy.CurrentVersion, outcome, _clock.GetUtcNow()), cancellationToken);
}
