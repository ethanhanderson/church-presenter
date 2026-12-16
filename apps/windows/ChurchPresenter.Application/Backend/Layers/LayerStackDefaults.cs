using ChurchPresenter.Backend.Rendering;

namespace ChurchPresenter.Backend.Layers;

/// <summary>The default layer stack used when Output.json has no <c>layerStack</c> section.</summary>
public static class LayerStackDefaults
{
    /// <summary>
    /// Builds the default stack.
    /// Ensures: same order as <c>OutputLayerStack.BottomToTop</c>; every layer enabled; every visual layer has
    /// VisibleByDefaultInLooks true and the Audio lane has it false (I101);
    /// Props and Messages are Multi, all others Single; Version is 1; the stack is valid (I152).
    /// Accepts per built-in role: LiveVideo accepts LiveVideo; Media accepts Media and Image; Slide accepts Slide;
    /// Announcements accepts Slide; Props accepts Prop; Messages accepts Message; Mask accepts Mask; Audio accepts Audio.
    /// The built-in slide layer has SlideMediaLayerId = media. Announcements has null (it draws its own background media).
    /// </summary>
    public static LayerStackDefinition CreateDefault()
    {
        List<LayerDefinition> visual = OutputLayerStack.BottomToTop
            .Where(static kind => kind != OutputLayerKind.Audio)
            .Select(CreateBuiltIn)
            .ToList();

        LayerStackResult result = LayerStackDefinition.TryCreate(1, visual, CreateBuiltIn(OutputLayerKind.Audio));
        return result.Stack
            ?? throw new InvalidOperationException("The default layer stack is invalid: " + result.Error);
    }

    /// <summary>The fixed Accepts and Occupancy of a built-in layer. I152 compares against this.</summary>
    internal static (LayerContentKinds Accepts, LayerOccupancy Occupancy) ShapeOf(OutputLayerKind kind) => kind switch
    {
        OutputLayerKind.LiveVideo => (LayerContentKinds.LiveVideo, LayerOccupancy.Single),
        OutputLayerKind.Media => (LayerContentKinds.Media | LayerContentKinds.Image, LayerOccupancy.Single),
        OutputLayerKind.Slide => (LayerContentKinds.Slide, LayerOccupancy.Single),
        OutputLayerKind.Announcements => (LayerContentKinds.Slide, LayerOccupancy.Single),
        OutputLayerKind.Props => (LayerContentKinds.Prop, LayerOccupancy.Multi),
        OutputLayerKind.Messages => (LayerContentKinds.Message, LayerOccupancy.Multi),
        OutputLayerKind.Mask => (LayerContentKinds.Mask, LayerOccupancy.Single),
        OutputLayerKind.Audio => (LayerContentKinds.Audio, LayerOccupancy.Single),
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown layer kind."),
    };

    /// <summary>Builds the default definition of one built-in layer (also the Audio lane).</summary>
    internal static LayerDefinition CreateBuiltIn(OutputLayerKind kind)
    {
        (LayerContentKinds accepts, LayerOccupancy occupancy) = ShapeOf(kind);
        return new LayerDefinition
        {
            Id = BuiltInLayerIds.For(kind),
            Name = OutputRoutingDefaults.GetLayerDefinition(kind).DisplayName,
            BuiltInKind = kind,
            Accepts = accepts,
            Occupancy = occupancy,
            VisibleByDefaultInLooks = kind != OutputLayerKind.Audio,
            SlideMediaLayerId = kind == OutputLayerKind.Slide ? new LayerId(BuiltInLayerIds.Media) : null,
        };
    }
}
