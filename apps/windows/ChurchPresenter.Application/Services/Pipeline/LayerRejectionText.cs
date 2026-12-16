using ChurchPresenter.Backend.Layers;

namespace ChurchPresenter.Services.Pipeline;

/// <summary>
/// Operator text for a refused take (I153, I155). The host shows it in the Show notice and keys an error look on the "Take rejected" prefix.
/// </summary>
internal static class LayerRejectionText
{
    /// <summary>The prefix the host uses to recognize a refused take.</summary>
    public const string Prefix = "Take rejected";

    /// <summary>
    /// Builds one sentence for a refusal.
    /// Requires: <paramref name="stack"/> is not null.
    /// Ensures: the text starts with <see cref="Prefix"/>, names the layer by its display name in <paramref name="stack"/> (a deleted layer is described, not named: its id means nothing to an operator),
    /// and holds no error code name. A pure function of its input.
    /// </summary>
    public static string For(LayerStackDefinition stack, LayerId layer, LayerContentKinds content, LayerTargetErrorCode? error)
    {
        ArgumentNullException.ThrowIfNull(stack);

        string name = stack.Find(layer)?.Name ?? layer.Value;
        return error switch
        {
            LayerTargetErrorCode.UnknownLayer => $"{Prefix}: the layer it was sent to was deleted. Choose another layer.",
            LayerTargetErrorCode.LayerDisabled => $"{Prefix}: the \"{name}\" layer is turned off. Turn it on in Settings > Layers.",
            LayerTargetErrorCode.ContentNotAccepted => $"{Prefix}: the \"{name}\" layer does not accept {ContentLabel(content)}.",
            LayerTargetErrorCode.NonVisualTarget => $"{Prefix}: the \"{name}\" layer cannot show {ContentLabel(content)}.",
            _ => $"{Prefix}: the \"{name}\" layer cannot take this content.",
        };
    }

    private static string ContentLabel(LayerContentKinds content) => content switch
    {
        LayerContentKinds.Slide => "slides",
        LayerContentKinds.Media => "media",
        LayerContentKinds.Image => "images",
        LayerContentKinds.Audio => "audio",
        LayerContentKinds.LiveVideo => "live video",
        LayerContentKinds.Prop => "props",
        LayerContentKinds.Message => "messages",
        LayerContentKinds.Mask => "masks",
        _ => "this content",
    };
}
