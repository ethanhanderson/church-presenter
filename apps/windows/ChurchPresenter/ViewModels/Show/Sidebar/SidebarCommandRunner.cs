namespace ChurchPresenter.ViewModels;

/// <summary>
/// Runs one catalog command for the sidebar: guards exceptions, reports every failure to the notice bar, and
/// refreshes both panes after a change. Keeps the view models short and makes failure handling uniform.
/// </summary>
public sealed class SidebarCommandRunner(SidebarNotifier notifier)
{
    /// <summary>Set by <see cref="ShowSidebarViewModel"/>. Rebuilds both panes from the catalog.</summary>
    public Action? Refresh { get; set; }

    public SidebarNotifier Notifier => notifier;

    /// <summary>
    /// Runs <paramref name="command"/>. Returns the result when it succeeded and changed something; null otherwise
    /// (a failure was already reported, a no-op needs no report).
    /// </summary>
    public async Task<SidebarCommandResult?> RunAsync(Func<Task<SidebarCommandResult>> command, string failureText)
    {
        SidebarCommandResult? outcome = null;
        await notifier.GuardAsync(async () =>
        {
            var result = await command().ConfigureAwait(true);
            if (notifier.Report(result, failureText))
                outcome = result;

            if (result.Success)
                Refresh?.Invoke();
        }, failureText).ConfigureAwait(true);
        return outcome;
    }

    /// <summary>Runs a UI flow that is not a catalog command (a host dialog flow) and refreshes afterwards.</summary>
    public async Task GuardAndRefreshAsync(Func<Task> action, string failureText)
    {
        await notifier.GuardAsync(action, failureText).ConfigureAwait(true);
        Refresh?.Invoke();
    }
}
