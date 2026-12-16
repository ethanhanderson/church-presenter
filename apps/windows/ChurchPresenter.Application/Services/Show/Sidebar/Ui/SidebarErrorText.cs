namespace ChurchPresenter.Services.Show.Sidebar;

/// <summary>Plain-language text for a failed sidebar command. The operator sees this, never a raw code.</summary>
public static class SidebarErrorText
{
    public static string For(SidebarCommandError error) => error switch
    {
        SidebarCommandError.NotFound => "That item no longer exists. The list was refreshed.",
        SidebarCommandError.NameEmpty => "Enter a name.",
        SidebarCommandError.InvalidTarget => "That action does not apply to this item.",
        SidebarCommandError.InvalidUrl => "Enter a valid stream address. It must start with http, https, rtsp, rtmp, or srt.",
        SidebarCommandError.CycleDetected => "A folder cannot move into itself or into a folder inside it.",
        SidebarCommandError.InvalidColor => "Pick a valid color.",
        SidebarCommandError.SourceMissing => "The media file for this item cannot be found. Relink it, then try again.",
        SidebarCommandError.DispatchFailed => "The output did not accept the command. Check the output window and try again.",
        _ => "The command did not finish.",
    };

    /// <summary>Full text for the notice bar: what was tried, then why it failed.</summary>
    public static string Describe(string attempted, SidebarCommandError error, string? message = null) =>
        $"{attempted}. {(string.IsNullOrWhiteSpace(message) ? For(error) : message)}";
}
