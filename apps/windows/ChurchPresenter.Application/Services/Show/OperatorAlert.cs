namespace ChurchPresenter.Services.Show;

/// <summary>
/// Why a status icon lights. There is no informational kind on purpose: a confirmation or a state change
/// ("Opened ...", "Saved ...") can never light a status icon (I175).
/// </summary>
public enum OperatorAlertKind
{
    /// <summary>An action failed or the app refused it: a save, a take, an open, an output start. The icon is a red warning.</summary>
    Failure,

    /// <summary>The operator must do something first or make a choice: relink a missing file, open a presentation. The icon is a caution info mark.</summary>
    ActionNeeded,
}

/// <summary>
/// One issue for the status icon (<c>OperatorAlertIndicator</c>) of the place where the action happened: an
/// <see cref="OperatorAlertSlot"/> of the <see cref="OperatorAlertBoard"/>, or of an Editor page. Informational and minor
/// text stays in a status string or shows nothing (I175).
/// Requires: a message that is not blank and tells the operator what failed or what to do.
/// Ensures: only the <see cref="Failure"/> and <see cref="ActionNeeded"/> factories make an alert, so a caller cannot
/// make an informational alert. Each call makes a new instance, so the same text reported twice is two reports.
/// </summary>
public sealed class OperatorAlert
{
    private OperatorAlert(string message, OperatorAlertKind kind)
    {
        Message = message;
        Kind = kind;
    }

    /// <summary>The text the operator reads. Not blank, trimmed.</summary>
    public string Message { get; }

    public OperatorAlertKind Kind { get; }

    /// <summary>Requires: a message that is not blank. Ensures: an alert of kind <see cref="OperatorAlertKind.Failure"/>.</summary>
    /// <exception cref="ArgumentException">The message is null, empty, or white space.</exception>
    public static OperatorAlert Failure(string message) => new(Checked(message), OperatorAlertKind.Failure);

    /// <summary>Requires: a message that is not blank. Ensures: an alert of kind <see cref="OperatorAlertKind.ActionNeeded"/>.</summary>
    /// <exception cref="ArgumentException">The message is null, empty, or white space.</exception>
    public static OperatorAlert ActionNeeded(string message) => new(Checked(message), OperatorAlertKind.ActionNeeded);

    public override string ToString() => $"{Kind}: {Message}";

    private static string Checked(string message)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(message);
        return message.Trim();
    }
}
