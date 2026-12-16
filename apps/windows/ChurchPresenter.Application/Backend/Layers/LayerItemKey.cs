namespace ChurchPresenter.Backend.Layers;

/// <summary>
/// Identifies one item on a Multi layer (for example a prop id or a message id).
/// Single layers use <see cref="Sole"/>.
/// </summary>
public readonly record struct LayerItemKey(string Value)
{
    /// <summary>The key for the one item on a Single layer.</summary>
    public static LayerItemKey Sole { get; } = new("sole");

    /// <inheritdoc />
    public override string ToString() => Value;
}
