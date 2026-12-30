namespace ChurchPresenter.Commands;

/// <summary>
/// What the user lets agents do. The switches are in Settings and in the library, and no command changes them. They are a
/// guard against mistakes: a program of the same Windows user can always reach the files of the library by itself.
/// </summary>
public static class AgentAccess
{
    /// <summary>Agents can read and edit content and settings.</summary>
    public static bool CanEdit { get; set; } = true;
    /// <summary>Agents can change what the screens show now.</summary>
    public static bool CanGoLive { get; set; }

    public const string Page = "Settings > Agents";

    internal sealed record Setting(bool Edit, bool Live);
    internal static Setting Now { get => new(CanEdit, CanGoLive); set => (CanEdit, CanGoLive) = (value.Edit, value.Live); }
}

/// <summary>
/// A command that was not done, with the reason for the one who gave it. The app is as it was before, or the message says what
/// is different.
/// </summary>
public sealed class CommandException(string code, string message) : Exception(message)
{
    /// <summary>usage, invalid, not-found, conflict, in-use, denied, not-open or not-saved. An answer can also have the code internal.</summary>
    public string Code { get; } = code;

    public static CommandException Invalid(string message) => new("invalid", message);
    public static CommandException NotFound(string message) => new("not-found", message);
    public static CommandException Usage(string message) => new("usage", message);
    public static CommandException Live(string what) =>
        new("denied", Caller.Now.IsAgent ? $"{what} Agents may not change the live output. The user can allow that with the switch \"Control the live output\" in {AgentAccess.Page}."
            : $"{what} {Caller.Now.Name} may not change the live output. The user can allow that in {ChurchPresenter.Data.Remote.Page}.");
}
