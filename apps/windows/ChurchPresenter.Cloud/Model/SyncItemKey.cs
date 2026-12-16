namespace ChurchPresenter.Cloud.Model;

/// <summary>
/// The conflict unit: a presentation folder (<c>Presentations/&lt;folder&gt;</c>) is one item; every other file is its own item.
/// Equality and hashing are <see cref="StringComparison.OrdinalIgnoreCase"/>, like <see cref="SyncPath"/>.
/// </summary>
public readonly record struct SyncItemKey(string Value)
{
    /// <summary>Maps a file path to its item.</summary>
    /// <remarks>
    /// Requires: <paramref name="path"/> is valid (not <c>default</c>), else throws <see cref="ArgumentException"/>.
    /// Ensures: the first segment is compared to <c>Presentations</c> case-insensitively; <c>Presentations/&lt;folder&gt;/...</c> (at least one
    /// deeper segment) maps to <c>Presentations/&lt;folder&gt;</c>; <c>Presentations/&lt;name&gt;</c> with no deeper segment is its own item;
    /// any other path maps to itself. Pure.
    /// </remarks>
    public static SyncItemKey For(SyncPath path)
    {
        if (!path.IsValid)
            throw new ArgumentException("The path is default (invalid).", nameof(path));

        var value = path.Value!;
        var firstSlash = value.IndexOf('/');
        if (firstSlash < 0 || !value.AsSpan(0, firstSlash).Equals("Presentations", StringComparison.OrdinalIgnoreCase))
            return new SyncItemKey(value);

        var secondSlash = value.IndexOf('/', firstSlash + 1);
        return new SyncItemKey(secondSlash < 0 ? value : value[..secondSlash]);
    }

    /// <inheritdoc />
    public bool Equals(SyncItemKey other) => string.Equals(Value, other.Value, StringComparison.OrdinalIgnoreCase);

    /// <inheritdoc />
    public override int GetHashCode() => Value is null ? 0 : StringComparer.OrdinalIgnoreCase.GetHashCode(Value);

    /// <inheritdoc />
    public override string ToString() => Value;
}
