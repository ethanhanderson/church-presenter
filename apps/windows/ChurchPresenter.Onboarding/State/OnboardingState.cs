using System.Text.Json.Serialization;

using ChurchPresenter.Models.Settings;
using ChurchPresenter.Onboarding.Model;

namespace ChurchPresenter.Onboarding.State;

/// <summary>
/// Stored as <c>MachineState/Onboarding.json</c>. Records that setup ran on this PC, so it never opens by itself again.
/// Machine-local: a second PC that joins the same cloud workspace runs its own setup (I50, I66, I142).
/// </summary>
[Portability(PortabilityClass.MachineBinding)]
public sealed record OnboardingState(
    [property: JsonPropertyName("version")] int Version,
    [property: JsonPropertyName("outcome")] OnboardingOutcome Outcome,
    [property: JsonPropertyName("recordedAt")] DateTimeOffset RecordedAt);

/// <summary>Reads and writes <see cref="OnboardingState"/>.</summary>
public interface IOnboardingStateStore
{
    /// <summary>Reads the state file.</summary>
    /// <remarks>Ensures: null when the file is missing; null (and the bad file left in place) when the file is unreadable or invalid JSON.</remarks>
    Task<OnboardingState?> ReadAsync(CancellationToken cancellationToken = default);

    /// <summary>Writes the state file.</summary>
    /// <remarks>
    /// Requires: <paramref name="state"/> is not null.
    /// Ensures: the write is atomic (temp file, then move); the next <see cref="ReadAsync"/> by a fresh store returns an equal value (I67);
    /// writes only under the MachineState folder (I50).
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="state"/> is null.</exception>
    Task WriteAsync(OnboardingState state, CancellationToken cancellationToken = default);
}
