namespace ChurchPresenter.Data;

/// <summary>How a new song is made from its words.</summary>
/// <param name="Lines">The most lines on a slide; 0 for the slides as the text has them.</param>
/// <param name="TitleSlide">The song starts with a slide with its title.</param>
/// <param name="Theme">Null for the theme of new presentations.</param>
/// <param name="IsPlain">No theme at all.</param>
/// <param name="Folder">The library folder that the song goes to.</param>
public sealed record SongStart(int Lines = 0, bool TitleSlide = false, Theme? Theme = null, bool IsPlain = false, Guid? Folder = null)
{
    public const int MostLines = 4;

    /// <summary>The choices for the last song, which the next one starts with. The lines, the title slide and the folder stay with the library.</summary>
    public static SongStart Last { get; set; } = new();
}
