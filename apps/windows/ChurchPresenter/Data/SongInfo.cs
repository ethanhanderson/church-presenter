using System.Text.Json.Serialization;

namespace ChurchPresenter.Data;

/// <summary>What a church writes down about a song for CCLI. The screens do not show it.</summary>
public sealed record SongInfo
{
    /// <summary>The title that the publisher uses, which can be another one than that of the presentation.</summary>
    [SkipEmpty] public string Title { get; init; } = "";
    [SkipEmpty] public string Author { get; init; } = "";
    [SkipEmpty] public string Artist { get; init; } = "";
    [SkipEmpty] public string Publisher { get; init; } = "";
    [SkipEmpty] public string Album { get; init; } = "";
    [SkipEmpty] public string Year { get; init; } = "";
    /// <summary>The CCLI song number.</summary>
    [SkipEmpty] public string Number { get; init; } = "";
    /// <summary>The church wants these words on the screens with the song. Nothing reads this yet; it is kept for when the app can do it.</summary>
    [SkipUsual(false)] public bool ShowsCopyright { get; init; }

    /// <summary>What a list shows, such as "Isaac Watts · 1707 · CCLI 12345".</summary>
    [JsonIgnore] public string Text => string.Join(" · ", new[] { Author, Artist, Year, Publisher, Number.Length > 0 ? $"CCLI {Number}" : "" }.Where(t => t.Length > 0));
}
