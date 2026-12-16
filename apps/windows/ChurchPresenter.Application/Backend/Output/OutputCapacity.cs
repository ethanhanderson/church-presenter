using ChurchPresenter.Models.Output;

namespace ChurchPresenter.Backend.Output;

/// <summary>
/// Unique-output capacity rule (skeleton stub, REQ-OUT-004, I21).
/// Logical screens are not capped: eight or more compose at their RenderSize without monitors.
/// </summary>
public static class OutputCapacity
{
    /// <summary>Maximum enabled unique outputs (endpoints that send a signal).</summary>
    public const int MaxUniqueOutputs = 8;

    /// <summary>Counts enabled endpoints that send a signal.</summary>
    /// <remarks>Ensures: an idle placeholder counts 0; a mirror endpoint counts 1 per physical output; never mutates the snapshot.</remarks>
    public static int CountUniqueOutputs(OutputTopologySnapshot snapshot) =>
        throw new NotImplementedException("Skeleton stub: unique output capacity count.");
}
