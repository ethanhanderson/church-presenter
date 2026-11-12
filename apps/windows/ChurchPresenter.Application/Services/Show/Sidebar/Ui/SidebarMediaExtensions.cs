namespace ChurchPresenter.Services.Show.Sidebar;

/// <summary>The one list of file extensions the sidebar treats as media (LIB-063, LIB-069).</summary>
public static class SidebarMediaExtensions
{
    /// <summary>Image, video, and audio extensions with the leading dot, lower case.</summary>
    public static IReadOnlyList<string> All { get; } = new[]
    {
        ".jpg", ".jpeg", ".png", ".gif", ".bmp", ".webp", ".mp4", ".mov", ".avi", ".mkv", ".webm", ".wmv", ".m4v",
        ".mp3", ".wav", ".aac", ".m4a", ".flac", ".ogg", ".wma",
    };

    private static readonly HashSet<string> Lookup = new(All, StringComparer.OrdinalIgnoreCase);

    /// <summary>True when the path ends in a media extension, ignoring case.</summary>
    public static bool IsMedia(string? path) => !string.IsNullOrEmpty(path) && Lookup.Contains(Path.GetExtension(path));
}
