namespace ChurchPresenter.Models.Show;

/// <summary>
/// Stable Show Controls feature ids (REQ-STG-010). Commands, remotes, Network Link, and tests address a feature
/// by these ids, never by display index (See I113). The host route tags do not use them yet. Gap: C605.
/// </summary>
public static class ShowControlsFeatureIds
{
    /// <summary>Audio bin.</summary>
    public const string AudioBin = "show.audioBin";

    /// <summary>Stage layouts and stage message.</summary>
    public const string Stage = "show.stage";

    /// <summary>Timers.</summary>
    public const string Timers = "show.timers";

    /// <summary>Audience messages.</summary>
    public const string Messages = "show.messages";

    /// <summary>Props.</summary>
    public const string Props = "show.props";

    /// <summary>Macros.</summary>
    public const string Macros = "show.macros";

    /// <summary>The six ids in the default display order.</summary>
    public static IReadOnlyList<string> All { get; } = [AudioBin, Stage, Timers, Messages, Props, Macros];
}

/// <summary>
/// The operator's Show Controls display order, a UserUi preference named <c>featureOrder</c> (REQ-STG-011).
/// </summary>
public static class ShowControlsFeatureOrder
{
    /// <summary>
    /// Normalizes a saved order.
    /// Ensures: result is a permutation of <see cref="ShowControlsFeatureIds.All"/>; saved ids keep their relative order;
    /// unknown and duplicate ids are dropped; missing ids are appended in default order. Gap: C605.
    /// </summary>
    public static IReadOnlyList<string> Normalize(IEnumerable<string>? savedOrder) =>
        throw new NotImplementedException("Skeleton stub: Show Controls feature order.");

    /// <summary>
    /// Moves one feature (modifier-drag reorder).
    /// Requires: <paramref name="featureId"/> is in <paramref name="order"/>.
    /// Ensures: ids are unchanged; only the position of <paramref name="featureId"/> changes; index is clamped.
    /// </summary>
    public static IReadOnlyList<string> Move(IReadOnlyList<string> order, string featureId, int newIndex) =>
        throw new NotImplementedException("Skeleton stub: Show Controls feature reorder.");
}
