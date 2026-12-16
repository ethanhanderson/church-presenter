namespace ChurchPresenter.ViewModels;

/// <summary>
/// The status of the whole sidebar: the sidebar slot of the <see cref="OperatorAlertBoard"/>, shown by the status icon in the
/// pane header (<c>ShowSidebarAlert</c>). Every failed command reports here, so the operator sees a plain-language message and
/// never a crash or silence (LIB-077).
/// Ensures: only an <see cref="OperatorAlert"/> lights the icon: a failure or an issue the operator must act on. A success
/// or a confirmation shows nothing (the changed list is the feedback), and a command that succeeds clears the icon (I175).
/// </summary>
public sealed class SidebarNotifier(OperatorAlertBoard alerts)
{
    private readonly OperatorAlertBoard _alerts = alerts ?? throw new ArgumentNullException(nameof(alerts));

    /// <summary>The sidebar slot that the pane header icon shows.</summary>
    public OperatorAlertSlot Slot => _alerts.ShowSidebar;

    /// <summary>Reports a command result. Returns true when it succeeded and changed something.</summary>
    /// <param name="result">The command result.</param>
    /// <param name="attempted">Short phrase for the failure text, for example "Could not rename the library".</param>
    public bool Report(SidebarCommandResult result, string attempted)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (result.Success)
        {
            Slot.Clear();
            return result.AffectedIds.Count > 0;
        }

        Error(SidebarErrorText.Describe(attempted, result.Error, result.Message));
        return false;
    }

    /// <summary>
    /// Runs a UI action and turns any exception into a sidebar alert. This is the one catch-all at the UI boundary:
    /// a failed file operation or dialog must never crash the operator's screen.
    /// It never clears the icon: the action may report into it, and a cancelled dialog is not a success.
    /// </summary>
    public async Task GuardAsync(Func<Task> action, string attempted)
    {
        try
        {
            await action().ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            // The operator cancelled. Nothing to report.
        }
#pragma warning disable CA1031 // Boundary handler by design.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            Error($"{attempted}. {ex.Message}");
        }
    }

    /// <summary>Requires: a message that is not blank. Ensures: the sidebar icon shows a failure.</summary>
    public void Error(string message) => Raise(OperatorAlert.Failure(message));

    /// <summary>Requires: an alert. Ensures: the sidebar icon shows the alert's message and kind.</summary>
    public void Raise(OperatorAlert alert)
    {
        ArgumentNullException.ThrowIfNull(alert);
        Slot.Raise(alert);
    }
}
