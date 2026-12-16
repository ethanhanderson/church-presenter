namespace ChurchPresenter.ViewModels;

/// <summary>
/// The Editor status: the slot that the status icon in the canvas chrome bar shows (<c>EditorAlert</c>, I175). Each Editor
/// page owns its own slot, so a Theme editor issue never shows on the presentation Editor. A failed save, load, slide
/// change, or take reaches the operator here. <see cref="StatusMessage"/> stays quiet status text ("Saved ...",
/// "Added slide") and never lights the icon.
/// </summary>
public partial class EditorWorkspaceViewModel
{
    /// <summary>The issue the Editor status icon shows, or none.</summary>
    public OperatorAlertSlot AlertSlot { get; } = new();

    /// <summary>
    /// Reports an issue the operator must act on: a failed or refused command, or a needed choice.
    /// Requires: an alert. Ensures: <see cref="AlertSlot"/> shows the alert and <see cref="StatusMessage"/> is its text (I175).
    /// </summary>
    public void ReportAlert(OperatorAlert alert)
    {
        ArgumentNullException.ThrowIfNull(alert);
        StatusMessage = alert.Message;
        AlertSlot.Raise(alert);
    }

    /// <summary>
    /// Ensures: a failure alert with <paramref name="message"/>. A shell navigator calls it from a catch so a failed command
    /// never escapes and still reaches the operator (C446, I175).
    /// </summary>
    public void ReportFailure(string message) => ReportAlert(OperatorAlert.Failure(message));

    // The save failure on the icon, if any. A later save clears only this one, so a slide-change or take failure stays
    // until the operator dismisses it or a newer issue replaces it.
    private OperatorAlert? _saveFailure;

    /// <summary>Ensures: a failure alert with <paramref name="message"/> that the next successful save clears (I175).</summary>
    private void ReportSaveFailure(string message)
    {
        OperatorAlert alert = OperatorAlert.Failure(message);
        _saveFailure = alert;
        ReportAlert(alert);
    }

    /// <summary>
    /// Ensures: a save failure that is still on the icon is cleared. Any other issue stays: a successful autosave must not
    /// hide a failed take or slide change the operator has not seen.
    /// </summary>
    private void ClearSaveFailure()
    {
        if (_saveFailure is not null && ReferenceEquals(AlertSlot.Current, _saveFailure))
            AlertSlot.Clear();

        _saveFailure = null;
    }
}
