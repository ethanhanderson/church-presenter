using System.Text.RegularExpressions;

namespace ChurchPresenter.Backend.Audio;

/// <summary>
/// Logical id of an audio output (ProPresenter: an audio destination). The fixed Main output is <c>main</c>; an added
/// output is <c>output-[a-z0-9-]{1,40}</c>. Portable files carry this id only; the Windows device bound to it is
/// machine-local in DeviceBindings.json (I144, I180).
/// </summary>
public readonly partial record struct AudioOutputId(string Value)
{
    /// <summary>Id of the fixed Main output.</summary>
    public const string MainValue = "main";

    /// <summary>The fixed Main output.</summary>
    public static AudioOutputId Main { get; } = new(MainValue);

    /// <summary>Whether this is the fixed Main output.</summary>
    public bool IsMain => string.Equals(Value, MainValue, StringComparison.Ordinal);

    /// <summary>
    /// Ensures: true and a lower-case id when <paramref name="raw"/>, trimmed and lower-cased, is <c>main</c> or matches
    /// <c>output-[a-z0-9-]{1,40}</c>; otherwise false and <c>default</c>.
    /// </summary>
    public static bool TryNormalize(string? raw, out AudioOutputId id)
    {
        string lower = raw?.Trim().ToLowerInvariant() ?? string.Empty;
        if (lower == MainValue || AddedPattern().IsMatch(lower))
        {
            id = new AudioOutputId(lower);
            return true;
        }

        id = default;
        return false;
    }

    /// <inheritdoc />
    public override string ToString() => Value;

    [GeneratedRegex("^output-[a-z0-9-]{1,40}$", RegexOptions.CultureInvariant)]
    private static partial Regex AddedPattern();
}
