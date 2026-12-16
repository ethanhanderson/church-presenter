using ChurchPresenter.Backend.Layers;
using ChurchPresenter.Backend.Rendering;

namespace ChurchPresenter.Models.Output;

/// <summary>
/// The stored destination of a library media item (<c>destinationLayerId</c>) and the "Play on layer" menu. Pure functions of the stack (I153, I155).
/// </summary>
public static class MediaDestinationResolver
{
    /// <summary>Id of the menu entry that clears the stored destination.</summary>
    public const string DefaultLayerChoiceId = "";

    /// <summary>Label of the menu entry that clears the stored destination.</summary>
    public const string DefaultLayerLabel = "Default layer";

    /// <summary>
    /// Chooses the layer for a take.
    /// Ensures (I153): an explicit layer wins. Else a stored id gives that layer. Else the target is null and the media kind decides.
    /// A stored id that is not a layer id gives false and a message; the take never falls back to another layer.
    /// The layer stack check (missing, off, not accepting) runs in the runtime through <c>LayerTargetResolver.Resolve</c>.
    /// </summary>
    public static bool TryChooseTarget(string? storedDestinationLayerId, LayerId? explicitTarget, out LayerId? target, out string? error)
    {
        error = null;
        target = explicitTarget;
        if (explicitTarget is not null || string.IsNullOrWhiteSpace(storedDestinationLayerId))
            return true;

        if (LayerId.TryNormalize(storedDestinationLayerId, out LayerId stored))
        {
            target = stored;
            return true;
        }

        error = $"The destination '{storedDestinationLayerId.Trim()}' is not a layer id.";
        return false;
    }

    /// <summary>
    /// Gets the "Play on layer" menu of a media item: "Default layer", then every enabled layer that accepts the content kind
    /// (Image for a still, else Media), the built-in Media layer first.
    /// Ensures: at most one entry is checked. "Default layer" is checked when nothing is stored. A stored layer that is missing, off,
    /// or not accepting checks no entry. An audio item gets no entries (it plays on the Audio lane).
    /// </summary>
    public static IReadOnlyList<LayerDestinationChoice> Choices(LayerStackDefinition stack, bool isImage, bool isAudio, string? storedDestinationLayerId)
    {
        ArgumentNullException.ThrowIfNull(stack);
        if (isAudio)
            return [];

        bool hasStored = !string.IsNullOrWhiteSpace(storedDestinationLayerId);
        List<LayerDestinationChoice> choices = [new LayerDestinationChoice(DefaultLayerChoiceId, DefaultLayerLabel, !hasStored)];
        foreach (LayerDestinationChoice choice in PresentationDestinationResolver.MediaChoices(stack, isImage))
        {
            bool isCurrent = hasStored && string.Equals(choice.Id, storedDestinationLayerId!.Trim(), StringComparison.OrdinalIgnoreCase);
            choices.Add(choice with { IsChecked = isCurrent });
        }

        return choices;
    }
}
